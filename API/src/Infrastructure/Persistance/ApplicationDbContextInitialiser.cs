using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProjectX.Domain.Common;
using ProjectX.Domain.Crafting;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;
using ProjectX.Domain.Inventory;
using ProjectX.Infrastructure.Identity;
using Roles = ProjectX.Application.Common.Security.ApplicationRoles;

namespace ProjectX.Infrastructure.Persistance;

public class ApplicationDbContextInitialiser
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ILogger<ApplicationDbContextInitialiser> _logger;

    public ApplicationDbContextInitialiser(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ILogger<ApplicationDbContextInitialiser> logger)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
        _logger = logger;
    }

    public async Task InitialiseAsync()
    {
        _logger.LogInformation("Starting development database initialization");

        await _context.Database.EnsureDeletedAsync();

        await _context.Database.EnsureCreatedAsync();

        await SynchroniseCatalogsAsync();

        await SeedIdentityAsync();

        _logger.LogInformation("Development database initialization completed");
    }

    public async Task SynchroniseCatalogsAsync()
    {
        var buildings = Enum.GetValues<HideoutBuildingEnum>()
            .Where(id => id != HideoutBuildingEnum.None)
            .Select(id =>
            {
                var parameters = id.GetParameters();

                return new HideoutBuildingType
                {
                    Id = id,
                    Name = id.ToString(),
                    Requirement = parameters.Requirement,
                    BuildTime = parameters.BuildTime,
                    Status = parameters.Status
                };
            })
            .ToArray();

        var quests = Enum.GetValues<QuestEnum>()
            .Where(id => id != QuestEnum.None)
            .Select(id =>
            {
                var parameters = id.GetParameters();

                return new Quest
                {
                    Id = id,
                    Name = id.ToString(),
                    PreviousQuestId = parameters.PreviousQuestId,
                    Status = parameters.Status
                };
            })
            .ToArray();

        var items = Enum.GetValues<InventoryItemEnum>()
            .Where(id => id != InventoryItemEnum.None)
            .Select(id => new InventoryItem
            {
                Id = id,
                Name = id.ToString(),
                MaxCount = byte.MaxValue
            })
            .ToArray();

        var recipes = Enum.GetValues<CraftingRecipeEnum>()
            .Where(id => id != CraftingRecipeEnum.None)
            .Select(id =>
            {
                var definition = id.GetDefinition();

                return new CraftingRecipe
                {
                    Id = id,
                    Name = id.ToString(),
                    Type = definition.Type,
                    Requirement = definition.Requirement,
                    Reward = definition.Reward,
                    Status = definition.Status
                };
            })
            .ToArray();

        // Keep the reference checks and deletes in one transaction so a serving instance
        // cannot add a character quest between the check and a cascading catalog delete.
        await using var transaction = _context.Database.IsRelational()
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        if (_context.Database.IsSqlServer())
        {
            // Serialize startup writers before they acquire shared catalog locks.
            _logger.LogDebug("Acquiring the SQL Server catalog synchronization lock");

            await _context.Database.ExecuteSqlRawAsync("""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = N'ProjectX.CatalogSynchronization',
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 15000;

                IF @result < 0
                BEGIN
                    DECLARE @message nvarchar(2048) = CONCAT('Catalog synchronization lock failed (sp_getapplock result ', @result, ').');
                    THROW 51000, @message, 1;
                END;
                """);
        }

        var existingBuildings = await _context.HideoutBuildingTypes
            .ToDictionaryAsync(building => building.Id);

        var existingQuests = await _context.Quests
            .ToDictionaryAsync(quest => quest.Id);

        var retiredBuildingIds = existingBuildings.Keys
            .Except(buildings.Select(building => building.Id))
            .ToArray();

        var retiredQuestIds = existingQuests.Keys
            .Except(quests.Select(quest => quest.Id))
            .ToArray();

        await EnsureRetiredCatalogEntriesAreUnusedAsync(retiredBuildingIds, retiredQuestIds);

        var existingItems = await _context.InventoryItems
            .ToDictionaryAsync(item => item.Id);

        var existingRecipes = await _context.CraftingRecipes
            .ToDictionaryAsync(recipe => recipe.Id);

        SynchroniseCatalog(existingBuildings, buildings, building => building.Id);
        SynchroniseCatalog(existingQuests, quests, quest => quest.Id);
        SynchroniseCatalog(existingItems, items, item => item.Id);
        SynchroniseCatalog(existingRecipes, recipes, recipe => recipe.Id);

        var states = _context.ChangeTracker.Entries()
            .Where(entry => entry.Entity is HideoutBuildingType or Quest or InventoryItem or CraftingRecipe)
            .Select(entry => entry.State)
            .ToArray();

        await _context.SaveChangesAsync();

        if (transaction != null)
        {
            await transaction.CommitAsync();
        }

        _logger.LogInformation(
            "Synchronized catalogs. Added: {Added}, updated: {Updated}, removed: {Removed}",
            states.Count(state => state == EntityState.Added),
            states.Count(state => state == EntityState.Modified),
            states.Count(state => state == EntityState.Deleted));
    }

    private async Task EnsureRetiredCatalogEntriesAreUnusedAsync(HideoutBuildingEnum[] buildingIds, QuestEnum[] questIds)
    {
        var retiredBuildingIdsInUse = buildingIds.Length == 0
            ? []
            : await _context.CharacterHideouts
                .Where(building => buildingIds.Contains(building.HideoutBuildingTypeId))
                .Select(building => building.HideoutBuildingTypeId)
                .Distinct()
                .ToArrayAsync();

        var retiredQuestIdsInUse = questIds.Length == 0
            ? []
            : await _context.CharacterQuests
                .Where(quest => questIds.Contains(quest.QuestId))
                .Select(quest => quest.QuestId)
                .Distinct()
                .ToArrayAsync();

        if (retiredBuildingIdsInUse.Length > 0 || retiredQuestIdsInUse.Length > 0)
        {
            var message = $"Catalog synchronization would remove entries still used by player data. "
                + $"Hideout building IDs: [{string.Join(", ", retiredBuildingIdsInUse)}]; "
                + $"quest IDs: [{string.Join(", ", retiredQuestIdsInUse)}].";

            _logger.LogError("{CatalogSynchronizationError}", message);

            throw new InvalidOperationException(message);
        }
    }

    private void SynchroniseCatalog<TEntity, TId>(Dictionary<TId, TEntity> existing, TEntity[] definitions, Func<TEntity, TId> getId)
        where TEntity : BaseAuditableEntity
        where TId : struct, Enum
    {
        var catalog = _context.Set<TEntity>();

        foreach (var definition in definitions)
        {
            if (existing.Remove(getId(definition), out var row))
            {
                definition.ModDate = row.ModDate;
                _context.Entry(row).CurrentValues.SetValues(definition);
            }
            else
            {
                catalog.Add(definition);
            }
        }

        catalog.RemoveRange(existing.Values);
    }

    #region Development seed data

    private async Task SeedIdentityAsync()
    {
        await CreateRoleAsync(Roles.Server);
        await CreateRoleAsync(Roles.Client);

        await CreateUserAsync("server1@localhost", "Server1!", Roles.Server, LanguageEnum.en);
        await CreateUserAsync("server2@localhost", "Server2!", Roles.Server, LanguageEnum.pl);

        await CreateUserAsync("user1@localhost", "User1!", Roles.Client, LanguageEnum.en);
        await CreateUserAsync("user2@localhost", "User2!", Roles.Client, LanguageEnum.pl);
    }

    private async Task CreateRoleAsync(string role)
    {
        if (_roleManager.Roles.All(x => x.Name != role))
        {
            await _roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    private async Task CreateUserAsync(string userName, string password, string role, LanguageEnum language)
    {
        if (_userManager.Users.Any(x => x.UserName == userName))
        {
            return;
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = userName,
            Language = language
        };

        await _userManager.CreateAsync(user, password);

        await _userManager.AddToRoleAsync(user, role);

        var character = new Character
        {
            ApplicationUserId = user.Id,
            Name = userName.Split('@')[0],
            Status = StatusEnum.Active,
            Health = 100,
            MaxHealth = 100,
            Strength = 1,
            Dexterity = 1,
            Speed = 1,
            Intellect = 1,
            Armor = 1,
            HelmetType = InventoryItemEnum.HelmetTemplate,
            ChestType = InventoryItemEnum.ChestTemplate,
            BootsType = InventoryItemEnum.BootsTemplate,
            WeaponType = InventoryItemEnum.WeaponTemplate,
            AmmoType = InventoryItemEnum.AmmoTemplate,
            FishingToolType = InventoryItemEnum.BasicFishingRod,
            HerbalismToolType = InventoryItemEnum.BasicSickle,
            LumberjackToolType = InventoryItemEnum.BasicAxe,
            MiningToolType = InventoryItemEnum.BasicPickaxe,
            CharacterInventory = CreateStartingInventory()
        };

        character.AddTransform(new CharacterTransform
        {
            PositionX = 3.562874f,
            PositionY = 1.41359f,
            PositionZ = 4.244279f
        });

        _context.Characters.Add(character);

        var settings = new CharacterSettings { Character = character };
        settings.Update(language, new InventoryItemEnum[CharacterSettings.ActionBarSlotCount]);
        _context.CharacterSettings.Add(settings);

        await _context.SaveChangesAsync();

        _logger.LogDebug(
            "Created development user {UserName} with role {Role} and character {CharacterId}, with profession tools equipped and {OccupiedSlots}/{InventoryCapacity} inventory slots filled",
            userName,
            role,
            character.Id,
            character.CharacterInventory.Inventory.Items.Count,
            character.CharacterInventory.Count);
    }

    private static CharacterInventory CreateStartingInventory()
    {
        var inventory = new CharacterInventory
        {
            Inventory = new InventoryState(
            [
                new InventorySlot(InventoryItemEnum.HealthPotion, 4),
                new InventorySlot(InventoryItemEnum.AmmoArrow3, InventorySlot.MaxStackSize),
                new InventorySlot(InventoryItemEnum.IronBow, 1),
                new InventorySlot(InventoryItemEnum.Fish, 5),
                new InventorySlot(InventoryItemEnum.IronBoots, 1),
                new InventorySlot(InventoryItemEnum.Currency, InventorySlot.MaxStackSize),
                new InventorySlot(InventoryItemEnum.Currency, InventorySlot.MaxStackSize),
            ]),
            Count = 20
        };

        var requirements = new List<CraftingRecipeItem>();

        var buildings = Enum.GetValues<HideoutBuildingEnum>()
            .Where(building => building != HideoutBuildingEnum.None);

        foreach (var building in buildings)
        {
            var parameters = building.GetParameters();

            if (parameters.Status != StatusEnum.Active || parameters.BuildTime <= 0)
            {
                continue;
            }

            requirements.AddRange(parameters.Requirement.Items);

            for (var level = 1; UpgradeableHideoutState.UpgradeTime(building, level) > 0; level++)
            {
                requirements.AddRange(UpgradeableHideoutState.UpgradeRequirement(building, level).Items);
            }
        }

        var materialsByType = requirements
            .GroupBy(item => item.Type);

        foreach (var material in materialsByType)
        {
            var count = material
                .Sum(item => item.Count);

            if (!inventory.Inventory.Add(material.Key, count, inventory.Count))
            {
                throw new InvalidOperationException(
                    $"Development inventory capacity {inventory.Count} cannot fit seed material {material.Key} ({count}).");
            }
        }

        return inventory;
    }

    #endregion
}
