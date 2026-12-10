using TMPro;
using UnityEngine.EventSystems;

namespace Assets.Scripts.Areas.Shared.UI
{
    public static class InputFocusUI
    {
        public static bool IsSettingsOpen => SettingsUI.Instance != null && SettingsUI.Instance.IsOpen;
        public static bool IsGameplayInputBlocked => IsSettingsOpen || GameMenuUI.IsMenuOpen || IsAnyInputFocused;
        public static bool IsMovementInputBlocked => GameMenuUI.IsMenuOpen || IsAnyInputFocused || SettingsUI.Instance?.IsCapturingBinding == true;

        public static bool IsAnyInputFocused
        {
            get
            {
                var selectedObject = EventSystem.current?.currentSelectedGameObject;

                return selectedObject != null && selectedObject.GetComponentInParent<TMP_InputField>()?.isFocused == true;
            }
        }
    }
}
