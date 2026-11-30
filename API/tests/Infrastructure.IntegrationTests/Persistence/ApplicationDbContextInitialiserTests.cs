using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Application.Hideouts;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Infrastructure.Identity;
using ProjectX.Infrastructure.Persistance;
using ProjectX.Infrastructure.Persistance.Interceptors;

namespace ProjectX.Infrastructure.IntegrationTests.Persistence;

public class ApplicationDbContextInitialiserTests
{
    private const short RetiredCatalogId = 30_000;

    [Fact]
    public async Task DevelopmentCharacters_StartWithToolsAndCanBuildAndUpgradeTheEntireHideout()
    {
        await using var provider = CreateProvider(new Clock());
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.InitialiseAsync();

        context.ChangeTracker.Clear();
        var characters = await context.Characters
            .AsNoTracking()
            .Include(x => x.CharacterInventory)
            .ToArrayAsync();

        Assert.NotEmpty(characters);
        Assert.All(characters, character =>
        {
            Assert.Equal(InventoryItemEnum.BasicFishingRod, character.FishingToolType);
            Assert.Equal(InventoryItemEnum.BasicSickle, character.HerbalismToolType);
            Assert.Equal(InventoryItemEnum.BasicAxe, character.LumberjackToolType);
            Assert.Equal(InventoryItemEnum.BasicPickaxe, character.MiningToolType);
            Assert.InRange(character.CharacterInventory.Inventory.Items.Count, 1, character.CharacterInventory.Count);
        });

        var tester = characters
            .Where(character => character.Name == "user1")
            .Single();

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(user => user.GetId()).Returns(tester.ApplicationUserId);
        currentUser.Setup(user => user.GetCharacterId()).Returns(tester.Id);

        var clock = new Clock();
        var handler = new AccessHideoutCommandHandler(context, currentUser.Object, clock,
            NullLogger<AccessHideoutCommandHandler>.Instance, new HideoutStateSerializer());

        var initial = await handler.Handle(new(), default);
        var constructible = initial.Buildings
            .Where(building => building.BuildTime > 0)
            .ToArray();

        Assert.NotEmpty(constructible);

        foreach (var building in constructible)
        {
            var built = await handler.Handle(new(building.Id), default);

            Assert.Equal("Applied", built.Outcome);
            clock.AdvanceTo(GetBuilding(built, building.Id).BuildEndsAt!.Value);

            var completed = await handler.Handle(new(), default);
            var current = GetBuilding(completed, building.Id);

            while (current.UpgradeTime > 0)
            {
                var (level, revision, _) = GetUpgradeState(current);

                var upgrading = await handler.Handle(new(building.Id, HideoutOperationEnum.Upgrade,
                    Revision: revision), default);

                Assert.Equal("Applied", upgrading.Outcome);

                var (_, _, deadline) = GetUpgradeState(GetBuilding(upgrading, building.Id));
                clock.AdvanceTo(deadline!.Value);

                completed = await handler.Handle(new(), default);
                current = GetBuilding(completed, building.Id);

                Assert.Equal(level + 1, GetUpgradeState(current).Level);
            }
        }
    }

    [Fact]
    public async Task SynchroniseCatalogs_UpdatesInsertsAndDeletesWithoutChangingPlayerState()
    {
        var clock = new Clock();
        await using var provider = CreateProvider(clock);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.InitialiseAsync();

        var building = (await context.HideoutBuildingTypes.FindAsync(HideoutBuildingEnum.Stash))!;
        var quest = (await context.Quests.FindAsync(QuestEnum.Collect2Cans))!;
        var item = (await context.InventoryItems.FindAsync(InventoryItemEnum.Wood))!;
        var recipe = (await context.CraftingRecipes.FindAsync(CraftingRecipeEnum.CookedFish))!;
        var retiredItem = (InventoryItemEnum)RetiredCatalogId;
        var characterId = await context.Characters
            .Where(character => character.Name == "user1")
            .Select(character => character.Id)
            .SingleAsync();

        var hideout = new CharacterHideout { CharacterId = characterId, HideoutBuildingTypeId = building.Id };
        var progress = new CharacterQuest { CharacterId = characterId, QuestId = quest.Id, Progress = 1 };

        building.Requirement = new([], 0);
        quest.PreviousQuestId = QuestEnum.None;
        item.MaxCount = 1;
        recipe.Requirement = new([], 0);
        context.CharacterHideouts.Add(hideout);
        context.CharacterQuests.Add(progress);
        context.InventoryItems.Add(new InventoryItem { Id = retiredItem, Name = "Retired", MaxCount = 1 });
        context.InventoryItems.Remove((await context.InventoryItems.FindAsync(InventoryItemEnum.CopperOre))!);

        await context.SaveChangesAsync();

        var updateTime = clock.GetUtcNow().AddMinutes(1);
        clock.AdvanceTo(updateTime);

        await initialiser.SynchroniseCatalogsAsync();

        Assert.Equal(HideoutBuildingEnum.Stash.GetParameters().Requirement.Items, building.Requirement.Items);
        Assert.Equal(QuestEnum.Collect2Cans.GetParameters().PreviousQuestId, quest.PreviousQuestId);
        Assert.Equal(byte.MaxValue, item.MaxCount);
        Assert.Equal(CraftingRecipeEnum.CookedFish.GetDefinition().Requirement.Items, recipe.Requirement.Items);
        Assert.Null(await context.InventoryItems.FindAsync(retiredItem));
        Assert.NotNull(await context.InventoryItems.FindAsync(InventoryItemEnum.CopperOre));
        Assert.Equal(updateTime, building.ModDate);

        context.ChangeTracker.Clear();
        clock.AdvanceTo(updateTime.AddMinutes(1));

        await initialiser.SynchroniseCatalogsAsync();

        Assert.Equal(updateTime, (await context.HideoutBuildingTypes.FindAsync(building.Id))!.ModDate);
        Assert.Equal(1, (await context.CharacterQuests.FindAsync(progress.Id))!.Progress);
        Assert.NotNull(await context.CharacterHideouts.FindAsync(hideout.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SynchroniseCatalogs_RejectsRetiringCatalogEntriesUsedByPlayerState(bool retireQuest)
    {
        await using var provider = CreateProvider(new Clock());
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.InitialiseAsync();

        var characterId = await context.Characters
            .Where(character => character.Name == "user1")
            .Select(character => character.Id)
            .SingleAsync();

        if (retireQuest)
        {
            var retiredQuest = new Quest { Id = (QuestEnum)RetiredCatalogId, Name = "Retired quest" };
            context.CharacterQuests.Add(new CharacterQuest { CharacterId = characterId, Quest = retiredQuest });
        }
        else
        {
            var retiredBuilding = new HideoutBuildingType
            {
                Id = (HideoutBuildingEnum)RetiredCatalogId,
                Name = "Retired building",
                Requirement = new([], 0)
            };
            context.CharacterHideouts.Add(new CharacterHideout { CharacterId = characterId, HideoutBuildingType = retiredBuilding });
        }

        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => initialiser.SynchroniseCatalogsAsync());

        Assert.Contains(RetiredCatalogId.ToString(), failure.Message);
        Assert.False(context.ChangeTracker.HasChanges());
        if (retireQuest)
        {
            Assert.Equal((QuestEnum)RetiredCatalogId, (await context.CharacterQuests.SingleAsync()).QuestId);
        }
        else
        {
            Assert.Equal((HideoutBuildingEnum)RetiredCatalogId, (await context.CharacterHideouts.SingleAsync()).HideoutBuildingTypeId);
        }
    }

    private static ServiceProvider CreateProvider(TimeProvider clock)
    {
        var services = new ServiceCollection();
        var databaseName = Guid.NewGuid().ToString();

        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options => options
            .UseInMemoryDatabase(databaseName)
            .AddInterceptors(new AuditableEntityInterceptor(clock)));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        services.AddScoped<ApplicationDbContextInitialiser>();

        return services.BuildServiceProvider();
    }

    private static HideoutBuildingDto GetBuilding(HideoutDto hideout, HideoutBuildingEnum id) => hideout.Buildings
        .Where(building => building.Id == id)
        .Single();

    private static (int Level, long Revision, DateTimeOffset? Deadline) GetUpgradeState(HideoutBuildingDto building)
    {
        var resource = building.Farm ?? building.Resource;

        return resource != null
            ? (resource.Level, resource.Revision, resource.UpgradeEndsAt)
            : (building.Stash!.Level, building.Stash.Revision, building.Stash.UpgradeEndsAt);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void AdvanceTo(DateTimeOffset deadline) => _now = deadline;
    }
}
