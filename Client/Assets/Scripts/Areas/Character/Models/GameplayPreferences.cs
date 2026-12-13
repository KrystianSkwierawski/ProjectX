using Assets.Scripts.Areas.Shared.Enums;

namespace Assets.Scripts.Areas.Character.Models
{
    public sealed class GameplayPreferences
    {
        public string AutoRunKey { get; set; } = "Equals";
        public string InventoryKey { get; set; } = "B";
        public string CharacterKey { get; set; } = "C";
        public string JournalKey { get; set; } = "J";
        public string FriendsKey { get; set; } = "O";
        public string DamageMeterKey { get; set; } = "RightBracket";
        public string GearKey { get; set; } = "Tab";
        public string ChatKey { get; set; } = "Z";
        public string MoveForwardKey { get; set; } = "W";
        public string MoveBackwardKey { get; set; } = "S";
        public string MoveLeftKey { get; set; } = "A";
        public string MoveRightKey { get; set; } = "D";
        public string JumpKey { get; set; } = "Space";
        public string CameraOrbitKey { get; set; } = "MouseLeft";
        public string CameraRotateKey { get; set; } = "MouseRight";
        public string[] ActionBarKeys { get; set; } =
            new[] { "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0" };

        public int MouseSensitivity { get; set; } = 100;
        public bool InvertMouseY { get; set; }
        public int MasterVolume { get; set; } = 100;
        public int MusicVolume { get; set; } = 100;
        public int EffectsVolume { get; set; } = 100;
        public int VoiceVolume { get; set; } = 100;
        public LanguageEnum? NarrationLanguage { get; set; }
        public int TextScalePercent { get; set; } = 100;
        public bool VSync { get; set; }
        public int FrameRateLimit { get; set; }

        public GameplayPreferences Copy()
        {
            var copy = (GameplayPreferences)MemberwiseClone();
            copy.ActionBarKeys = (string[])ActionBarKeys.Clone();

            return copy;
        }
    }
}
