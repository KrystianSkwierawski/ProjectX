using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProjectX.Application.CharacterInventories.Queries.GetCharacterInventory;
using ProjectX.Application.Common.Extensions;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Characters;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;
using ProjectX.Domain.Inventory;

namespace ProjectX.Application.Hideouts;

public record AccessHideoutCommand(HideoutBuildingEnum Building = HideoutBuildingEnum.None,
    HideoutOperationEnum Operation = HideoutOperationEnum.Build, int Slot = -1, int InventorySlot = -1,
    InventoryItemEnum Item = InventoryItemEnum.None, int Count = 0, long Revision = 0,
    double RespawnInterval = 5, int HarvestExperience = 0) : IRequest<HideoutDto>
{
    public override string ToString() => $"Hideout {{ Building = {Building}, Operation = {Operation}, Slot = {Slot} }}";
}

public class AccessHideoutCommandHandler(IApplicationDbContext context, ICurrentUserService user,
    TimeProvider time, ILogger<AccessHideoutCommandHandler> logger, IHideoutStateSerializer stateSerializer) : IRequestHandler<AccessHideoutCommand, HideoutDto>
{
    public async Task<HideoutDto> Handle(AccessHideoutCommand request, CancellationToken cancellationToken)
    {
        var characterId = user.GetRequiredCharacterId();
        var userId = user.GetId();

        var inventory = await context.CharacterInventories
            .Where(x => x.Id == characterId && x.Character.ApplicationUserId == userId)
            .SingleOrNotFoundAsync("character inventory", cancellationToken);

        var definitions = await context.HideoutBuildingTypes
            .AsNoTracking()
            .Where(x => x.Status == StatusEnum.Active)
            .OrderBy(x => x.Id)
            .ToArrayAsync(cancellationToken);

        var buildings = await context.CharacterHideouts
            .Where(x => x.CharacterId == characterId)
            .ToListAsync(cancellationToken);

        var states = new Dictionary<CharacterHideout, UpgradeableHideoutState>();

        var dirty = new HashSet<CharacterHideout>();
        var now = time.GetUtcNow();

        foreach (var building in buildings)
        {
            var state = DeserializeState(building);

            if (state == null)
            {
                continue;
            }

            states.Add(building, state);

            if (!building.IsUnderConstruction(now) && AdvanceState(building, state, now))
            {
                dirty.Add(building);
            }
        }

        var outcome = "Applied";
        var remaining = inventory.Inventory.Clone();
        var inventoryChanged = false;

        if (request.Building != HideoutBuildingEnum.None && request.Operation != HideoutOperationEnum.Read)
        {
            var definition = definitions
                .Where(x => x.Id == request.Building)
                .SingleOrDefault();

            var building = buildings
                .Where(x => x.HideoutBuildingTypeId == request.Building)
                .SingleOrDefault();

            if (definition == null)
            {
                outcome = "Unavailable";
            }
            else if (request.Operation == HideoutOperationEnum.Build)
            {
                if (building != null)
                {
                    outcome = "AlreadyBuilt";
                }
                else if (definition.BuildTime <= 0)
                {
                    outcome = "Unavailable";
                }
                else if (!definition.Requirement.Items.All(x => remaining.Remove(x.Type, x.Count)))
                {
                    outcome = "MissingMaterials";
                }
                else
                {
                    building = new CharacterHideout
                    {
                        CharacterId = characterId,
                        HideoutBuildingTypeId = definition.Id,
                        BuildStartedAt = now,
                        BuildEndsAt = now.AddSeconds(definition.BuildTime)
                    };

                    context.CharacterHideouts.Add(building);
                    buildings.Add(building);

                    if (definition.Id.HarvestProfession() != ExperienceTypeEnum.None)
                    {
                        states.Add(building, FarmState.Start(definition.Id, building.BuildEndsAt));
                        dirty.Add(building);
                    }
                    else if (definition.Id == HideoutBuildingEnum.Stash)
                    {
                        states.Add(building, new StashState());
                        dirty.Add(building);
                    }

                    inventoryChanged = true;
                }
            }
            else if (building == null || building.IsUnderConstruction(now) || !states.TryGetValue(building, out var state))
            {
                outcome = "Unavailable";
            }
            else
            {
                if (request.Revision != state.Revision)
                {
                    outcome = "StaleState";
                }
                else
                {
                    outcome = request.Operation switch
                    {
                        HideoutOperationEnum.Upgrade => state.Upgrade(request.Building, remaining, now),
                        _ when state is FarmState resource => resource.Apply(request.Building, request.Operation,
                            request.Slot, request.InventorySlot, request.Item, request.Count, request.RespawnInterval,
                            remaining, Math.Max(inventory.Count, remaining.Items.Count), now),
                        _ => "Unavailable"
                    };

                    if (outcome == "Applied")
                    {
                        dirty.Add(building);
                        inventoryChanged = true;
                    }
                }
            }

            logger.LogInformation("Hideout {Operation} {Outcome}. CharacterId: {CharacterId}, Building: {Building}, Slot: {Slot}",
                request.Operation, outcome, characterId, request.Building, request.Slot);
        }

        if (inventoryChanged)
        {
            var quests = await context.CharacterQuests
                .Include(x => x.Quest)
                .Where(x => x.CharacterId == characterId)
                .Where(x => x.Status == CharacterQuestStatusEnum.Accepted || x.Status == CharacterQuestStatusEnum.Finished)
                .ToArrayAsync(cancellationToken);

            foreach (var quest in quests)
            {
                quest.SynchronizeInventory(remaining);
            }

            inventory.Inventory = remaining;
        }

        if (request.Operation == HideoutOperationEnum.Harvest && outcome == "Applied" && inventoryChanged && request.HarvestExperience > 0)
        {
            context.CharacterExperiences.Add(new CharacterExperience
            {
                CharacterId = characterId,
                Type = request.Building.HarvestProfession(),
                Amount = request.HarvestExperience
            });
        }

        foreach (var building in dirty)
        {
            var state = states[building];

            state.Revision++;
            building.Data = state is FarmState resource
                ? stateSerializer.Serialize(resource)
                : stateSerializer.Serialize((StashState)state);
        }

        if (inventoryChanged || dirty.Count > 0)
        {
            // Inventory, Collect progress, timers and crops share one commit. The building revision is an EF concurrency token.
            await context.SaveChangesAsync(cancellationToken);

            if (dirty.Count > 0 && (request.Building == HideoutBuildingEnum.None || request.Operation == HideoutOperationEnum.Read))
            {
                logger.LogInformation("Hideout timers advanced. CharacterId: {CharacterId}, Buildings: {BuildingCount}",
                    characterId, dirty.Count);
            }
        }

        var professionExperience = await context.CharacterExperiences
            .Where(x => x.CharacterId == characterId)
            .Where(x => x.Type == ExperienceTypeEnum.Herbalism || x.Type == ExperienceTypeEnum.Mining
                || x.Type == ExperienceTypeEnum.Lumberjack)
            .GroupBy(x => x.Type)
            .Select(x => new { Type = x.Key, Amount = x.Sum(y => y.Amount) })
            .ToDictionaryAsync(x => x.Type, x => x.Amount, cancellationToken);

        return new HideoutDto
        {
            Outcome = outcome,
            HerbalismLevel = ExperienceProgression.GetLevel(professionExperience.GetValueOrDefault(ExperienceTypeEnum.Herbalism)),
            MiningLevel = ExperienceProgression.GetLevel(professionExperience.GetValueOrDefault(ExperienceTypeEnum.Mining)),
            LumberjackLevel = ExperienceProgression.GetLevel(professionExperience.GetValueOrDefault(ExperienceTypeEnum.Lumberjack)),
            CurrentTime = now,
            Buildings = definitions
                .Select(definition =>
                {
                    var building = buildings
                        .Where(x => x.HideoutBuildingTypeId == definition.Id)
                        .SingleOrDefault();

                    var state = building != null ? states.GetValueOrDefault(building) : null;
                    var level = state?.Level ?? 1;
                    var isFarm = definition.Id == HideoutBuildingEnum.Farm;

                    var resource = state is FarmState farm ? new FarmStateDto
                    {
                        Level = farm.Level,
                        UpgradeEndsAt = farm.UpgradeEndsAt,
                        Revision = farm.Revision,
                        Slots = farm.Slots,
                        Capacity = farm.Capacity
                    } : null;

                    return new HideoutBuildingDto
                    {
                        Id = definition.Id,
                        Name = definition.Name,
                        Requirement = definition.Requirement,
                        BuildTime = definition.BuildTime,
                        BuildStartedAt = building?.BuildStartedAt,
                        BuildEndsAt = building?.BuildEndsAt,
                        Farm = isFarm ? resource : null,
                        Resource = isFarm ? null : resource,
                        Stash = state is StashState stash ? new StashStateDto
                        {
                            Level = stash.Level,
                            UpgradeEndsAt = stash.UpgradeEndsAt,
                            Revision = stash.Revision,
                            Capacity = stash.Capacity
                        } : null,
                        HarvestItem = definition.Id.HarvestItem(),
                        UpgradeRequirement = UpgradeableHideoutState.UpgradeRequirement(definition.Id, level),
                        UpgradeTime = UpgradeableHideoutState.UpgradeTime(definition.Id, level)
                    };
                })
                .ToArray(),
            CharacterInventory = new CharacterInventoryDto
            {
                CharacterId = characterId,
                Count = (short)Math.Max(inventory.Count, inventory.Inventory.Items.Count),
                Inventory = new InventoryDto
                {
                    Items = inventory.Inventory.Items
                        .Select(x => new InventoryItemDto { Type = x.Type, Count = x.Count })
                        .ToArray()
                }
            }
        };
    }

    private UpgradeableHideoutState? DeserializeState(CharacterHideout building) => building.HideoutBuildingTypeId switch
    {
        HideoutBuildingEnum.Stash => stateSerializer.Deserialize<StashState>(building.Data),
        _ when building.HideoutBuildingTypeId.HarvestProfession() != ExperienceTypeEnum.None
            => stateSerializer.Deserialize<FarmState>(building.Data),
        _ => null
    };

    private static bool AdvanceState(CharacterHideout building, UpgradeableHideoutState state, DateTimeOffset now) =>
        state is FarmState resource ? resource.Advance(building.HideoutBuildingTypeId, now) : state.CompleteUpgrade(now);
}
