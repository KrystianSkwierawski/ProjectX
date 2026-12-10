using System;
using System.Collections.Generic;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Character
{
    public static class GameplayShortcuts
    {
        private static readonly string[] MouseBindings = { "MouseLeft", "MouseRight", "MouseMiddle", "MouseBack", "MouseForward" };
        private static readonly List<RaycastResult> PointerHits = new List<RaycastResult>();
        private static EventSystem _pointerEventSystem;
        private static PointerEventData _pointer;

        private static bool IsAllowed(Key key)
        {
            if (key >= Key.A && key <= Key.Z)
            {
                return key != Key.F;
            }

            return (key >= Key.F1 && key <= Key.F12)
                || (key >= Key.Digit1 && key <= Key.Digit0)
                || key is Key.Tab or Key.Space or Key.Equals or Key.LeftBracket or Key.RightBracket or Key.Backquote
                    or Key.Minus or Key.Semicolon or Key.Quote or Key.Comma or Key.Period or Key.Slash or Key.Backslash;
        }

        public static bool IsAllowed(string binding) => IsMouseBinding(binding) || TryGetKey(binding, out _);

        public static IEnumerable<string> GetBindings(GameplayPreferences preferences)
        {
            yield return preferences.AutoRunKey;
            yield return preferences.InventoryKey;
            yield return preferences.CharacterKey;
            yield return preferences.JournalKey;
            yield return preferences.FriendsKey;
            yield return preferences.DamageMeterKey;
            yield return preferences.GearKey;
            yield return preferences.ChatKey;
            yield return preferences.MoveForwardKey;
            yield return preferences.MoveBackwardKey;
            yield return preferences.MoveLeftKey;
            yield return preferences.MoveRightKey;
            yield return preferences.JumpKey;
            yield return preferences.CameraOrbitKey;
            yield return preferences.CameraRotateKey;

            foreach (var binding in preferences.ActionBarKeys)
            {
                yield return binding;
            }
        }

        public static IEnumerable<string> GetHeldBindings()
        {
            var keyboard = Keyboard.current;

            if (keyboard != null)
            {
                foreach (var key in keyboard.allKeys)
                {
                    if (key != null && key.isPressed && key.keyCode != Key.Escape)
                    {
                        yield return key.keyCode.ToString();
                    }
                }
            }

            foreach (var mouseBinding in MouseBindings)
            {
                if (GetControl(mouseBinding)?.isPressed == true)
                {
                    yield return mouseBinding;
                }
            }
        }

        public static string DisplayName(string binding, bool compact = false)
        {
            return binding switch
            {
                "MouseLeft" => compact ? "M1" : TranslateManager.Instance.GetByKey(TranslateKeyEnum.SettingsMouseLeft),
                "MouseRight" => compact ? "M2" : TranslateManager.Instance.GetByKey(TranslateKeyEnum.SettingsMouseRight),
                "MouseMiddle" => compact ? "M3" : TranslateManager.Instance.GetByKey(TranslateKeyEnum.SettingsMouseMiddle),
                "MouseBack" => compact ? "M4" : TranslateManager.Instance.GetByKey(TranslateKeyEnum.SettingsMouseBack),
                "MouseForward" => compact ? "M5" : TranslateManager.Instance.GetByKey(TranslateKeyEnum.SettingsMouseForward),
                _ => DisplayKeyboardName(binding)
            };
        }

        private static string DisplayKeyboardName(string binding)
        {
            if (!Enum.TryParse<Key>(binding, out var key))
            {
                return binding;
            }

            var fallback = key >= Key.Digit1 && key <= Key.Digit0 ? binding.Substring("Digit".Length) : binding;

            return Keyboard.current?[key]?.displayName ?? fallback;
        }

        public static bool WasPressed(string binding)
        {
            var keyboard = Keyboard.current;

            return Application.isFocused && !InputFocusUI.IsGameplayInputBlocked
                && keyboard?.shiftKey.isPressed != true && keyboard?.ctrlKey.isPressed != true && keyboard?.altKey.isPressed != true
                && WasPressedOutsideUi(binding);
        }

        public static bool WasPressedOutsideUi(string binding)
        {
            return GetControl(binding)?.wasPressedThisFrame == true
                && (!IsMouseBinding(binding) || !IsMouseOverUi());
        }

        public static bool WasWorldInteractionPressed()
        {
            var binding = CharacterSettingsManager.Instance.Preferences.CameraRotateKey;

            return Application.isFocused && !InputFocusUI.IsGameplayInputBlocked
                && GetControl(binding)?.wasPressedThisFrame == true && !IsMouseOverUi();
        }

        public static bool IsMouseBinding(string binding) => Array.IndexOf(MouseBindings, binding) >= 0;

        public static bool IsMouseOverUi()
        {
            var eventSystem = EventSystem.current;
            var mouse = Mouse.current;

            if (eventSystem == null || mouse == null || Cursor.lockState == CursorLockMode.Locked)
            {
                return false;
            }

            if (_pointerEventSystem != eventSystem)
            {
                _pointerEventSystem = eventSystem;
                _pointer = new PointerEventData(eventSystem);
            }

            _pointer.position = mouse.position.ReadValue();
            eventSystem.RaycastAll(_pointer, PointerHits);

            var firstUiHit = PointerHits.Find(hit => hit.module is GraphicRaycaster).gameObject;
            PointerHits.Clear();

            return firstUiHit != null && SettingsUI.Instance?.IsBackdrop(firstUiHit) != true;
        }

        public static ButtonControl GetControl(string binding)
        {
            var mouse = Mouse.current;

            return binding switch
            {
                "MouseLeft" => mouse?.leftButton,
                "MouseRight" => mouse?.rightButton,
                "MouseMiddle" => mouse?.middleButton,
                "MouseBack" => mouse?.backButton,
                "MouseForward" => mouse?.forwardButton,
                _ => TryGetKey(binding, out var key) ? Keyboard.current?[key] : null
            };
        }

        private static bool TryGetKey(string binding, out Key key)
        {
            return Enum.TryParse(binding, out key) && IsAllowed(key)
                && string.Equals(binding, key.ToString(), StringComparison.Ordinal);
        }
    }
}
