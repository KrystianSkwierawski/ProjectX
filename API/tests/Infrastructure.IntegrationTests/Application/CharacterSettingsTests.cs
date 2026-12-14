using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProjectX.Application.CharacterSettings.Commands.UpdateCharacterSettings;
using ProjectX.Application.CharacterSettings.Queries.GetCharacterSettings;
using ProjectX.Application.Common.Exceptions;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Infrastructure.Persistance;

namespace ProjectX.Infrastructure.IntegrationTests.Application;

public class CharacterSettingsTests
{
    [Fact]
    public async Task Settings_DefaultAndSavedValuesAreScopedToOwnedCharacter()
    {
        await using var context = CreateContext();

        context.Characters.AddRange(
            new Character { Id = 42, ApplicationUserId = "owner", Name = "First" },
            new Character { Id = 43, ApplicationUserId = "owner", Name = "Second" },
            new Character { Id = 99, ApplicationUserId = "foreign", Name = "Foreign" });

        await context.SaveChangesAsync();

        var user = new Mock<ICurrentUserService>();

        user.Setup(x => x.GetId()).Returns("owner");
        user.SetupGet(x => x.Language).Returns(LanguageEnum.pl);

        var read = new GetCharacterSettingsQueryHandler(context, user.Object);
        var write = new UpdateCharacterSettingsCommandHandler(context, user.Object,
            NullLogger<UpdateCharacterSettingsCommandHandler>.Instance);

        var defaults = await read.Handle(new(42), CancellationToken.None);

        Assert.Equal(LanguageEnum.pl, defaults.Language);
        Assert.Equal(new InventoryItemEnum[10], defaults.ActionBars);
        Assert.Equal(0, defaults.GameplayPreferences.MusicVolume);
        Assert.Equivalent(new GameplayPreferences(), defaults.GameplayPreferences, strict: true);
        Assert.Empty(context.CharacterSettings);

        var slots = new InventoryItemEnum[10];

        slots[0] = InventoryItemEnum.HealthPotion;
        slots[9] = InventoryItemEnum.IronSword;

        var preferences = new GameplayPreferences
        {
            AutoRunKey = "F4",
            GearKey = "MouseForward",
            CharacterKey = "L",
            MouseSensitivity = 145,
            InvertMouseY = true,
            MasterVolume = 30,
            MusicVolume = 45,
            EffectsVolume = 60,
            VoiceVolume = 80,
            VSync = true,
            FrameRateLimit = 120,
            NarrationLanguage = LanguageEnum.pl,
            TextScalePercent = 120
        };

        var created = await write.Handle(new(42, GameplayPreferences: preferences), CancellationToken.None);

        Assert.Equal(LanguageEnum.pl, created.Language);
        Assert.Equal(new InventoryItemEnum[10], created.ActionBars);
        Assert.Equivalent(preferences, created.GameplayPreferences, strict: true);

        await write.Handle(new(42, LanguageEnum.en, slots), CancellationToken.None);

        context.ChangeTracker.Clear();

        var saved = await read.Handle(new(42), CancellationToken.None);

        Assert.Equal(LanguageEnum.en, saved.Language);
        Assert.Equal(slots, saved.ActionBars);
        Assert.Equivalent(preferences, saved.GameplayPreferences, strict: true);

        var otherCharacter = await read.Handle(new(43), CancellationToken.None);

        Assert.Equal(new InventoryItemEnum[10], otherCharacter.ActionBars);
        Assert.Equivalent(new GameplayPreferences(), otherCharacter.GameplayPreferences, strict: true);

        var changedPreferences = preferences with { MasterVolume = 10 };

        var written = await write.Handle(new(42, GameplayPreferences: changedPreferences), CancellationToken.None);

        context.ChangeTracker.Clear();

        var withoutBindingChange = await read.Handle(new(42), CancellationToken.None);

        Assert.Single(context.CharacterSettings);
        Assert.Equal(slots, written.ActionBars);
        Assert.Equal(LanguageEnum.en, withoutBindingChange.Language);
        Assert.Equal(slots, withoutBindingChange.ActionBars);
        Assert.Equivalent(changedPreferences, withoutBindingChange.GameplayPreferences, strict: true);

        await write.Handle(new(42, LanguageEnum.pl), CancellationToken.None);
        context.ChangeTracker.Clear();

        var afterLanguageChange = await read.Handle(new(42), CancellationToken.None);

        Assert.Equal(LanguageEnum.pl, afterLanguageChange.Language);
        Assert.Equal(slots, afterLanguageChange.ActionBars);
        Assert.Equivalent(changedPreferences, afterLanguageChange.GameplayPreferences, strict: true);

        user.SetupGet(x => x.Language).Returns(LanguageEnum.en);

        var reboundSlots = new InventoryItemEnum[10];

        reboundSlots[5] = InventoryItemEnum.FishingPotion;

        var rebound = await write.Handle(new(42, ActionBars: reboundSlots), CancellationToken.None);

        context.ChangeTracker.Clear();

        var savedBindings = await read.Handle(new(42), CancellationToken.None);

        Assert.Equal(LanguageEnum.pl, rebound.Language);
        Assert.Equal(LanguageEnum.pl, savedBindings.Language);
        Assert.Equal(reboundSlots, savedBindings.ActionBars);
        Assert.Equivalent(changedPreferences, savedBindings.GameplayPreferences, strict: true);

        user.SetupGet(x => x.Language).Returns(LanguageEnum.pl);

        var createdFromBindings = await write.Handle(new(43, ActionBars: reboundSlots), CancellationToken.None);

        context.ChangeTracker.Clear();

        var savedDefaults = await read.Handle(new(43), CancellationToken.None);

        Assert.Equal(LanguageEnum.pl, createdFromBindings.Language);
        Assert.Equal(LanguageEnum.pl, savedDefaults.Language);
        Assert.Equal(reboundSlots, savedDefaults.ActionBars);
        Assert.Equivalent(new GameplayPreferences(), savedDefaults.GameplayPreferences, strict: true);

        await Assert.ThrowsAsync<NotFoundException>(() => read.Handle(new(99), CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => write.Handle(new(99, GameplayPreferences: changedPreferences), CancellationToken.None));

        Assert.False(await context.CharacterSettings.AnyAsync(x => x.CharacterId == 99));
    }

    [Fact]
    public void SettingsConverter_PreservesEmptyPositionsDuplicatesAndSnapshotIsolation()
    {
        using var context = CreateContext();

        var property = context.Model.FindEntityType(typeof(CharacterSettings))!.FindProperty(nameof(CharacterSettings.ActionBars))!;

        var converter = property.GetValueConverter()!;
        var comparer = property.GetValueComparer()!;

        var slots = new InventoryItemEnum[10];

        slots[0] = slots[9] = InventoryItemEnum.HealthPotion;

        var copy = Assert.IsType<InventoryItemEnum[]>(converter.ConvertFromProvider(converter.ConvertToProvider(slots)));
        var snapshot = comparer.Snapshot(slots);

        Assert.Equal(slots, copy);

        slots[0] = InventoryItemEnum.None;

        Assert.False(comparer.Equals(slots, snapshot));
    }

    [Fact]
    public void PreferencesConverter_RestoresDefaultsFromMigratedRowsAndRoundTripsCustomValues()
    {
        using var context = CreateContext();

        var property = context.Model.FindEntityType(typeof(CharacterSettings))!
            .FindProperty(nameof(CharacterSettings.GameplayPreferences))!;
        var converter = property.GetValueConverter()!;
        var defaults = new GameplayPreferences();
        var legacyPreferences = defaults with { AutoRunKey = "F8", MasterVolume = 67 };
        var preferences = legacyPreferences with
        {
            ActionBarKeys = defaults.ActionBarKeys.SetItem(0, "MouseMiddle"),
            MusicVolume = 42,
            NarrationLanguage = LanguageEnum.en,
            TextScalePercent = 90
        };

        var migrated = converter.ConvertFromProvider("{}");
        var legacy = Assert.IsType<GameplayPreferences>(
            converter.ConvertFromProvider("""{"AutoRunKey":"F8","MasterVolume":67}"""));
        var serialized = Assert.IsType<string>(converter.ConvertToProvider(preferences));
        var restored = converter.ConvertFromProvider(serialized);

        Assert.Equivalent(defaults, migrated, strict: true);
        Assert.Equivalent(legacyPreferences, legacy, strict: true);
        Assert.Null(legacy.NarrationLanguage);
        Assert.Equal(100, legacy.TextScalePercent);
        Assert.InRange(serialized.Length, 1, property.GetMaxLength()!.Value);
        Assert.Equivalent(preferences, restored, strict: true);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
