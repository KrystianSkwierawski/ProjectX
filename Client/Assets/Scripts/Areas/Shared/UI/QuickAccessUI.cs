using System;
using System.Collections.Generic;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Combat.UI;
using Assets.Scripts.Areas.Friends.UI;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Quest.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Shared.UI
{
    public class QuickAccessUI : MonoSingleton<QuickAccessUI>
    {
        private const int SlotCount = 8;

        private readonly IList<string> _keys = new List<string>();
        private readonly IList<GameObject> _previews = new List<GameObject>();
        private RectTransform _bar;
        private GridLayoutGroup _layout;
        private bool _previewsEnabled = true;
        private Vector2 _canvasSize;

        protected override bool PersistBetweenScenes => false;

        protected override void Awake()
        {
            base.Awake();

            _bar = (RectTransform)transform.Find("QuickAccessBar");
            _layout = _bar.GetComponent<GridLayoutGroup>();
        }

        private void Start()
        {
            ConfigureSlot("Gear", TranslateKeyEnum.QuickAccessGear, p => p.GearKey, () => GearUI.Instance.Toggle());
            ConfigureSlot("Inventory", TranslateKeyEnum.QuickAccessInventory, p => p.InventoryKey, () => InventoryUI.Instance.Toggle());
            ConfigureSlot("Character", TranslateKeyEnum.QuickAccessCharacter, p => p.CharacterKey, () => CharacterUI.Instance.Toggle());
            ConfigureSlot("Chat", TranslateKeyEnum.QuickAccessChat, p => p.ChatKey, () => ChatUI.Instance.Toggle());
            ConfigureSlot("Friends", TranslateKeyEnum.QuickAccessFriends, p => p.FriendsKey, () => FriendListUI.Instance.Toggle());
            ConfigureSlot("Journal", TranslateKeyEnum.QuickAccessJournal, p => p.JournalKey, () => QuestJournalUI.Instance.Toggle());
            ConfigureSlot("DamageMeter", TranslateKeyEnum.QuickAccessDamageMeter, p => p.DamageMeterKey, () => FindFirstObjectByType<DamageMeterUI>().Toggle());
            ConfigureSlot("Settings", TranslateKeyEnum.QuickAccessSettings, null, () => SettingsUI.Instance.Toggle());
        }

        private void Update()
        {
            var size = ((RectTransform)transform).rect.size;

            if (size == _canvasSize)
            {
                return;
            }

            _canvasSize = size;
            var barSize = GetBarSize(size.x);

            _layout.constraintCount = SlotCount;
            _layout.cellSize = Vector2.one * barSize.y;
            _bar.sizeDelta = barSize;
        }

        internal float GetLeftEdge(float canvasWidth)
        {
            var barWidth = GetBarSize(canvasWidth).x;

            return canvasWidth * _bar.anchorMin.x + _bar.anchoredPosition.x - barWidth * _bar.pivot.x;
        }

        private Vector2 GetBarSize(float canvasWidth)
        {
            var gaps = (SlotCount - 1) * _layout.spacing.x;
            var cellSize = Mathf.Clamp((canvasWidth - 32f - gaps) / SlotCount, 0f, 50f);

            return new Vector2(SlotCount * cellSize + gaps, cellSize);
        }

        private void ConfigureSlot(string name, TranslateKeyEnum titleKey, Func<GameplayPreferences, string> binding, UnityAction onClick)
        {
            var slot = _bar.Find(name);

            if (slot == null)
            {
                Debug.LogWarning($"QuickAccessUI -> Missing slot. Name: {name}");

                return;
            }

            var preview = slot.Find("Preview").gameObject;
            var label = preview.transform.Find("Title").GetComponent<TMP_Text>();
            var translation = label.GetComponent<TranslateUI>();

            if (translation != null)
            {
                translation.enabled = false;
            }

            _previews.Add(preview);

            var button = slot.GetComponent<ButtonUI>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(onClick);

            var key = slot.gameObject.GetInstanceID().ToString();
            _keys.Add(key);

            OnPointerEnterSubscription.Instance.Subscribe(key, (e) =>
            {
                if (_previewsEnabled)
                {
                    var title = TranslateManager.Instance.GetByKey(titleKey);
                    var shortcut = binding?.Invoke(CharacterSettingsManager.Instance.Preferences);
                    label.text = shortcut == null ? title : $"{title} ({GameplayShortcuts.DisplayName(shortcut)})";
                    preview.SetActive(true);
                }
            });

            OnPointerExitSubscription.Instance.Subscribe(key, (e) =>
            {
                preview.SetActive(false);
            });
        }

        public void SetPreviewsEnabled(bool enabled)
        {
            _previewsEnabled = enabled;

            if (enabled)
            {
                return;
            }

            foreach (var preview in _previews)
            {
                preview.SetActive(false);
            }
        }

        protected override void OnDestroy()
        {
            foreach (var key in _keys)
            {
                OnPointerEnterSubscription.Instance.Unsubscribe(key);
                OnPointerExitSubscription.Instance.Unsubscribe(key);
            }

            base.OnDestroy();
        }
    }
}
