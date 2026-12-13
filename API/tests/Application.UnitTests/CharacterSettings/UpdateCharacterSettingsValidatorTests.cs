using ProjectX.Application.CharacterSettings.Commands.UpdateCharacterSettings;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;

namespace ProjectX.Application.UnitTests.CharacterSettings;

public class UpdateCharacterSettingsValidatorTests
{
    [Theory]
    [InlineData("F", false)]
    [InlineData("B", false)]
    [InlineData("W", false)]
    [InlineData("MouseLeft", false)]
    [InlineData("Digit1", false)]
    [InlineData("Escape", false)]
    [InlineData("f1", false)]
    [InlineData(null, false)]
    [InlineData("Equals", true)]
    [InlineData("F1", true)]
    [InlineData("MouseMiddle", true)]
    public void ValidatesShortcutAvailabilityAndConflicts(string? key, bool expectedResult)
    {
        var validator = new UpdateCharacterSettingsValidator();
        var preferences = new GameplayPreferences { AutoRunKey = key! };
        var command = new UpdateCharacterSettingsCommand(42, GameplayPreferences: preferences);

        var result = validator.Validate(command);

        Assert.Equal(expectedResult, result.IsValid);
    }

    [Theory]
    [InlineData(24, 50, 60, false)]
    [InlineData(251, 50, 60, false)]
    [InlineData(100, -1, 60, false)]
    [InlineData(100, 101, 60, false)]
    [InlineData(100, 50, 90, false)]
    [InlineData(25, 0, 0, true)]
    [InlineData(250, 100, 144, true)]
    public void ValidatesSensitivityVolumeAndFrameRate(int sensitivity, int volume, int frameRate, bool expectedResult)
    {
        var validator = new UpdateCharacterSettingsValidator();
        var preferences = new GameplayPreferences { MouseSensitivity = sensitivity, MasterVolume = volume, FrameRateLimit = frameRate };
        var command = new UpdateCharacterSettingsCommand(42, GameplayPreferences: preferences);

        var result = validator.Validate(command);

        Assert.Equal(expectedResult, result.IsValid);
    }

    [Fact]
    public void RejectsInvalidActionBarShortcutLists()
    {
        var validator = new UpdateCharacterSettingsValidator();
        var preferences = new GameplayPreferences();
        var defaultKeys = preferences.ActionBarKeys;

        var missingSlot = preferences with { ActionBarKeys = defaultKeys.RemoveAt(0) };
        var reusedKey = preferences with { ActionBarKeys = defaultKeys.SetItem(0, preferences.JumpKey) };
        var mouseKey = preferences with { ActionBarKeys = defaultKeys.SetItem(0, "MouseMiddle") };

        Assert.False(validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: missingSlot)).IsValid);
        Assert.False(validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: reusedKey)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: mouseKey)).IsValid);
    }

    [Fact]
    public void ValidatesEachAudioVolumeIndependently()
    {
        var validator = new UpdateCharacterSettingsValidator();
        var preferences = new GameplayPreferences { MusicVolume = 101, EffectsVolume = -1, VoiceVolume = 101 };
        var muted = new GameplayPreferences { MusicVolume = 0, EffectsVolume = 0, VoiceVolume = 0 };

        var result = validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: preferences));
        var mutedResult = validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: muted));

        Assert.Contains(result.Errors, error => error.PropertyName == "GameplayPreferences.MusicVolume");
        Assert.Contains(result.Errors, error => error.PropertyName == "GameplayPreferences.EffectsVolume");
        Assert.Contains(result.Errors, error => error.PropertyName == "GameplayPreferences.VoiceVolume");
        Assert.True(mutedResult.IsValid);
    }

    [Theory]
    [InlineData(null, 100, true)]
    [InlineData(LanguageEnum.pl, 90, true)]
    [InlineData(LanguageEnum.en, 120, true)]
    [InlineData((LanguageEnum)99, 100, false)]
    [InlineData(LanguageEnum.pl, 110, false)]
    public void ValidatesNarrationLanguageAndTextScale(LanguageEnum? narrationLanguage, int textScalePercent, bool expectedResult)
    {
        var validator = new UpdateCharacterSettingsValidator();
        var preferences = new GameplayPreferences
        {
            NarrationLanguage = narrationLanguage,
            TextScalePercent = textScalePercent
        };
        var command = new UpdateCharacterSettingsCommand(42, GameplayPreferences: preferences);

        var result = validator.Validate(command);

        Assert.Equal(expectedResult, result.IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(11)]
    public void RejectsWrongSlotCount(int length)
    {
        Assert.False(new UpdateCharacterSettingsValidator().Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, new InventoryItemEnum[length])).IsValid);
    }

    [Fact]
    public void AllowsEachSettingIndependentlyOrTogether()
    {
        var validator = new UpdateCharacterSettingsValidator();
        var slots = new InventoryItemEnum[10];
        var preferences = new GameplayPreferences();

        Assert.False(validator.Validate(new UpdateCharacterSettingsCommand(42)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, ActionBars: slots)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, ActionBars: slots, GameplayPreferences: preferences)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, GameplayPreferences: preferences)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, GameplayPreferences: preferences)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, slots)).IsValid);
        Assert.True(validator.Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, slots, preferences)).IsValid);
    }

    [Fact]
    public void RejectsInvalidLanguageWithOrWithoutSlots()
    {
        var validator = new UpdateCharacterSettingsValidator();

        Assert.False(validator.Validate(new UpdateCharacterSettingsCommand(42, (LanguageEnum)99)).IsValid);
        Assert.False(validator.Validate(new UpdateCharacterSettingsCommand(42, (LanguageEnum)99, new InventoryItemEnum[10])).IsValid);
    }

    [Theory]
    [InlineData(InventoryItemEnum.Can)]
    [InlineData(InventoryItemEnum.HelmetTemplate)]
    [InlineData(InventoryItemEnum.FishingToolTemplate)]
    [InlineData(InventoryItemEnum.HerbalismToolTemplate)]
    [InlineData(InventoryItemEnum.LumberjackToolTemplate)]
    [InlineData(InventoryItemEnum.MiningToolTemplate)]
    [InlineData((InventoryItemEnum)9999)]
    public void RejectsNonUsableItems(InventoryItemEnum type)
    {
        var slots = new InventoryItemEnum[10];

        slots[3] = type;

        Assert.False(new UpdateCharacterSettingsValidator().Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, slots)).IsValid);
    }

    [Theory]
    [InlineData(InventoryItemEnum.Currency)]
    [InlineData(InventoryItemEnum.None)]
    [InlineData(InventoryItemEnum.HealthPotion)]
    [InlineData(InventoryItemEnum.StrengthPotion)]
    [InlineData(InventoryItemEnum.SpeedPotion)]
    [InlineData(InventoryItemEnum.IronBow)]
    [InlineData(InventoryItemEnum.ScoutHelmet)]
    [InlineData(InventoryItemEnum.GuardChest)]
    [InlineData(InventoryItemEnum.TrailBoots)]
    [InlineData(InventoryItemEnum.BalancedSword)]
    [InlineData(InventoryItemEnum.AmmoOil3)]
    [InlineData(InventoryItemEnum.BasicFishingRod)]
    [InlineData(InventoryItemEnum.FineFishingRod)]
    [InlineData(InventoryItemEnum.BasicSickle)]
    [InlineData(InventoryItemEnum.FineSickle)]
    [InlineData(InventoryItemEnum.BasicAxe)]
    [InlineData(InventoryItemEnum.FineAxe)]
    [InlineData(InventoryItemEnum.BasicPickaxe)]
    [InlineData(InventoryItemEnum.FinePickaxe)]
    [InlineData(InventoryItemEnum.FishingPotion)]
    [InlineData(InventoryItemEnum.HerbalismPotion)]
    [InlineData(InventoryItemEnum.LumberjackPotion)]
    [InlineData(InventoryItemEnum.MiningPotion)]
    public void AcceptsUsableItemsAndEmptySlots(InventoryItemEnum type)
    {
        var slots = new InventoryItemEnum[10];

        slots[9] = type;

        Assert.True(new UpdateCharacterSettingsValidator().Validate(new UpdateCharacterSettingsCommand(42, LanguageEnum.en, slots)).IsValid);
    }
}
