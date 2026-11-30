using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProjectX.Application.CharacterStashes;
using ProjectX.Application.Common.Exceptions;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;
using ProjectX.Domain.Inventory;
using ProjectX.Infrastructure.Persistance;

namespace ProjectX.Infrastructure.IntegrationTests.Application;

public class CharacterStashTests
{
    private static readonly HideoutStateSerializer Serializer = new();

    [Fact]
    public async Task Stash_IsPrivateToTheBuiltCharacterAndRejectsForeignCharacter()
    {
        await using var context = CreateContext();
        context.Characters.AddRange(Character(41, "owner", 10), Character(42, "owner", 0),
            Character(43, "owner", 0), Character(99, "foreign", 0));
        context.CharacterHideouts.AddRange(BuiltStash(41), BuiltStash(42));

        await context.SaveChangesAsync();

        var first = Handler(context, 41);
        var empty = await first.Handle(new(StashOperationEnum.Read), default);

        Assert.Equal(24, empty.Count);
        Assert.Empty(empty.Inventory!.Items);

        var stored = await first.Handle(new(StashOperationEnum.Deposit, 0, 0, 23, InventoryItemEnum.HealthPotion, 10), default);
        var other = await Handler(context, 42).Handle(new(StashOperationEnum.Read), default);
        var unbuilt = await Handler(context, 43).Handle(new(StashOperationEnum.Read), default);

        Assert.Equal(StashStatusEnum.Applied, stored.Status);
        Assert.Equal(10, stored.Inventory!.Items[23].Count);
        Assert.Empty(other.Inventory!.Items);
        Assert.Equal(0, other.Revision);
        Assert.Equal(StashStatusEnum.Changed, unbuilt.Status);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(context, 99).Handle(new(StashOperationEnum.Read), default));
    }

    [Fact]
    public async Task Transfer_UpdatesCollectInBothDirectionsAndRejectsReplay()
    {
        await using var context = CreateContext();
        var character = Character(41, "owner", 10);
        var quest = new Quest
        {
            Id = QuestEnum.Collect2HealthPotions,
            Name = "Collect",

        };
        var progress = new CharacterQuest
        {
            Character = character,
            Quest = quest,
            Status = CharacterQuestStatusEnum.Finished,
            Progress = 10
        };
        context.AddRange(character, quest, progress, BuiltStash(41));

        await context.SaveChangesAsync();

        var handler = Handler(context, 41);
        var deposit = new AccessCharacterStashCommand(StashOperationEnum.Deposit, 0, 0, null, InventoryItemEnum.HealthPotion, 10);
        var result = await handler.Handle(deposit, default);

        Assert.Equal(StashStatusEnum.Applied, result.Status);
        Assert.Equal(0, progress.Progress);
        Assert.Equal(CharacterQuestStatusEnum.Accepted, progress.Status);
        Assert.Equal(StashStatusEnum.Changed, (await handler.Handle(deposit, default)).Status);

        result = await handler.Handle(new(StashOperationEnum.Withdraw, 1, 0, null, InventoryItemEnum.HealthPotion, 10), default);

        Assert.Equal(StashStatusEnum.Applied, result.Status);
        Assert.Equal(10, progress.Progress);
        Assert.Equal(CharacterQuestStatusEnum.Finished, progress.Status);
        Assert.True(result.Inventory!.Items[0].Type == InventoryItemEnum.None);
    }

    [Theory]
    [InlineData(StashOperationEnum.Deposit)]
    [InlineData(StashOperationEnum.Withdraw)]
    public async Task FullDestination_PreservesBothInventories(StashOperationEnum operation)
    {
        await using var context = CreateContext();
        var character = Character(41, "owner", operation == StashOperationEnum.Deposit ? 30 : 1024);
        character.CharacterInventory.Count = 1;
        var storedCount = operation == StashOperationEnum.Deposit ? 1024 : 30;
        var slots = Enumerable.Range(0, 24)
            .Select(index => index == 0
                ? new InventorySlot(InventoryItemEnum.HealthPotion, storedCount)
                : new InventorySlot(InventoryItemEnum.Wood, 1024))
            .ToArray();
        var stash = BuiltStash(41, new StashState
        {
            Storage = new(slots)
        });
        context.AddRange(character, stash);

        await context.SaveChangesAsync();

        var result = await Handler(context, 41).Handle(new(operation, 0, 0, null, InventoryItemEnum.HealthPotion, 30), default);

        Assert.Equal(StashStatusEnum.Full, result.Status);
        Assert.Equal(1054, character.CharacterInventory.Inventory.GetCount(InventoryItemEnum.HealthPotion)
            + Serializer.Deserialize<StashState>(stash.Data).Storage.GetCount(InventoryItemEnum.HealthPotion));
        Assert.Equal(0, stash.Revision);
        Assert.False(context.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task SplitMoveAndStaleSource_PreserveItemsAndPositions()
    {
        await using var context = CreateContext();
        context.AddRange(Character(41, "owner", 0), BuiltStash(41, new StashState
        {
            Storage = new([new InventorySlot(InventoryItemEnum.HealthPotion, 11)])
        }));

        await context.SaveChangesAsync();

        var handler = Handler(context, 41);
        var result = await handler.Handle(new(StashOperationEnum.Split, 0, 0, null, InventoryItemEnum.HealthPotion, 11), default);

        Assert.Equal(new[] { 6, 5 }, result.Inventory!.Items.Select(x => x.Count));

        result = await handler.Handle(new(StashOperationEnum.Move, 1, 1, 23, InventoryItemEnum.HealthPotion, 5), default);

        Assert.Equal(0, result.Inventory!.Items[1].Count);
        Assert.Equal(5, result.Inventory.Items[23].Count);

        result = await handler.Handle(new(StashOperationEnum.Withdraw, 2, 23, null, InventoryItemEnum.HealthPotion, 6), default);

        Assert.Equal(StashStatusEnum.Changed, result.Status);
        var building = await context.CharacterHideouts.SingleAsync();

        Assert.Equal(11, Serializer.Deserialize<StashState>(building.Data).Storage.GetCount(InventoryItemEnum.HealthPotion));
    }

    [Fact]
    public async Task ConcurrentBuildingRevision_RejectsLostUpdate()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var first = new ApplicationDbContext(options);
        first.AddRange(Character(41, "owner", 10), BuiltStash(41));

        await first.SaveChangesAsync();

        await using var second = new ApplicationDbContext(options);
        await Handler(second, 41).Handle(new(StashOperationEnum.Read), default);

        var deposit = new AccessCharacterStashCommand(StashOperationEnum.Deposit, 0, 0, null, InventoryItemEnum.HealthPotion, 10);
        var applied = await Handler(first, 41).Handle(deposit, default);
        var stale = await Handler(second, 41).Handle(deposit, default);

        Assert.Equal(StashStatusEnum.Applied, applied.Status);
        Assert.Equal(StashStatusEnum.Changed, stale.Status);

        await using var reloaded = new ApplicationDbContext(options);
        var final = await Handler(reloaded, 41).Handle(new(StashOperationEnum.Read), default);

        Assert.Equal(1, final.Revision);
        Assert.Equal(10, final.Inventory!.Items[0].Count);
        Assert.Equal(0, final.CharacterInventory!.Inventory.Items[0].Count);
    }

    [Fact]
    public async Task StashUnlocksNewSlotsAfterUpgradeDeadlineWithoutChangingExistingPositions()
    {
        await using var context = CreateContext();
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var state = new StashState { UpgradeEndsAt = now };
        var building = BuiltStash(41, state);
        building.BuildEndsAt = now.AddSeconds(-5);
        context.AddRange(Character(41, "owner", 10), building);

        await context.SaveChangesAsync();

        var deposit = new AccessCharacterStashCommand(StashOperationEnum.Deposit, 0, 0, 23, InventoryItemEnum.HealthPotion, 10);
        var constructing = await Handler(context, 41, now.AddSeconds(-6)).Handle(deposit, default);
        var beforeUpgrade = Handler(context, 41, now.AddSeconds(-1));
        var locked = await beforeUpgrade.Handle(deposit with { TargetIndex = 47 }, default);
        var deposited = await beforeUpgrade.Handle(deposit, default);

        Assert.Equal(StashStatusEnum.Changed, constructing.Status);
        Assert.Equal(StashStatusEnum.Full, locked.Status);
        Assert.Equal(StashStatusEnum.Applied, deposited.Status);
        Assert.Equal(24, deposited.Count);

        context.ChangeTracker.Clear();

        var upgraded = Handler(context, 41, now);
        var read = await upgraded.Handle(new(StashOperationEnum.Read), default);
        var moved = await upgraded.Handle(new(StashOperationEnum.Move, read.Revision, 23, 47, InventoryItemEnum.HealthPotion, 10), default);

        Assert.Equal(48, read.Count);
        Assert.Equal(10, read.Inventory!.Items[23].Count);
        Assert.Equal(StashStatusEnum.Applied, moved.Status);
        Assert.Equal(10, moved.Inventory!.Items[47].Count);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static AccessCharacterStashCommandHandler Handler(ApplicationDbContext context, int characterId, DateTimeOffset? now = null)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(x => x.GetId()).Returns("owner");
        user.Setup(x => x.GetCharacterId()).Returns(characterId);

        return new(context, user.Object, new Clock(now ?? DateTimeOffset.UnixEpoch), Serializer,
            NullLogger<AccessCharacterStashCommandHandler>.Instance);
    }

    private static CharacterHideout BuiltStash(int characterId, StashState? state = null) => new()
    {
        CharacterId = characterId,
        HideoutBuildingTypeId = HideoutBuildingEnum.Stash,
        Data = Serializer.Serialize(state ?? new StashState())
    };

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static Character Character(int id, string userId, int count) => new()
    {
        Id = id,
        Name = $"Character{id}",
        ApplicationUserId = userId,
        CharacterInventory = new CharacterInventory
        {
            Id = id,
            Count = 4,
            Inventory = new(count == 0 ? [] : [new InventorySlot(InventoryItemEnum.HealthPotion, count)])
        }
    };
}
