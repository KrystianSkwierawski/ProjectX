using System;
using System.Linq;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Inventory;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Shared.UI
{
    public sealed class ActionBarsUI : MonoSingleton<ActionBarsUI>
    {
        internal const float CastBarGap = 8f;

        private readonly Slot[] _slots = new Slot[CharacterSettingsManager.SlotCount];
        private RectTransform _bar;
        private RectTransform _castBar;
        private RectTransform _castBarBorder;
        private GridLayoutGroup _layout;
        private Vector2 _lastCanvasSize;
        private InventoryItemEnum[] _bindings;
        private string[] _displayedShortcutKeys;
        private int _editRevision;
        private int _pendingBindingSaves;

        protected override bool PersistBetweenScenes => false;

        private void Start()
        {
            _bar = (RectTransform)transform.Find("ActionBars");
            _layout = _bar.GetComponent<GridLayoutGroup>();

            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name == "ProgressBarCanvas")
                {
                    _castBar = root.transform.Find("ProgressBar") as RectTransform;
                    _castBarBorder = root.transform.Find("ProgressBarBorder") as RectTransform;
                    break;
                }
            }

            RefreshLayout();
            _bindings = CharacterSettingsManager.Instance.Dto?.ActionBars?.ToArray()
                ?? new InventoryItemEnum[CharacterSettingsManager.SlotCount];

            for (var i = 0; i < _slots.Length; i++)
            {
                var index = i;
                var root = _bar.GetChild(i);
                var preview = root.Find("Preview").gameObject;
                var slot = new Slot
                {
                    Root = root,
                    Image = root.Find("Background").GetComponent<RawImage>(),
                    Count = root.Find("Text").GetComponent<TextMeshProUGUI>(),
                    Shortcut = root.Find("Shortcut").GetComponent<TextMeshProUGUI>(),
                    Preview = preview,
                    Title = preview.transform.Find("Title").GetComponent<TextMeshProUGUI>(),
                    Description = preview.transform.Find("Description").GetComponent<TextMeshProUGUI>(),
                    Key = root.gameObject.GetInstanceID().ToString()
                };
                _slots[i] = slot;

                slot.Shortcut.enableAutoSizing = true;
                slot.Shortcut.fontSizeMin = 9f;
                slot.Shortcut.fontSizeMax = 18f;
                slot.Shortcut.textWrappingMode = TextWrappingModes.NoWrap;

                var button = root.GetComponent<ButtonUI>();
                button.onClick.RemoveAllListeners();

                button.OnRightClick.AddListener(() => InventoryUI.Instance.UseActionBarItem(GetBinding(index)));

                InventoryUI.Instance.ConfigureItemDrag(root.gameObject, slot.Image, slot.Count,
                    () => GetBinding(index), eventData =>
                    {
                        var target = Array.FindIndex(_slots, x => RectTransformUtility.RectangleContainsScreenPoint(
                            (RectTransform)x.Root, eventData.position, eventData.pressEventCamera));
                        if (target >= 0 && target != index)
                        {
                            (_bindings[index], _bindings[target]) = (_bindings[target], _bindings[index]);
                            PersistBindingsAsync().Forget();
                        }
                        else if (!RectTransformUtility.RectangleContainsScreenPoint(_bar, eventData.position, eventData.pressEventCamera))
                        {
                            SaveSlotAsync(index, InventoryItemEnum.None).Forget();
                        }
                    });

                OnPointerEnterSubscription.Instance.Subscribe(slot.Key, e =>
                {
                    if (!InventoryUI.Instance.IsDragging && GetBinding(index) != InventoryItemEnum.None)
                    {
                        slot.Preview.SetActive(true);
                    }
                });

                OnPointerExitSubscription.Instance.Subscribe(slot.Key, e => slot.Preview.SetActive(false));
            }

            RefreshShortcutLabels(CharacterSettingsManager.Instance.Preferences.ActionBarKeys);
            RefreshInventory();

            CharacterSettingsManager.Instance.ActionBarBindingsConfirmed += SynchronizeConfirmedBindings;
            UserManager.Instance.LanguageChanged += RefreshInventory;
        }

        private void Update()
        {
            if (_bar == null)
            {
                return;
            }

            RefreshLayout();

            if (InventoryUI.Instance.IsDragging)
            {
                foreach (var slot in _slots)
                {
                    slot.Preview.SetActive(false);
                }
            }

            var shortcutKeys = CharacterSettingsManager.Instance.Preferences.ActionBarKeys;

            if (_displayedShortcutKeys != shortcutKeys)
            {
                RefreshShortcutLabels(shortcutKeys);
            }

            for (var i = 0; i < _slots.Length; i++)
            {
                if (GameplayShortcuts.WasPressed(shortcutKeys[i]))
                {
                    InventoryUI.Instance.UseActionBarItem(GetBinding(i));
                    break;
                }
            }
        }

        private void RefreshShortcutLabels(string[] shortcutKeys)
        {
            _displayedShortcutKeys = shortcutKeys;

            for (var i = 0; i < _slots.Length; i++)
            {
                _slots[i].Shortcut.text = GameplayShortcuts.DisplayName(shortcutKeys[i], compact: true);
            }
        }

        private void RefreshLayout()
        {
            var canvasSize = ((RectTransform)transform).rect.size;

            if (canvasSize == _lastCanvasSize)
            {
                return;
            }

            _lastCanvasSize = canvasSize;

            var columns = canvasSize.x >= 740f ? 10 : 5;
            var spacing = _layout.spacing;
            var cellSize = Mathf.Min(50f, (canvasSize.x - 32f - (columns - 1) * spacing.x) / columns);

            _layout.constraintCount = columns;
            _layout.cellSize = new Vector2(cellSize, cellSize);
            _bar.sizeDelta = new Vector2(columns * (cellSize + spacing.x) - spacing.x,
                (10 / columns) * (cellSize + spacing.y) - spacing.y);

            var actionBarRight = (canvasSize.x + _bar.sizeDelta.x) * .5f;
            var quickAccess = QuickAccessUI.Instance;
            var needsSeparateRow = quickAccess != null && actionBarRight + spacing.x > quickAccess.GetLeftEdge(canvasSize.x);

            _bar.anchoredPosition = new Vector2(0f, needsSeparateRow ? 84f : 16f);

            if (_castBar != null && _castBarBorder != null)
            {
                var position = new Vector2(0f, _bar.anchoredPosition.y + _bar.rect.height + CastBarGap);

                _castBar.anchoredPosition = position;
                _castBarBorder.anchoredPosition = position;
            }
        }

        private InventoryItemEnum GetBinding(int index) => _bindings?[index] ?? InventoryItemEnum.None;

        public bool TryAssignDrop(GameObject target, InventoryItemDto item)
        {
            if (target == null)
            {
                return false;
            }

            var index = Array.FindIndex(_slots, x => x != null && target.transform.IsChildOf(x.Root));

            if (index < 0)
            {
                return false;
            }

            if (item?.Type.IsActionBarItem() == true)
            {
                SaveSlotAsync(index, item.Type).Forget();
            }
            else
            {
                Debug.Log($"Action bar assignment rejected. Item: {item?.Type}, Slot: {index}");
                LogUI.Instance.ShowAsync(TranslateManager.Instance.GetByKey(TranslateKeyEnum.ActionBarsUsableOnly), color: ColorUI.Red).Forget();
            }

            return true;
        }

        private UniTask SaveSlotAsync(int index, InventoryItemEnum type)
        {
            _bindings[index] = type;
            return PersistBindingsAsync();
        }

        private async UniTask PersistBindingsAsync()
        {
            var cancellationToken = this.GetCancellationTokenOnDestroy();
            var revision = ++_editRevision;
            var snapshot = _bindings.ToArray();

            RefreshInventory();
            _pendingBindingSaves++;

            try
            {
                await CharacterSettingsManager.Instance.SaveBindingsAsync(snapshot, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Action bar save failed. CharacterId: {UserManager.Instance.SelectedCharacterId}, Revision: {revision}, Error: {exception.Message}");

                if (!cancellationToken.IsCancellationRequested)
                {
                    LogUI.Instance.ShowAsync(TranslateManager.Instance.GetByKey(TranslateKeyEnum.CharacterSettingsSaveFailed), color: ColorUI.Red).Forget();
                }
            }
            finally
            {
                _pendingBindingSaves--;

                if (!cancellationToken.IsCancellationRequested)
                {
                    SynchronizeConfirmedBindings();
                }
            }
        }

        private void SynchronizeConfirmedBindings()
        {
            var settings = CharacterSettingsManager.Instance.Dto;

            if (_pendingBindingSaves != 0 || settings?.ActionBars == null
                || settings.CharacterId != UserManager.Instance.SelectedCharacterId
                || _bindings.SequenceEqual(settings.ActionBars))
            {
                return;
            }

            InventoryUI.Instance.CancelDrag();
            _bindings = settings.ActionBars.ToArray();
            RefreshInventory();

            Debug.Log($"Action bar synchronized with confirmed bindings. CharacterId: {settings.CharacterId}, Revision: {_editRevision}.");
        }

        public void RefreshInventory()
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i];

                if (slot == null)
                {
                    continue;
                }

                var type = GetBinding(i);
                var count = InventoryManager.Instance.Dto?.Inventory?.Items
                    .Where(x => x.Type == type).Sum(x => x.Count) ?? 0;

                ChatItemSource.Bind(slot.Root, type);

                InventoryUI.Instance.Textures.TryGetValue(type, out var texture);
                slot.Image.texture = type == InventoryItemEnum.None ? null : texture ?? Resources.Load<Texture>($"Icons/{type}");
                slot.Image.color = type == InventoryItemEnum.None ? ColorUI.Black : count > 0 ? ColorUI.White : Color.gray;
                slot.Count.gameObject.SetActive(type != InventoryItemEnum.None);
                slot.Count.text = count.ToString();
                slot.Preview.SetActive(false);
                slot.Title.text = type == InventoryItemEnum.None ? string.Empty : TranslateManager.Instance.GetByKey($"{type}Title");
                slot.Description.text = type == InventoryItemEnum.None ? string.Empty
                    : InventoryUI.Instance.PrepareDescription(new InventoryItemDto { Type = type, Count = 1 })
                        + "\n" + TranslateManager.Instance.GetByKey(TranslateKeyEnum.ActionBarsClearHint);
            }
        }

        protected override void OnDestroy()
        {
            CharacterSettingsManager.Instance.ActionBarBindingsConfirmed -= SynchronizeConfirmedBindings;
            UserManager.Instance.LanguageChanged -= RefreshInventory;

            foreach (var slot in _slots.Where(x => x != null))
            {
                OnPointerEnterSubscription.Instance.Unsubscribe(slot.Key);
                OnPointerExitSubscription.Instance.Unsubscribe(slot.Key);
            }

            base.OnDestroy();
        }

        private sealed class Slot
        {
            public Transform Root;
            public RawImage Image;
            public TextMeshProUGUI Count;
            public TextMeshProUGUI Shortcut;
            public GameObject Preview;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Description;
            public string Key;
        }
    }
}
