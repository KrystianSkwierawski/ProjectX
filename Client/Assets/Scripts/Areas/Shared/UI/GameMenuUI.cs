using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Shared.UI
{
    public sealed class GameMenuUI : MonoBehaviour
    {
        private GameObject _overlay;
        private RectTransform _panel;
        private TMP_Text _title;
        private TMP_Text _settingsLabel;
        private TMP_Text _logoutLabel;
        private TMP_Text _exitLabel;
        private Vector2 _canvasSize;

        public static bool IsMenuOpen { get; private set; }
        public bool IsOpen => _overlay != null && _overlay.activeSelf;

        public void Show()
        {
            _title.text = Text(TranslateKeyEnum.GameMenuTitle);
            _settingsLabel.text = Text(TranslateKeyEnum.SettingsTitle);
            _logoutLabel.text = Text(TranslateKeyEnum.GameMenuLogOut);
            _exitLabel.text = Text(TranslateKeyEnum.GameMenuExitGame);
            SettingsEscapeRouter.CancelPendingStationWindows();
            _overlay.SetActive(true);
            IsMenuOpen = true;
            EventSystem.current?.SetSelectedGameObject(null);
            Resize();
        }

        public void Hide()
        {
            _overlay?.SetActive(false);
            IsMenuOpen = false;
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void Update()
        {
            if (IsOpen)
            {
                Resize();
            }
        }

        private void Resize()
        {
            var size = ((RectTransform)transform).rect.size;

            if (size == _canvasSize)
            {
                return;
            }

            _canvasSize = size;
            var available = Vector2.Max(Vector2.zero, size - new Vector2(24, 24));
            var scale = Mathf.Min(1, Mathf.Min(available.x / _panel.sizeDelta.x, available.y / _panel.sizeDelta.y));
            _panel.localScale = Vector3.one * scale;
        }

        internal void Build(Transform quest, Transform settingsPanel)
        {
            _overlay = new GameObject("GameMenuOverlay", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
            _overlay.transform.SetParent(transform, false);
            Place((RectTransform)_overlay.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 100;
            _overlay.GetComponent<Image>().color = new Color(0, 0, 0, .65f);

            var panel = Instantiate(settingsPanel.gameObject, _overlay.transform, false);
            panel.name = "GameMenu";
            panel.SetActive(true);
            _panel = (RectTransform)panel.transform;

            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(.5f, .5f);
            _panel.anchoredPosition = Vector2.zero;
            _panel.sizeDelta = new Vector2(340, 270);

            _title = Instantiate(quest.Find("Title").GetComponent<TMP_Text>(), _panel, false);
            DisableTranslations(_title.gameObject);
            _title.gameObject.SetActive(true);
            _title.alignment = TextAlignmentOptions.Center;
            Place(_title.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(45, -54), new Vector2(-45, -12));

            var close = Instantiate(quest.Find("Close").GetComponent<Button>(), _panel, false);
            close.name = "Close";
            ConfigureButton(close, Hide);
            close.gameObject.SetActive(true);

            var template = quest.Find("AcceptButton").GetComponent<Button>();
            _settingsLabel = CreateButton(template, "Settings", 0, () =>
            {
                Hide();
                SettingsUI.Instance.Toggle();
            });
            _logoutLabel = CreateButton(template, "LogOut", 1, () =>
            {
                Hide();
                Debug.Log("[GameMenuUI] Signing out.");
                UserManager.Instance.InvalidateSession(string.Empty);
            });
            _exitLabel = CreateButton(template, "ExitGame", 2, () =>
            {
                Hide();
                Debug.Log("[GameMenuUI] Signing out before exiting game.");
                UserManager.Instance.InvalidateSession(string.Empty, quit: true);
            });
            _overlay.SetActive(false);
        }

        private TMP_Text CreateButton(Button template, string name, int index, UnityEngine.Events.UnityAction click)
        {
            var button = Instantiate(template, _panel, false);
            button.name = name;
            button.gameObject.SetActive(true);
            ConfigureButton(button, click);
            DisableTranslations(button.gameObject);
            var top = -67 - index * 58;
            Place((RectTransform)button.transform, new Vector2(0, 1), Vector2.one, new Vector2(28, top - 42), new Vector2(-28, top));
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 16;
            return label;
        }

        private static void ConfigureButton(Button button, UnityEngine.Events.UnityAction click)
        {
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(click);
        }

        private static void DisableTranslations(GameObject target)
        {
            foreach (var translation in target.GetComponentsInChildren<TranslateUI>(true))
            {
                translation.enabled = false;
                Destroy(translation);
            }
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static string Text(TranslateKeyEnum key) => TranslateManager.Instance.GetByKey(key);

        private void OnDestroy()
        {
            IsMenuOpen = false;
        }
    }
}
