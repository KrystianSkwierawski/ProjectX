using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Shared.UI
{
    public class SettingsUI : MonoSingleton<SettingsUI>
    {
        [SerializeField] private Transform _questCanvas;
        [SerializeField] private Transform _craftingCanvas;

        private GameObject _overlay;
        private RectTransform _panel;
        private CanvasGroup _panelGroup;
        private Transform _content;
        private TMP_Text _textTemplate;
        private Button _buttonTemplate;
        private TMP_Text _status;
        private readonly List<Action> _refresh = new List<Action>();
        private GameplayPreferences _draft;
        private LanguageEnum _language;
#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
        private FullScreenMode _displayMode;
        private Vector2Int _resolution;
        private Vector2Int[] _resolutions;
        private bool _displayChanged;
#endif
        private Action<string> _capture;
        private readonly HashSet<string> _heldBindings = new HashSet<string>();
        private string _currentBinding;
        private int _captureFrame;
        private int _consumedFrame = -1;
        private bool _saving;
        private CancellationTokenSource _lifetime;
        private Vector2 _canvasSize;
        private static readonly int[] FrameRates = { 0, 30, 60, 120, 144 };

        public bool IsOpen => _overlay != null && _overlay.activeSelf;
        public bool IsCapturingBinding => _capture != null || _consumedFrame == Time.frameCount;

        internal bool IsBackdrop(GameObject target) => IsOpen && target == _overlay;

        protected override void Awake()
        {
            base.Awake();
            _lifetime = new CancellationTokenSource();
            gameObject.AddComponent<SettingsEscapeRouter>();
        }

        private void Start()
        {
            GetComponent<SettingsEscapeRouter>().BuildMenu(_questCanvas.Find("Quest"), transform.Find("SettingsOverlay/Settings"));
            Build();
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            var size = ((RectTransform)transform).rect.size;

            if (size != _canvasSize)
            {
                _canvasSize = size;
                _panel.sizeDelta = new Vector2(Mathf.Min(640, Mathf.Max(0, size.x - 24)), Mathf.Min(700, Mathf.Max(0, size.y - 24)));
            }

            if (_capture == null || Time.frameCount == _captureFrame)
            {
                return;
            }

            var heldBindings = GameplayShortcuts.GetHeldBindings().ToArray();
            var binding = heldBindings
                .Where(candidate => !_heldBindings.Contains(candidate))
                .FirstOrDefault();

            _heldBindings.Clear();
            _heldBindings.UnionWith(heldBindings);

            if (binding == null)
            {
                return;
            }

            if (!GameplayShortcuts.IsAllowed(binding)
                || binding != _currentBinding && GameplayShortcuts.GetBindings(_draft).Contains(binding))
            {
                _status.text = Text(TranslateKeyEnum.SettingsKeyUnavailable);
                return;
            }

            _capture(binding);
            CancelRebind();
        }

        private void LateUpdate()
        {
            if (_consumedFrame == Time.frameCount)
            {
                _panelGroup.blocksRaycasts = true;
            }
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Hide();
                return;
            }

            if (_status == null)
            {
                return;
            }

            _draft = CharacterSettingsManager.Instance.Preferences.Copy();
            _language = UserManager.Instance.Language;
            _draft.NarrationLanguage ??= _language;

#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
            SetDisplayMode(Screen.fullScreenMode, DesktopDisplaySettings.CurrentSize);
            _displayChanged = false;
#endif
            _capture = null;
            _status.text = string.Empty;
            SettingsEscapeRouter.CancelPendingStationWindows();
            _overlay.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
            Refresh();
            Debug.Log("[SettingsUI] Opened settings.", this);
        }

        public void Hide()
        {
            if (_saving)
            {
                return;
            }

            _capture = null;
            _panelGroup.blocksRaycasts = true;
            EventSystem.current?.SetSelectedGameObject(null);
            _overlay?.SetActive(false);
        }

        public bool CancelRebind()
        {
            if (_capture == null)
            {
                return false;
            }

            _capture = null;
            _consumedFrame = Time.frameCount;
            _status.text = string.Empty;
            Refresh();
            return true;
        }

        private void Build()
        {
            var quest = _questCanvas.Find("Quest");
            _textTemplate = quest.Find("Title").GetComponent<TMP_Text>();
            _buttonTemplate = quest.Find("AcceptButton").GetComponent<Button>();
            var sourceList = _craftingCanvas.Find("Crafting/Recipes");

            _overlay = transform.Find("SettingsOverlay").gameObject;
            _overlay.AddComponent<Canvas>();
            _overlay.AddComponent<GraphicRaycaster>();
            var dimmer = _overlay.AddComponent<Image>();
            var overlayRect = (RectTransform)_overlay.transform;
            Stretch(overlayRect, Vector2.zero, Vector2.zero);
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 100;
            dimmer.color = new Color(0, 0, 0, .65f);

            _panel = (RectTransform)_overlay.transform.Find("Settings");
            _panelGroup = _panel.gameObject.AddComponent<CanvasGroup>();

            var heading = Instantiate(_textTemplate, _panel, false);
            var titleTranslation = heading.GetComponent<TranslateUI>();

            if (titleTranslation != null)
            {
                titleTranslation.enabled = false;
            }

            _refresh.Add(() => heading.text = Text(TranslateKeyEnum.SettingsTitle));
            heading.gameObject.SetActive(true);

            var close = Instantiate(quest.Find("Close").GetComponent<Button>(), _panel, false);
            close.name = "Close";
            DisableNavigation(close);
            close.onClick = new Button.ButtonClickedEvent();
            close.onClick.AddListener(Hide);
            close.gameObject.SetActive(true);

            var list = Instantiate(sourceList.gameObject, _panel);
            list.name = "Options";
            list.SetActive(true);
            Place((RectTransform)list.transform, Vector2.zero, Vector2.one, new Vector2(16, 110), new Vector2(-16, -58));
            var viewport = (RectTransform)list.transform.Find("Viewport");
            Stretch(viewport, new Vector2(6, 0), new Vector2(-6, 0));
            var scroll = list.GetComponent<ScrollRect>();
            var oldContent = scroll.content;
            oldContent.gameObject.SetActive(false);
            Destroy(oldContent.gameObject);

            var content = new GameObject("SettingsRows", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var contentRect = (RectTransform)content.transform;
            contentRect.SetParent(viewport, false);
            contentRect.anchorMin = new Vector2(0, 1);
            contentRect.anchorMax = new Vector2(1, 1);
            contentRect.pivot = new Vector2(.5f, 1);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;

            _content = contentRect;
            scroll.content = contentRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.verticalNormalizedPosition = 1;

            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 4, 4);
            layout.spacing = 4;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = content.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Section(TranslateKeyEnum.SettingsInterface, first: true);
            Choice(TranslateKeyEnum.SettingsLanguage, () => LanguageLabel(_language), () =>
            {
                _language = _language == LanguageEnum.pl ? LanguageEnum.en : LanguageEnum.pl;
            });
            Choice(TranslateKeyEnum.SettingsNarrationLanguage, () => LanguageLabel(_draft.NarrationLanguage), () =>
            {
                _draft.NarrationLanguage = _draft.NarrationLanguage == LanguageEnum.pl ? LanguageEnum.en : LanguageEnum.pl;
            });
            Choice(TranslateKeyEnum.SettingsTextScale, TextScaleLabel, () =>
            {
                _draft.TextScalePercent = _draft.TextScalePercent switch { 90 => 100, 100 => 120, _ => 90 };
            });

            Section(TranslateKeyEnum.SettingsGraphics);
#if UNITY_EDITOR
            var displayHint = CreateText(_content, null, 16, TextAlignmentOptions.Left);
            displayHint.enableAutoSizing = false;
            displayHint.textWrappingMode = TextWrappingModes.Normal;
            _refresh.Add(() => displayHint.text = Text(TranslateKeyEnum.SettingsDisplayEditorHint));
#elif UNITY_STANDALONE && !UNITY_SERVER
            Choice(TranslateKeyEnum.SettingsDisplayMode, DisplayModeLabel, NextDisplayMode);
            Stepper(TranslateKeyEnum.SettingsResolution, () => $"{_resolution.x} × {_resolution.y}", StepResolution);
#endif
            Switch(TranslateKeyEnum.SettingsVSync, () => _draft.VSync, value => _draft.VSync = value);
            Choice(TranslateKeyEnum.SettingsFrameRate,
                () => _draft.FrameRateLimit == 0 ? Text(TranslateKeyEnum.SettingsUnlimited) : _draft.FrameRateLimit.ToString(),
                () =>
                {
                    var index = Array.IndexOf(FrameRates, _draft.FrameRateLimit);
                    _draft.FrameRateLimit = FrameRates[(index + 1) % FrameRates.Length];
                });
#if UNITY_STANDALONE && (!UNITY_SERVER || UNITY_EDITOR)
            var vSyncHint = CreateText(_content, TranslateKeyEnum.SettingsVSyncHint, 14, TextAlignmentOptions.Left);
            vSyncHint.color = ColorUI.TextSecondary;
            vSyncHint.textWrappingMode = TextWrappingModes.Normal;
            vSyncHint.gameObject.AddComponent<LayoutElement>().preferredHeight = 38;
            _refresh.Add(() =>
            {
                vSyncHint.text = Text(TranslateKeyEnum.SettingsVSyncHint);
                vSyncHint.gameObject.SetActive(_draft.VSync);
            });
#endif

            Section(TranslateKeyEnum.SettingsShortcuts);
            Shortcut(TranslateKeyEnum.SettingsGear, () => _draft.GearKey, value => _draft.GearKey = value);
            Shortcut(TranslateKeyEnum.SettingsAutoRun, () => _draft.AutoRunKey, value => _draft.AutoRunKey = value);
            Shortcut(TranslateKeyEnum.SettingsInventory, () => _draft.InventoryKey, value => _draft.InventoryKey = value);
            Shortcut(TranslateKeyEnum.SettingsCharacter, () => _draft.CharacterKey, value => _draft.CharacterKey = value);
            Shortcut(TranslateKeyEnum.SettingsJournal, () => _draft.JournalKey, value => _draft.JournalKey = value);
            Shortcut(TranslateKeyEnum.SettingsFriends, () => _draft.FriendsKey, value => _draft.FriendsKey = value);
            Shortcut(TranslateKeyEnum.SettingsChat, () => _draft.ChatKey, value => _draft.ChatKey = value);
            Shortcut(TranslateKeyEnum.SettingsDamageMeter, () => _draft.DamageMeterKey, value => _draft.DamageMeterKey = value);
            Section(TranslateKeyEnum.SettingsMovement);
            Shortcut(TranslateKeyEnum.SettingsMoveForward, () => _draft.MoveForwardKey, value => _draft.MoveForwardKey = value);
            Shortcut(TranslateKeyEnum.SettingsMoveBackward, () => _draft.MoveBackwardKey, value => _draft.MoveBackwardKey = value);
            Shortcut(TranslateKeyEnum.SettingsMoveLeft, () => _draft.MoveLeftKey, value => _draft.MoveLeftKey = value);
            Shortcut(TranslateKeyEnum.SettingsMoveRight, () => _draft.MoveRightKey, value => _draft.MoveRightKey = value);
            Shortcut(TranslateKeyEnum.SettingsJump, () => _draft.JumpKey, value => _draft.JumpKey = value);
            Section(TranslateKeyEnum.SettingsCamera);
            Shortcut(TranslateKeyEnum.SettingsCameraOrbit, () => _draft.CameraOrbitKey, value => _draft.CameraOrbitKey = value);
            Shortcut(TranslateKeyEnum.SettingsCameraRotate, () => _draft.CameraRotateKey, value => _draft.CameraRotateKey = value);
            Number(TranslateKeyEnum.SettingsSensitivity, () => _draft.MouseSensitivity, value => _draft.MouseSensitivity = value, 25, 250, 5);
            Switch(TranslateKeyEnum.SettingsInvertY, () => _draft.InvertMouseY, value => _draft.InvertMouseY = value);
            Section(TranslateKeyEnum.SettingsActionBars);

            for (var index = 0; index < CharacterSettingsManager.SlotCount; index++)
            {
                var slot = index;
                Func<string> label = () => string.Format(Text(TranslateKeyEnum.SettingsActionBarSlot), slot + 1);
                Shortcut(label, () => _draft.ActionBarKeys[slot], value => _draft.ActionBarKeys[slot] = value);
            }

            Section(TranslateKeyEnum.SettingsAudio);
            Number(TranslateKeyEnum.SettingsMasterVolume, () => _draft.MasterVolume, value => _draft.MasterVolume = value, 0, 100, 5);
            Number(TranslateKeyEnum.SettingsMusicVolume, () => _draft.MusicVolume, value => _draft.MusicVolume = value, 0, 100, 5);
            Number(TranslateKeyEnum.SettingsEffectsVolume, () => _draft.EffectsVolume, value => _draft.EffectsVolume = value, 0, 100, 5);
            Number(TranslateKeyEnum.SettingsVoiceVolume, () => _draft.VoiceVolume, value => _draft.VoiceVolume = value, 0, 100, 5);
            _status = CreateText(_panel, null, 14, TextAlignmentOptions.Center);
            _status.color = ColorUI.Warning;
            Place(_status.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 73), new Vector2(-16, 105));
            var reset = CreateLocalizedButton(_panel, TranslateKeyEnum.SettingsReset, () =>
            {
                _draft = new GameplayPreferences();
                _language = UserManager.Instance.Language;
                _draft.NarrationLanguage = _language;

#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
                SetDisplayMode(FullScreenMode.FullScreenWindow, DesktopDisplaySettings.DesktopSize);
                _displayChanged = true;
#endif
                _capture = null;
                _status.text = string.Empty;
                Refresh();
            });
            Place((RectTransform)reset.transform, new Vector2(0, 0), new Vector2(.33f, 0), new Vector2(16, 20), new Vector2(-4, 58));
            var cancel = CreateLocalizedButton(_panel, TranslateKeyEnum.SettingsCancel, Hide);
            Place((RectTransform)cancel.transform, new Vector2(.33f, 0), new Vector2(.66f, 0), new Vector2(4, 20), new Vector2(-4, 58));
            var save = CreateLocalizedButton(_panel, TranslateKeyEnum.SettingsSave, () => SaveAsync().Forget());
            Place((RectTransform)save.transform, new Vector2(.66f, 0), new Vector2(1, 0), new Vector2(4, 20), new Vector2(-16, 58));

            var help = Instantiate(quest.Find("Help").GetComponent<WindowHelpUI>(), _panel, false);
            help.name = "Help";
            DisableNavigation(help.GetComponent<Button>());
            help.SetTranslationKey(nameof(TranslateKeyEnum.HelpSettings));
            help.gameObject.SetActive(true);
            _overlay.SetActive(false);
        }

        private async UniTask SaveAsync()
        {
            if (_saving || _capture != null)
            {
                return;
            }

            _saving = true;
            _panelGroup.interactable = false;
            _status.text = Text(TranslateKeyEnum.SettingsSaving);

            try
            {
                var saved = await CharacterSettingsManager.Instance.SavePreferencesAsync(_draft, _language, _lifetime.Token);
                _saving = false;
                _panelGroup.interactable = true;

                if (saved)
                {
#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
                    if (_displayChanged && (_resolution != DesktopDisplaySettings.CurrentSize || _displayMode != Screen.fullScreenMode))
                    {
                        DesktopDisplaySettings.Save(_resolution, _displayMode);
                    }
#endif
                    Hide();
                }
                else
                {
                    _status.text = Text(TranslateKeyEnum.SettingsSaveFailed);
                }
            }
            catch (OperationCanceledException)
            {
                _saving = false;
            }
            catch (Exception exception)
            {
                _saving = false;
                _panelGroup.interactable = true;
                _status.text = Text(TranslateKeyEnum.SettingsSaveFailed);
                Debug.LogWarning($"[SettingsUI] Save failed: {exception.Message}", this);
            }
        }

        private static string LanguageLabel(LanguageEnum? language) => language == LanguageEnum.pl ? "Polski" : "English";

        private string TextScaleLabel() => Text(_draft.TextScalePercent switch
        {
            90 => TranslateKeyEnum.SettingsTextScaleSmall,
            120 => TranslateKeyEnum.SettingsTextScaleLarge,
            _ => TranslateKeyEnum.SettingsTextScaleMedium
        });

        private void Section(TranslateKeyEnum key, bool first = false)
        {
            var title = CreateText(_content, key, 17, TextAlignmentOptions.BottomLeft);
            title.color = ColorUI.Accent;
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = first ? 28 : 48;
            _refresh.Add(() => title.text = Text(key));
        }

        private RectTransform Row(TranslateKeyEnum key) => Row(() => Text(key));

        private RectTransform Row(Func<string> text)
        {
            var row = new GameObject(text(), typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(_content, false);
            row.GetComponent<LayoutElement>().preferredHeight = 38;
            var label = CreateText(row.transform, null, 16, TextAlignmentOptions.Left);
            _refresh.Add(() => label.text = text());
            Place(label.rectTransform, Vector2.zero, new Vector2(.57f, 1), new Vector2(0, 0), new Vector2(-4, 0));
            return (RectTransform)row.transform;
        }

        private void Shortcut(TranslateKeyEnum key, Func<string> get, Action<string> set) => Shortcut(() => Text(key), get, set);

        private void Shortcut(Func<string> label, Func<string> get, Action<string> set)
        {
            var row = Row(label);
            Button button = null;
            button = CreateButton(row, string.Empty, () =>
            {
                Refresh();
                _capture = set;
                _currentBinding = get();
                _captureFrame = Time.frameCount;
                _heldBindings.Clear();
                _heldBindings.UnionWith(GameplayShortcuts.GetHeldBindings());
                _panelGroup.blocksRaycasts = false;
                EventSystem.current?.SetSelectedGameObject(null);
                _status.text = Text(TranslateKeyEnum.SettingsPressKey);
                SetButtonText(button, "…");
            });
            PositionControl(button.transform);
            _refresh.Add(() => SetButtonText(button, GameplayShortcuts.DisplayName(get())));
        }

        private void Number(TranslateKeyEnum key, Func<int> get, Action<int> set, int min, int max, int step)
        {
            Stepper(key, () => $"{get()}% ", direction => set(Mathf.Clamp(get() + direction * step, min, max)));
        }

        private void Stepper(TranslateKeyEnum key, Func<string> get, Action<int> change)
        {
            var row = Row(key);
            var minus = CreateButton(row, "−", () =>
            {
                change(-1);
                Refresh();
            });
            Place((RectTransform)minus.transform, new Vector2(.58f, 0), new Vector2(.67f, 1), Vector2.zero, Vector2.zero);
            var value = CreateText(row, null, 16, TextAlignmentOptions.Center);
            Place(value.rectTransform, new Vector2(.67f, 0), new Vector2(.91f, 1), Vector2.zero, Vector2.zero);
            var plus = CreateButton(row, "+", () =>
            {
                change(1);
                Refresh();
            });
            Place((RectTransform)plus.transform, new Vector2(.91f, 0), Vector2.one, Vector2.zero, Vector2.zero);
            _refresh.Add(() => value.text = get());
        }

        private void Switch(TranslateKeyEnum key, Func<bool> get, Action<bool> set)
        {
            Choice(key, () => Text(get() ? TranslateKeyEnum.SettingsOn : TranslateKeyEnum.SettingsOff), () => set(!get()));
        }

        private void Choice(TranslateKeyEnum key, Func<string> get, Action change)
        {
            var row = Row(key);
            var button = CreateButton(row, string.Empty, () =>
            {
                change();
                Refresh();
            });
            PositionControl(button.transform);
            _refresh.Add(() => SetButtonText(button, get()));
        }

#if UNITY_STANDALONE && !UNITY_SERVER && !UNITY_EDITOR
        private void SetDisplayMode(FullScreenMode mode, Vector2Int preferredSize)
        {
            var modes = DesktopDisplaySettings.Modes;
            _displayMode = modes.Contains(mode) ? mode : FullScreenMode.FullScreenWindow;
            _resolutions = DesktopDisplaySettings.GetSizes(_displayMode);
            _resolution = _resolutions.Contains(preferredSize) ? preferredSize : _resolutions.LastOrDefault();
        }

        private string DisplayModeLabel() => Text(_displayMode switch
        {
            FullScreenMode.ExclusiveFullScreen => TranslateKeyEnum.SettingsExclusiveFullscreen,
            FullScreenMode.FullScreenWindow => TranslateKeyEnum.SettingsBorderlessFullscreen,
            _ => TranslateKeyEnum.SettingsWindowed,
        });

        private void NextDisplayMode()
        {
            var modes = DesktopDisplaySettings.Modes;
            var index = Array.IndexOf(modes, _displayMode);

            SetDisplayMode(modes[(index + 1) % modes.Length], _resolution);
            _displayChanged = true;
        }

        private void StepResolution(int direction)
        {
            if (_resolutions.Length == 0)
            {
                return;
            }

            var index = Array.IndexOf(_resolutions, _resolution);
            _resolution = _resolutions[Mathf.Clamp(index + direction, 0, _resolutions.Length - 1)];
            _displayChanged = true;
        }
#endif

        private static void PositionControl(Transform control) => Place((RectTransform)control, new Vector2(.58f, 0), Vector2.one, Vector2.zero, Vector2.zero);
        private void Refresh()
        {
            foreach (var action in _refresh)
            {
                action();
            }
        }

        private static string Text(TranslateKeyEnum key) => TranslateManager.Instance.GetByKey(key);

        private TMP_Text CreateText(Transform parent, TranslateKeyEnum? key, float size, TextAlignmentOptions alignment)
        {
            var text = Instantiate(_textTemplate, parent);
            text.gameObject.SetActive(true);
            foreach (var translation in text.GetComponents<TranslateUI>())
            {
                translation.enabled = false;
                Destroy(translation);
            }
            text.text = key.HasValue ? Text(key.Value) : string.Empty;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = 10;
            text.fontSizeMax = size;
            text.alignment = alignment;
            text.color = ColorUI.TextPrimary;
            text.margin = Vector4.zero;
            text.raycastTarget = false;
            return text;
        }

        private Button CreateButton(Transform parent, string text, UnityEngine.Events.UnityAction click)
        {
            var button = Instantiate(_buttonTemplate, parent);
            button.gameObject.SetActive(true);
            DisableNavigation(button);
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(click);
            foreach (var translation in button.GetComponentsInChildren<TranslateUI>(true))
            {
                translation.enabled = false;
                Destroy(translation);
            }
            SetButtonText(button, text);
            return button;
        }

        private Button CreateLocalizedButton(Transform parent, TranslateKeyEnum key, UnityEngine.Events.UnityAction click)
        {
            var button = CreateButton(parent, string.Empty, click);
            _refresh.Add(() => SetButtonText(button, Text(key)));

            return button;
        }

        private static void DisableNavigation(Button button)
        {
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
        }

        private static void SetButtonText(Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.text = text;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 16;
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax) => Place(rect, Vector2.zero, Vector2.one, offsetMin, offsetMax);

        protected override void OnDestroy()
        {
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            base.OnDestroy();
        }
    }
}
