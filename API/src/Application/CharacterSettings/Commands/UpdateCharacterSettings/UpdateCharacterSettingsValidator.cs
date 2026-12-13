using FluentValidation;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;

namespace ProjectX.Application.CharacterSettings.Commands.UpdateCharacterSettings;

public class UpdateCharacterSettingsValidator : AbstractValidator<UpdateCharacterSettingsCommand>
{
    public UpdateCharacterSettingsValidator()
    {
        RuleFor(x => x.CharacterId).GreaterThan(0);

        RuleFor(x => x.Language)
            .IsInEnum()
            .When(x => x.Language.HasValue);

        RuleFor(x => x.ActionBars)
            .Must(x => x is { Length: Domain.Entities.CharacterSettings.ActionBarSlotCount })
            .WithMessage("Exactly ten action bar slots are required.")
            .When(x => x.ActionBars != null);

        RuleFor(x => x)
            .Must(x => x.Language.HasValue || x.ActionBars != null || x.GameplayPreferences != null)
            .WithMessage("At least one setting is required: language, action bars, or gameplay preferences.");

        RuleForEach(x => x.ActionBars)
            .Must(x => x == InventoryItemEnum.None || Domain.Entities.CharacterSettings.IsActionBarItem(x))
            .WithMessage("Only usable items can be assigned to action bars.");

        RuleFor(x => x.GameplayPreferences).ChildRules(preferences =>
        {
            preferences.RuleFor(x => x)
                .Must(x => x!.HasValidShortcuts())
                .WithMessage("Gameplay shortcuts must use distinct supported keys.");

            preferences.RuleFor(x => x!.MouseSensitivity)
                .InclusiveBetween(GameplayPreferences.MinimumMouseSensitivity, GameplayPreferences.MaximumMouseSensitivity);

            preferences.RuleFor(x => x!.MasterVolume)
                .InclusiveBetween(0, GameplayPreferences.MaximumVolume);
            preferences.RuleFor(x => x!.MusicVolume)
                .InclusiveBetween(0, GameplayPreferences.MaximumVolume);
            preferences.RuleFor(x => x!.EffectsVolume)
                .InclusiveBetween(0, GameplayPreferences.MaximumVolume);
            preferences.RuleFor(x => x!.VoiceVolume)
                .InclusiveBetween(0, GameplayPreferences.MaximumVolume);

            preferences.RuleFor(x => x!.FrameRateLimit)
                .Must(GameplayPreferences.IsValidFrameRateLimit)
                .WithMessage("Frame rate limit must be 0, 30, 60, 120 or 144.");

            preferences.RuleFor(x => x!.NarrationLanguage)
                .IsInEnum();

            preferences.RuleFor(x => x!.TextScalePercent)
                .Must(GameplayPreferences.IsValidTextScale)
                .WithMessage("Text scale must be 90, 100 or 120 percent.");
        });
    }
}
