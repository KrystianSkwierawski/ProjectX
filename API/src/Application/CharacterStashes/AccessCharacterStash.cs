using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProjectX.Application.CharacterInventories.Queries.GetCharacterInventory;
using ProjectX.Application.Common.Extensions;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;
using ProjectX.Domain.Inventory;

namespace ProjectX.Application.CharacterStashes;


public record AccessCharacterStashCommand(
    StashOperationEnum Operation,
    long Revision = 0,
    int SourceIndex = -1,
    int? TargetIndex = null,
    InventoryItemEnum ExpectedType = InventoryItemEnum.None,
    int ExpectedCount = 0) : IRequest<CharacterStashDto>
{
    public override string ToString() => $"Stash {{ Operation = {Operation}, Revision = {Revision}, SourceIndex = {SourceIndex} }}";
}

public class AccessCharacterStashCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser,
    TimeProvider time, IHideoutStateSerializer stateSerializer, ILogger<AccessCharacterStashCommandHandler> logger)
    : IRequestHandler<AccessCharacterStashCommand, CharacterStashDto>
{
    public async Task<CharacterStashDto> Handle(AccessCharacterStashCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.GetId();
        var characterId = currentUser.GetRequiredCharacterId();
        var characterInventory = await context.CharacterInventories
            .Where(x => x.Id == characterId)
            .Where(x => x.Character.ApplicationUserId == userId)
            .SingleOrNotFoundAsync("character inventory", cancellationToken);

        var building = await context.CharacterHideouts
            .Where(x => x.CharacterId == characterId && x.HideoutBuildingTypeId == HideoutBuildingEnum.Stash)
            .SingleOrDefaultAsync(cancellationToken);

        var now = time.GetUtcNow();

        if (building == null || building.IsUnderConstruction(now))
        {
            logger.LogInformation("Stash {Operation} unavailable. CharacterId: {CharacterId}", request.Operation, characterId);

            return new() { Status = StashStatusEnum.Changed };
        }

        var stash = stateSerializer.Deserialize<StashState>(building.Data);
        stash.CompleteUpgrade(now);

        if (request.Operation == StashOperationEnum.Read)
        {
            return Snapshot(stash, characterInventory);
        }

        if (request.Revision != stash.Revision)
        {
            logger.LogInformation("Stash {Operation} rejected due to revision mismatch. CharacterId: {CharacterId}",
                request.Operation, characterId);

            return new() { Status = StashStatusEnum.Changed };
        }

        var inventory = characterInventory.Inventory.Clone();
        var storage = stash.Storage;
        var source = request.Operation == StashOperationEnum.Deposit ? inventory : storage;

        if (request.SourceIndex < 0 || request.SourceIndex >= source.Items.Count
            || source.Items[request.SourceIndex].IsEmpty
            || source.Items[request.SourceIndex].Type != request.ExpectedType
            || source.Items[request.SourceIndex].Count != request.ExpectedCount)
        {
            logger.LogInformation("Stash {Operation} rejected due to changed source. CharacterId: {CharacterId}, Slot: {Slot}",
                request.Operation, characterId, request.SourceIndex);

            return new() { Status = StashStatusEnum.Changed };
        }

        var capacity = Math.Max(characterInventory.Count, inventory.Items.Count);
        var applied = request.Operation switch
        {
            StashOperationEnum.Deposit => inventory.TransferTo(storage, request.SourceIndex, stash.Capacity, request.TargetIndex),
            StashOperationEnum.Withdraw => storage.TransferTo(inventory, request.SourceIndex, capacity, request.TargetIndex),
            StashOperationEnum.Split => storage.Split(request.SourceIndex, stash.Capacity),
            StashOperationEnum.Move when request.TargetIndex.HasValue => storage.Move(request.SourceIndex, request.TargetIndex.Value, stash.Capacity),
            _ => false
        };

        if (!applied)
        {
            logger.LogInformation("Stash {Operation} rejected. CharacterId: {CharacterId}, Slot: {Slot}",
                request.Operation, characterId, request.SourceIndex);

            return new() { Status = StashStatusEnum.Full };
        }

        if (request.Operation is StashOperationEnum.Deposit or StashOperationEnum.Withdraw)
        {
            var quests = await context.CharacterQuests
                .Include(x => x.Quest)
                .Where(x => x.CharacterId == characterId)
                .Where(x => x.Status == CharacterQuestStatusEnum.Accepted || x.Status == CharacterQuestStatusEnum.Finished)
                .ToArrayAsync(cancellationToken);

            foreach (var quest in quests)
            {
                quest.SynchronizeInventory(inventory);
            }

            characterInventory.Inventory = inventory;
        }

        stash.Revision++;
        building.Data = stateSerializer.Serialize(stash);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Stash {Operation} lost a concurrent update. CharacterId: {CharacterId}",
                request.Operation, characterId);

            return new() { Status = StashStatusEnum.Changed };
        }

        logger.LogInformation("Stash {Operation} applied. CharacterId: {CharacterId}, Revision: {Revision}",
            request.Operation, characterId, stash.Revision);

        return Snapshot(stash, characterInventory);
    }

    private static CharacterStashDto Snapshot(StashState stash, CharacterInventory inventory) => new()
    {
        Revision = stash.Revision,
        Count = (short)stash.Capacity,
        Inventory = ToDto(stash.Storage),
        CharacterInventory = new CharacterInventoryDto
        {
            CharacterId = inventory.Id,
            Count = (short)Math.Max(inventory.Count, inventory.Inventory.Items.Count),
            Inventory = ToDto(inventory.Inventory)
        }
    };

    private static InventoryDto ToDto(InventoryState state) => new()
    {
        Items = state.Items
            .Select(x => new InventoryItemDto { Type = x.Type, Count = x.Count })
            .ToArray()
    };
}
