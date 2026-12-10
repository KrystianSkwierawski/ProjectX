using System.Linq;
using UnityEngine;

namespace Assets.Scripts.Areas.Shared.UI
{
    internal static class DesktopDisplaySettings
    {
        private const string WidthKey = "Display.Width";
        private const string HeightKey = "Display.Height";
        private const string ModeKey = "Display.Mode";

        private static readonly FullScreenMode[] WindowModes = { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow };
        private static readonly FullScreenMode[] WindowsModes = { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen };

        internal static FullScreenMode[] Modes =>
            (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            && Screen.resolutions.Length > 0 ? WindowsModes : WindowModes;

        internal static Vector2Int CurrentSize => new Vector2Int(Screen.width, Screen.height);

        internal static Vector2Int DesktopSize => new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);

        internal static Vector2Int[] GetSizes(FullScreenMode mode)
        {
            var supported = Screen.resolutions
                .Select(resolution => new Vector2Int(resolution.width, resolution.height));

            if (mode != FullScreenMode.ExclusiveFullScreen)
            {
                supported = supported.Append(CurrentSize).Append(DesktopSize);
            }

            return supported
                .Where(size => size.x > 0 && size.y > 0)
                .Distinct()
                .OrderBy(size => size.x)
                .ThenBy(size => size.y)
                .ToArray();
        }

        internal static void Save(Vector2Int size, FullScreenMode mode)
        {
            if (!CanApply(size, mode))
            {
                Debug.LogWarning($"[DisplaySettings] Ignored unavailable display setting: {size.x}x{size.y}, mode {mode}.");
                return;
            }

            PlayerPrefs.SetInt(WidthKey, size.x);
            PlayerPrefs.SetInt(HeightKey, size.y);
            PlayerPrefs.SetInt(ModeKey, (int)mode);
            PlayerPrefs.Save();

            Apply(size, mode);
        }

#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Restore()
        {
            if (!PlayerPrefs.HasKey(ModeKey))
            {
                return;
            }

            var size = new Vector2Int(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey));
            var mode = (FullScreenMode)PlayerPrefs.GetInt(ModeKey);

            if (!CanApply(size, mode))
            {
                Debug.LogWarning($"[DisplaySettings] Saved display setting is unavailable: {size.x}x{size.y}, mode {mode}.");
                return;
            }

            Apply(size, mode);
        }
#endif

        private static bool CanApply(Vector2Int size, FullScreenMode mode) =>
            size.x > 0 && size.y > 0 && Modes.Contains(mode)
            && (mode != FullScreenMode.ExclusiveFullScreen || GetSizes(mode).Contains(size));

        private static void Apply(Vector2Int size, FullScreenMode mode)
        {
            Screen.SetResolution(size.x, size.y, mode);
            Debug.Log($"[DisplaySettings] Requested {size.x}x{size.y}, mode {mode}.");
        }
    }
}
