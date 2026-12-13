using System.Collections.Immutable;
using ProjectX.Domain.Enums;

namespace ProjectX.Domain.Entities;

public sealed record GameplayPreferences
{
    public const int MinimumMouseSensitivity = 25;
    public const int MaximumMouseSensitivity = 250;
    public const int MaximumVolume = 100;

    private static readonly HashSet<string> ShortcutKeys = new(StringComparer.Ordinal)
    {
        "A", "B", "C", "D", "E", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "Digit0", "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9",
        "Tab", "Space", "MouseLeft", "MouseRight", "MouseMiddle", "MouseForward", "MouseBack",
        "Equals", "LeftBracket", "RightBracket", "Backquote", "Minus", "Semicolon", "Quote",
        "Comma", "Period", "Slash", "Backslash",
        "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"
    };

    public string AutoRunKey { get; init; } = "Equals";
    public string InventoryKey { get; init; } = "B";
    public string CharacterKey { get; init; } = "C";
    public string JournalKey { get; init; } = "J";
    public string FriendsKey { get; init; } = "O";
    public string DamageMeterKey { get; init; } = "RightBracket";
    public string GearKey { get; init; } = "Tab";
    public string ChatKey { get; init; } = "Z";
    public string MoveForwardKey { get; init; } = "W";
    public string MoveBackwardKey { get; init; } = "S";
    public string MoveLeftKey { get; init; } = "A";
    public string MoveRightKey { get; init; } = "D";
    public string JumpKey { get; init; } = "Space";
    public string CameraOrbitKey { get; init; } = "MouseLeft";
    public string CameraRotateKey { get; init; } = "MouseRight";
    public ImmutableArray<string> ActionBarKeys { get; init; } =
        ["Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0"];

    public int MouseSensitivity { get; init; } = 100;
    public bool InvertMouseY { get; init; }
    public int MasterVolume { get; init; } = MaximumVolume;
    public int MusicVolume { get; init; } = MaximumVolume;
    public int EffectsVolume { get; init; } = MaximumVolume;
    public int VoiceVolume { get; init; } = MaximumVolume;
    public bool VSync { get; init; }
    public int FrameRateLimit { get; init; }
    public LanguageEnum? NarrationLanguage { get; init; }
    public int TextScalePercent { get; init; } = 100;

    public bool HasValidShortcuts()
    {
        if (ActionBarKeys.IsDefault || ActionBarKeys.Length != CharacterSettings.ActionBarSlotCount)
        {
            return false;
        }

        string[] keys =
        [
            AutoRunKey, InventoryKey, CharacterKey, JournalKey, FriendsKey, DamageMeterKey, GearKey, ChatKey,
            MoveForwardKey, MoveBackwardKey, MoveLeftKey, MoveRightKey, JumpKey, CameraOrbitKey, CameraRotateKey,
            .. ActionBarKeys
        ];
        var uniqueKeys = new HashSet<string>(StringComparer.Ordinal);

        return keys.All(key => ShortcutKeys.Contains(key) && uniqueKeys.Add(key));
    }

    public static bool IsValidFrameRateLimit(int limit) => limit is 0 or 30 or 60 or 120 or 144;

    public static bool IsValidTextScale(int percent) => percent is 90 or 100 or 120;

    public void Validate()
    {
        if (!HasValidShortcuts())
        {
            throw new ArgumentException("Gameplay shortcuts must use distinct supported keys.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(MouseSensitivity, MinimumMouseSensitivity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MouseSensitivity, MaximumMouseSensitivity);
        ValidateVolume(MasterVolume, nameof(MasterVolume));
        ValidateVolume(MusicVolume, nameof(MusicVolume));
        ValidateVolume(EffectsVolume, nameof(EffectsVolume));
        ValidateVolume(VoiceVolume, nameof(VoiceVolume));

        if (!IsValidFrameRateLimit(FrameRateLimit))
        {
            throw new ArgumentOutOfRangeException(nameof(FrameRateLimit));
        }

        if (NarrationLanguage is { } narrationLanguage && !Enum.IsDefined(narrationLanguage))
        {
            throw new ArgumentOutOfRangeException(nameof(NarrationLanguage));
        }

        if (!IsValidTextScale(TextScalePercent))
        {
            throw new ArgumentOutOfRangeException(nameof(TextScalePercent));
        }
    }

    private static void ValidateVolume(int volume, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(volume, MaximumVolume, name);
    }
}
