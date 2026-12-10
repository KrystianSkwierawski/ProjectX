using Assets.Scripts.Areas.Professions.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Inventory.Shared;
using Assets.Scripts.Areas.Inventory.Subscriptions;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.UI;
using Cysharp.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Inventory.UI
{
    public class InventoryUI : MonoSingleton<InventoryUI>
    {
        public readonly IDictionary<InventoryItemEnum, Texture> Textures = new Dictionary<InventoryItemEnum, Texture>();

        #region Prefab

        [SerializeField] private GameObject _inventorySlotPrefab;

        [SerializeField] private GameObject _inventoryDragPreviewPrefab;

        #endregion

        #region GameObject

        public GameObject InventoryCanvas { get; private set; }

        public GameObject Inventory { get; private set; }

        public GameObject InventoryContent { get; private set; }

        public GameObject Loot { get; private set; }

        public GameObject LootContent { get; private set; }

        #endregion

        private ObjectPool<InventorySlot> _lootObjectPool;
        private readonly IDictionary<InventoryItemEnum, InventorySlot> _lootPoolObjects = new Dictionary<InventoryItemEnum, InventorySlot>();
        private InventorySlot[] _inventorySlots;
        private GameObject _dragPreview;
        private Canvas _dragCanvas;
        private int _draggedSlotIndex = -1;
        private GearSlot _draggedGearSlot;
        private InventorySlot _draggedLootSlot;
        private InventoryItemDto _draggedItem;
        private bool _isDraggingMerchantItem;
        private bool _isDraggingTradeItem;
        private RawImage _dragSourceImage;
        private bool _dragSourceImageWasEnabled;
        private Texture _dragSourceTexture;
        private Color _dragSourceColor;
        private TextMeshProUGUI _dragSourceMesh;
        private bool _dragSourceMeshWasEnabled;

        private Action<PointerEventData> _externalItemDrop;

        public bool IsDragging => _externalItemDrop != null || _draggedSlotIndex >= 0
            || _draggedGearSlot != null
            || _draggedLootSlot != null
            || _isDraggingMerchantItem
            || _isDraggingTradeItem;

        internal GameObject SlotPrefab => _inventorySlotPrefab;

        public void Start()
        {
            InventoryCanvas = GameObject.Find("InventoryCanvas");
            Inventory = InventoryCanvas.transform.Find("Inventory").gameObject;
            Inventory.transform.Find("Close").GetComponent<Button>().onClick.AddListener(Toggle);
            InventoryContent = Inventory.transform.Find("Viewport/Content").gameObject;
            Loot = InventoryCanvas.transform.Find("Loot").gameObject;
            LootContent = Loot.transform.Find("Viewport/Content").gameObject;

            InitTextures();

            _lootObjectPool = new ObjectPool<InventorySlot>(
               createFunc: () =>
               {
                   var obj = Instantiate(_inventorySlotPrefab, LootContent.transform);
                   var mesh = obj.transform.Find("Text").GetComponent<TextMeshProUGUI>();
                   var icon = obj.transform.Find("Background").GetComponent<RawImage>();

                   mesh.rectTransform.SetParent(icon.rectTransform, false);
                   mesh.rectTransform.anchorMin = Vector2.zero;
                   mesh.rectTransform.anchorMax = Vector2.one;
                   mesh.rectTransform.offsetMin = new Vector2(2, 2);
                   mesh.rectTransform.offsetMax = new Vector2(-2, -2);
                   mesh.alignment = TextAlignmentOptions.BottomRight;
                   mesh.fontSizeMax = 16;
                   mesh.raycastTarget = false;

                   var preview = obj.transform.Find("Preview").gameObject;
                   var slot = new InventorySlot
                   {
                       Index = -1,
                       GameObject = obj,
                       Image = obj.transform.Find("Background").GetComponent<RawImage>(),
                       Mesh = mesh,
                       HoverUI = obj.GetComponent<HoverUI>(),
                       Button = obj.GetComponent<ButtonUI>(),
                       DragTrigger = obj.GetComponent<EventTrigger>() ?? obj.AddComponent<EventTrigger>(),
                       Preview = preview,
                       PreviewTitleMesh = preview.transform.Find("Title").GetComponent<TextMeshProUGUI>(),
                       PreviewDescriptionMesh = preview.transform.Find("Description").GetComponent<TextMeshProUGUI>(),
                   };

                   var key = obj.GetInstanceID().ToString();

                   OnPointerEnterSubscription.Instance.Subscribe(key, (e) =>
                   {
                       if (!IsDragging && slot.Item != null)
                       {
                           slot.Preview.SetActive(true);
                       }
                   });

                   OnPointerExitSubscription.Instance.Subscribe(key, (e) =>
                   {
                       slot.Preview.SetActive(false);
                   });

                   AddDragEvent(slot.DragTrigger, EventTriggerType.BeginDrag, (eventData) => BeginLootDrag(slot, eventData));
                   AddDragEvent(slot.DragTrigger, EventTriggerType.Drag, Drag);
                   AddDragEvent(slot.DragTrigger, EventTriggerType.EndDrag, EndLootDrag);

                   return slot;
               },
               actionOnGet: (InventorySlot obj) =>
               {
                   obj.GameObject.SetActive(true);
                   obj.Image.enabled = true;
                   obj.Mesh.enabled = true;
                   obj.Mesh.gameObject.SetActive(true);
                   obj.HoverUI.enabled = true;
                   obj.DragTrigger.enabled = false;
               },
               actionOnRelease: (InventorySlot obj) =>
               {
                   obj.Item = null;
                   obj.Type = InventoryItemEnum.None;
                   obj.LootClientId = 0;
                   obj.DragTrigger.enabled = false;
                   obj.HoverUI.enabled = false;
                   obj.Button.OnRightClick.RemoveAllListeners();
                   obj.Preview.SetActive(false);
                   obj.GameObject.SetActive(false);
               }
            );

            UserManager.Instance.LanguageChanged += RefreshLocalizedPreviews;
        }

        public void Toggle()
        {
            if (Inventory.activeSelf)
            {
                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.InventoryClose, 0.5f);

                var stash = CharacterStash.Local;

                if (stash?.IsOpening == true)
                {
                    stash.Close();
                    Debug.Log($"Pending stash open canceled with inventory close. CharacterId: {UserManager.Instance.SelectedCharacterId}.");
                }

                ClearDragPreview();
                Inventory.SetActive(false);

                return;
            }

            Show();
        }

        public void Show()
        {
            if (Inventory.activeSelf)
            {
                return;
            }

            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.InventoryOpen, 0.5f);

            Inventory.SetActive(true);

            if (_lootPoolObjects.Count > 0)
            {
                Loot.SetActive(true);
            }
        }

        public void UpdateInventory(CharacterInventoryDto dto)
        {
            ActionBarsUI.Instance?.RefreshInventory();
            ClearDragPreview();
            _inventorySlots ??= InstantiateInventorySlots(dto.Count).ToArray();
            var visibleItems = TradeUI.Instance?.GetAvailableInventoryItems(dto.Inventory.Items) ?? dto.Inventory.Items.ToArray();

            for (int i = 0; i < _inventorySlots.Length; i++)
            {
                var slot = _inventorySlots[i];
                var item = visibleItems.ElementAtOrDefault(i);
                slot.Item = item;

                ItemRarityUI.Apply(slot.Image.transform.parent, item != null && item.Count > 0 ? item.Type : InventoryItemEnum.None);

                if (item == null || item.Type == InventoryItemEnum.None || item.Count <= 0)
                {
                    slot.Mesh.gameObject.SetActive(false);
                    slot.Mesh.text = "0";
                    slot.Image.color = ColorUI.Black;
                    slot.Image.texture = null;
                    slot.Type = InventoryItemEnum.None;
                    slot.HoverUI.enabled = false;
                    slot.DragTrigger.enabled = false;
                    slot.Button.OnRightClick.RemoveAllListeners();
                    slot.Preview.SetActive(false);

                    continue;
                }

                slot.Mesh.gameObject.SetActive(true);
                slot.Mesh.text = item.Count.ToString();
                slot.Image.color = ColorUI.White;
                slot.Image.texture = Textures[item.Type];

                UpdatePreviewText(slot, item);

                slot.Type = item.Type;
                slot.HoverUI.enabled = true;
                slot.DragTrigger.enabled = true;

                slot.Button.OnRightClick.RemoveAllListeners();

                var slotIndex = slot.Index;

                slot.Button.OnRightClick.AddListener(() =>
                {
                    if (TradeUI.Instance?.HasSession == true)
                    {
                        TradeUI.Instance.AddToOffer(item, slotIndex);

                        return;
                    }

                    if (Keyboard.current.altKey.isPressed)
                    {
                        SplitStack(slotIndex);

                        return;
                    }

                    if (CraftingUI.Instance?.IsFarmOpen == true)
                    {
                        CraftingUI.Instance.DepositSeed(slotIndex);

                        return;
                    }

                    if (StashUI.Instance?.IsOpen == true)
                    {
                        StashUI.Instance.Deposit(slotIndex);

                        return;
                    }

                    UseItem(CreateUsableItem(item), UsableItemFromEnum.Inventory);
                });
            }
        }

        public void RefreshTradeInventory()
        {
            if (_inventorySlots != null && InventoryManager.Instance.Dto != null)
            {
                UpdateInventory(InventoryManager.Instance.Dto);
            }
        }

        private void RefreshLocalizedPreviews()
        {
            foreach (var slot in _inventorySlots ?? Array.Empty<InventorySlot>())
            {
                if (slot.Item is { Type: not InventoryItemEnum.None, Count: > 0 } item)
                {
                    UpdatePreviewText(slot, item);
                }
            }

            foreach (var slot in _lootPoolObjects.Values)
            {
                UpdatePreviewText(slot, slot.Item);
            }
        }

        private void UpdatePreviewText(InventorySlot slot, InventoryItemDto item)
        {
            slot.PreviewTitleMesh.text = TranslateManager.Instance.GetByKey($"{item.Type}Title");
            slot.PreviewDescriptionMesh.text = PrepareDescription(item);
        }

        private void BeginDrag(InventorySlot slot, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left
                || slot.Type == InventoryItemEnum.None
                || slot.Index < 0
                || slot.Index >= InventoryManager.Instance.Dto.Inventory.Items.Count)
            {
                return;
            }

            var item = slot.Item;

            ClearDragPreview();
            _draggedSlotIndex = slot.Index;
            _draggedItem = TradeUI.Instance?.HasSession == true ? CloneItem(item) : CreateUsableItem(item);

            HidePreviews();
            GearUI.Instance.HidePreviews();
            MerchantUI.Instance.HidePreviews();

            if (!CreateDragPreview(
                slot.GameObject,
                slot.Image.texture,
                slot.Mesh.text,
                slot.Mesh.gameObject.activeSelf,
                eventData))
            {
                ClearDragPreview();

                return;
            }

            SetDragSourcePlaceholder(slot.Image, slot.Mesh, null, ColorUI.Black);
        }

        public void ConfigureItemDrag(GameObject source, RawImage image, TextMeshProUGUI count,
            Func<InventoryItemEnum> getBinding, Action<PointerEventData> onDrop)
        {
            var trigger = source.GetComponent<EventTrigger>() ?? source.AddComponent<EventTrigger>();
            AddDragEvent(trigger, EventTriggerType.BeginDrag, eventData =>
            {
                if (eventData.button != PointerEventData.InputButton.Left || getBinding() == InventoryItemEnum.None)
                {
                    return;
                }

                ClearDragPreview();

                if (!CreateDragPreview(source, image.texture, count.text, count.gameObject.activeSelf, eventData))
                {
                    ClearDragPreview();

                    return;
                }

                _externalItemDrop = onDrop;
                HidePreviews();
                source.transform.Find("Preview")?.gameObject.SetActive(false);
                SetDragSourcePlaceholder(image, count, null, ColorUI.Black);
                eventData.eligibleForClick = false;
            });
            AddDragEvent(trigger, EventTriggerType.Drag, Drag);
            AddDragEvent(trigger, EventTriggerType.EndDrag, eventData =>
            {
                var drop = _externalItemDrop;
                if (drop == null)
                {
                    return;
                }

                ClearDragPreview();
                drop(eventData);
            });
        }

        public void ConfigureGearDrag(GearSlot slot)
        {
            slot.DragTrigger = slot.GameObject.GetComponent<EventTrigger>() ?? slot.GameObject.AddComponent<EventTrigger>();

            AddDragEvent(slot.DragTrigger, EventTriggerType.BeginDrag, (eventData) => BeginGearDrag(slot, eventData));
            AddDragEvent(slot.DragTrigger, EventTriggerType.Drag, Drag);
            AddDragEvent(slot.DragTrigger, EventTriggerType.EndDrag, EndGearDrag);
        }

        public EventTrigger ConfigureMerchantDrag(
            GameObject source,
            RawImage image,
            TextMeshProUGUI mesh,
            Func<InventoryItemDto> getItem)
        {
            var trigger = source.GetComponent<EventTrigger>() ?? source.AddComponent<EventTrigger>();

            AddDragEvent(trigger, EventTriggerType.BeginDrag, (eventData) => BeginMerchantDrag(source, image, mesh, getItem(), eventData));
            AddDragEvent(trigger, EventTriggerType.Drag, Drag);
            AddDragEvent(trigger, EventTriggerType.EndDrag, EndMerchantDrag);

            return trigger;
        }

        public void ConfigureTradeOfferDrag(GameObject source, RawImage image, TextMeshProUGUI mesh, Func<InventoryItemDto> getItem)
        {
            var trigger = source.GetComponent<EventTrigger>() ?? source.AddComponent<EventTrigger>();
            var scroll = source.GetComponentInParent<ScrollRect>();

            AddDragEvent(trigger, EventTriggerType.BeginDrag, eventData => BeginTradeOfferDrag(source, image, mesh, getItem(), eventData));
            AddDragEvent(trigger, EventTriggerType.Drag, Drag);
            AddDragEvent(trigger, EventTriggerType.EndDrag, EndTradeOfferDrag);

            // EventTrigger consumes scroll events too; keep the offer scrollable over its items.
            if (scroll != null)
            {
                AddDragEvent(trigger, EventTriggerType.Scroll, scroll.OnScroll);
            }
        }

        private void BeginTradeOfferDrag(GameObject source, RawImage image, TextMeshProUGUI mesh, InventoryItemDto item, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || item == null || item.Count <= 0 || TradeUI.Instance?.CanEditOffer != true)
            {
                return;
            }

            ClearDragPreview();
            _isDraggingTradeItem = true;
            _draggedItem = CloneItem(item);
            HidePreviews();
            TradeUI.Instance.HidePreviews();

            if (!CreateDragPreview(source, image.texture, mesh.text, mesh.gameObject.activeSelf, eventData))
            {
                ClearDragPreview();

                return;
            }

            SetDragSourcePlaceholder(image, mesh, null, ColorUI.Black);
            // A slot is also a Button: releasing a drag over it must not count as removal by click.
            eventData.eligibleForClick = false;
        }

        private void EndTradeOfferDrag(PointerEventData eventData)
        {
            if (!_isDraggingTradeItem)
            {
                return;
            }

            var item = _draggedItem;
            var target = eventData.pointerCurrentRaycast.gameObject;
            var returnToInventory = target != null && target.transform.IsChildOf(Inventory.transform);

            ClearDragPreview();

            if (returnToInventory)
            {
                TradeUI.Instance?.RemoveFromOffer(item.Type);
            }
        }

        private void BeginGearDrag(GearSlot slot, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !slot.HasItem)
            {
                return;
            }

            ClearDragPreview();
            _draggedGearSlot = slot;
            _draggedItem = CreateUsableItem(slot.Item);

            HidePreviews();
            GearUI.Instance.HidePreviews();
            MerchantUI.Instance.HidePreviews();

            if (!CreateDragPreview(
                slot.GameObject,
                slot.Image.texture,
                slot.Mesh.text,
                slot.Mesh.enabled && slot.Mesh.gameObject.activeSelf,
                eventData))
            {
                ClearDragPreview();

                return;
            }

            SetDragSourcePlaceholder(
                slot.Image,
                slot.Mesh,
                Textures[slot.TemplateType],
                ColorUI.White);
        }

        private void BeginMerchantDrag(
            GameObject source,
            RawImage image,
            TextMeshProUGUI mesh,
            InventoryItemDto item,
            PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left
                || item == null
                || item.Type is InventoryItemEnum.None or InventoryItemEnum.Currency
                || item.Count <= 0)
            {
                return;
            }

            ClearDragPreview();
            _isDraggingMerchantItem = true;
            _draggedItem = CloneItem(item);

            HidePreviews();
            GearUI.Instance.HidePreviews();
            MerchantUI.Instance.HidePreviews();

            if (!CreateDragPreview(
                source,
                image.texture,
                mesh.text,
                mesh.gameObject.activeSelf,
                eventData))
            {
                ClearDragPreview();

                return;
            }

            SetDragSourcePlaceholder(image, mesh, null, ColorUI.Black);
        }

        private void BeginLootDrag(InventorySlot slot, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left
                || slot.Item == null
                || slot.Item.Type == InventoryItemEnum.None
                || slot.Item.Count <= 0)
            {
                return;
            }

            ClearDragPreview();
            _draggedLootSlot = slot;
            _draggedItem = CloneItem(slot.Item);

            HidePreviews();
            GearUI.Instance.HidePreviews();
            MerchantUI.Instance.HidePreviews();

            if (!CreateDragPreview(
                slot.GameObject,
                slot.Image.texture,
                slot.Mesh.text,
                slot.Mesh.enabled && slot.Mesh.gameObject.activeSelf,
                eventData))
            {
                ClearDragPreview();

                return;
            }

            SetDragSourcePlaceholder(slot.Image, slot.Mesh, null, ColorUI.Black);
        }

        private bool CreateDragPreview(
            GameObject source,
            Texture texture,
            string countText,
            bool showCount,
            PointerEventData eventData)
        {
            _dragCanvas = source.GetComponentInParent<Canvas>();

            if (_dragCanvas == null || _inventoryDragPreviewPrefab == null)
            {
                return false;
            }

            _dragPreview = Instantiate(_inventoryDragPreviewPrefab, _dragCanvas.transform);

            var previewRect = _dragPreview.GetComponent<RectTransform>();
            previewRect.SetAsLastSibling();

            var previewImage = _dragPreview.GetComponent<RawImage>();
            previewImage.texture = texture;

            var count = _dragPreview.transform.Find("Count").GetComponent<TextMeshProUGUI>();
            count.text = countText;
            count.gameObject.SetActive(showCount);

            UpdateDragPreviewPosition(eventData);

            return true;
        }

        private void Drag(PointerEventData eventData)
        {
            if (_dragPreview != null)
            {
                UpdateDragPreviewPosition(eventData);
            }
        }

        private void EndDrag(PointerEventData eventData)
        {
            if (_draggedSlotIndex < 0)
            {
                return;
            }

            var sourceSlotIndex = _draggedSlotIndex;
            var item = _draggedItem;
            var targetGameObject = eventData.pointerCurrentRaycast.gameObject;
            var targetButton = targetGameObject?.GetComponentInParent<ButtonUI>();
            var targetInventorySlot = _inventorySlots.Where(x => x.Button == targetButton).FirstOrDefault();
            var targetGearSlot = GearUI.Instance.GetSlot(targetButton);
            var targetMerchant = MerchantUI.Instance.IsDropTarget(targetGameObject);
            var targetTradeOffer = TradeUI.Instance?.IsMyOfferDropTarget(targetGameObject) == true;

            ClearDragPreview();

            if (ActionBarsUI.Instance?.TryAssignDrop(targetGameObject, item) == true)
            {
                eventData.eligibleForClick = false;
                return;
            }

            var farmIndex = CraftingUI.Instance?.GetFarmSlotIndex(targetGameObject) ?? -1;

            if (farmIndex >= 0)
            {
                eventData.eligibleForClick = false;
                CraftingUI.Instance.DepositSeed(sourceSlotIndex, farmIndex);

                return;
            }

            var stashIndex = StashUI.Instance?.GetSlotIndex(targetGameObject) ?? -1;

            if (stashIndex >= 0)
            {
                eventData.eligibleForClick = false;
                StashUI.Instance.Deposit(sourceSlotIndex, stashIndex);

                return;
            }

            if (targetInventorySlot != null)
            {
                if (targetInventorySlot.Index == sourceSlotIndex
                    || TradeUI.Instance?.IsInventorySlotReserved(sourceSlotIndex) == true
                    || TradeUI.Instance?.IsInventorySlotReserved(targetInventorySlot.Index) == true)
                {
                    return;
                }

                MoveInventorySubscription.Instance.Invoke(
                    UserManager.Instance.OwnerClientId.ToString(),
                    new MoveInventorySubscriptionEvent
                    {
                        SourceSlotIndex = sourceSlotIndex,
                        TargetSlotIndex = targetInventorySlot.Index,
                    });

                return;
            }

            if (targetGearSlot != null && item != null && item.Type.IsGear()
                && item.Type.GetGearSlot() == targetGearSlot.TemplateType)
            {
                UseItem(item, UsableItemFromEnum.Inventory);

                return;
            }

            if (targetTradeOffer && item != null)
            {
                TradeUI.Instance.AddToOffer(item, sourceSlotIndex);

                return;
            }

            if (targetMerchant && item != null && item.Type != InventoryItemEnum.Currency)
            {
                UseItem(item, UsableItemFromEnum.Inventory);
            }
        }

        private void EndGearDrag(PointerEventData eventData)
        {
            if (_draggedGearSlot == null)
            {
                return;
            }

            var item = _draggedItem;
            var targetButton = eventData.pointerCurrentRaycast.gameObject?.GetComponentInParent<ButtonUI>();
            var targetInventorySlot = _inventorySlots.Where(x => x.Button == targetButton).FirstOrDefault();

            ClearDragPreview();

            if (targetInventorySlot != null && item != null)
            {
                UseItem(item, UsableItemFromEnum.Gear);
            }
        }

        private void EndMerchantDrag(PointerEventData eventData)
        {
            if (!_isDraggingMerchantItem)
            {
                return;
            }

            var item = _draggedItem;
            var targetButton = eventData.pointerCurrentRaycast.gameObject?.GetComponentInParent<ButtonUI>();
            var targetInventorySlot = _inventorySlots?.Where(x => x.Button == targetButton).FirstOrDefault();

            ClearDragPreview();

            if (targetInventorySlot != null && item != null)
            {
                MerchantUI.Instance.Purchase(item);
            }
        }

        private void EndLootDrag(PointerEventData eventData)
        {
            if (_draggedLootSlot == null)
            {
                return;
            }

            var sourceSlot = _draggedLootSlot;
            var targetButton = eventData.pointerCurrentRaycast.gameObject?.GetComponentInParent<ButtonUI>();
            var targetInventorySlot = _inventorySlots?.Where(x => x.Button == targetButton).FirstOrDefault();

            ClearDragPreview();

            if (targetInventorySlot != null)
            {
                TakeLoot(sourceSlot);
            }
        }

        private void UpdateDragPreviewPosition(PointerEventData eventData)
        {
            if (_dragPreview == null || _dragCanvas == null)
            {
                return;
            }

            var canvasRect = (RectTransform)_dragCanvas.transform;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect,
                eventData.position,
                eventData.pressEventCamera,
                out var localPoint))
            {
                ((RectTransform)_dragPreview.transform).anchoredPosition = localPoint;
            }
        }

        private void ClearDragPreview()
        {
            _externalItemDrop = null;
            RestoreDragSource();

            if (_dragPreview != null)
            {
                Destroy(_dragPreview);
            }

            _dragPreview = null;
            _dragCanvas = null;
            _draggedSlotIndex = -1;
            _draggedGearSlot = null;
            _draggedLootSlot = null;
            _draggedItem = null;
            _isDraggingMerchantItem = false;
            _isDraggingTradeItem = false;
        }

        private void SetDragSourcePlaceholder(
            RawImage image,
            TextMeshProUGUI mesh,
            Texture placeholderTexture,
            Color placeholderColor)
        {
            _dragSourceImage = image;
            _dragSourceImageWasEnabled = image != null && image.enabled;
            _dragSourceTexture = image?.texture;
            _dragSourceColor = image != null ? image.color : Color.white;
            _dragSourceMesh = mesh;
            _dragSourceMeshWasEnabled = mesh != null && mesh.enabled;

            if (_dragSourceImage != null)
            {
                _dragSourceImage.enabled = true;
                _dragSourceImage.texture = placeholderTexture;
                _dragSourceImage.color = placeholderColor;
            }

            if (_dragSourceMesh != null)
            {
                _dragSourceMesh.enabled = false;
            }
        }

        private void RestoreDragSource()
        {
            if (_dragSourceImage != null)
            {
                _dragSourceImage.texture = _dragSourceTexture;
                _dragSourceImage.color = _dragSourceColor;
                _dragSourceImage.enabled = _dragSourceImageWasEnabled;
            }

            if (_dragSourceMesh != null)
            {
                _dragSourceMesh.enabled = _dragSourceMeshWasEnabled;
            }

            _dragSourceImage = null;
            _dragSourceTexture = null;
            _dragSourceMesh = null;
        }

        public int GetSlotIndex(GameObject target)
        {
            var button = target != null ? target.GetComponentInParent<ButtonUI>() : null;

            return _inventorySlots?.Where(x => x.Button == button).FirstOrDefault()?.Index ?? -1;
        }

        public void CancelDrag()
        {
            ClearDragPreview();
        }

        private void HidePreviews()
        {
            if (_inventorySlots != null)
            {
                foreach (var inventorySlot in _inventorySlots)
                {
                    inventorySlot.Preview.SetActive(false);
                }
            }

            foreach (var lootSlot in _lootPoolObjects.Values)
            {
                lootSlot.Preview.SetActive(false);
            }
        }

        private static InventoryItemDto CreateUsableItem(InventoryItemDto item)
        {
            return new InventoryItemDto
            {
                Type = item.Type,
                Count = item.Type.IsAmmo() ? item.Count : 1,
            };
        }

        public void UseActionBarItem(InventoryItemEnum type)
        {
            // The shared use subscription sells items while the merchant is open.
            if (!type.IsActionBarItem() || IsDragging || InputFocusUI.IsGameplayInputBlocked
                || StashUI.Instance?.IsOpen == true || TradeUI.Instance?.HasSession == true || MerchantUI.Instance.Merchant.activeSelf
                || NetworkManager.Singleton?.IsConnectedClient != true)
            {
                return;
            }

            var item = InventoryManager.Instance.Dto?.Inventory?.Items
                .FirstOrDefault(x => x.Type == type && x.Count > 0);

            if (item != null)
            {
                Debug.Log($"Action bar use requested. CharacterId: {UserManager.Instance.SelectedCharacterId}, Item: {type}");
                UseItem(CreateUsableItem(item), UsableItemFromEnum.Inventory);
            }
        }

        private static InventoryItemDto CloneItem(InventoryItemDto item)
        {
            return new InventoryItemDto
            {
                Type = item.Type,
                Count = item.Count,
            };
        }

        private static void UseItem(InventoryItemDto item, UsableItemFromEnum from)
        {
            UseItemSubscribtion.Instance.Invoke(UserManager.Instance.OwnerClientId.ToString(), new UseItemSubscribtionEvent
            {
                Item = item,
                From = from,
            });
        }

        private void SplitStack(int sourceSlotIndex)
        {
            if (!InventoryManager.Instance.CanSplit(sourceSlotIndex))
            {
                if (InventoryManager.Instance.IsSplitBlockedByInventoryCapacity(sourceSlotIndex))
                {
                    LogUI.Instance.ShowAsync(
                        TranslateManager.Instance.GetByKey(TranslateKeyEnum.InventoryFull),
                        color: ColorUI.Red)
                        .Forget();
                }

                return;
            }

            SplitInventorySubscription.Instance.Invoke(UserManager.Instance.OwnerClientId.ToString(), new SplitInventorySubscriptionEvent
            {
                SourceSlotIndex = sourceSlotIndex,
            });
        }

        public string PrepareDescription(InventoryItemDto item, InventoryItemEnum comparedWith = InventoryItemEnum.None)
        {
            var sb = new StringBuilder();

            if (item.Type != InventoryItemEnum.None && item.Type != InventoryItemEnum.Currency && item.Type != InventoryItemEnum.Xp)
            {
                sb.AppendLine(ItemRarityUI.Label(item.Type));
            }

            var gearScore = item.Type.GetGearScore();
            var parameters = item.Type.GetInventoryItemParametersAttribute();

            if (gearScore.HasValue)
            {
                AppendStat(sb, TranslateKeyEnum.GearScore, gearScore.Value, comparedWith.GetGearScore());

                if (item.Type.IsAmmo() && parameters != null && parameters.WeaponCategory != WeaponCategoryEnum.None)
                {
                    sb.AppendLine($"<size=90%><color=#A6A6A6>{TranslateManager.Instance.GetByKey(TranslateKeyEnum.Required)}: {TranslateManager.Instance.GetByKey(parameters.WeaponCategory.ToString())}</color></size>");
                }
            }

            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(TranslateManager.Instance.GetByKey($"{item.Type}Description"));

            if (item.Type is not InventoryItemEnum.Currency and not InventoryItemEnum.Xp)
            {
                sb.AppendLine();
            }

            if (parameters != null || item.Type is InventoryItemEnum.StrengthPotion or InventoryItemEnum.SpeedPotion or InventoryItemEnum.FishingPotion or InventoryItemEnum.HerbalismPotion or InventoryItemEnum.LumberjackPotion or InventoryItemEnum.MiningPotion)
            {
                sb.AppendLine();
            }

            if (parameters != null)
            {
                var equipped = comparedWith.GetInventoryItemParametersAttribute();

                AppendStat(sb, TranslateKeyEnum.MaxHealth, parameters.MaxHealth, equipped?.MaxHealth);
                AppendStat(sb, TranslateKeyEnum.Strength, parameters.Strength, equipped?.Strength);
                AppendStat(sb, TranslateKeyEnum.Dexterity, parameters.Dexterity, equipped?.Dexterity);
                AppendStat(sb, TranslateKeyEnum.Speed, parameters.Speed, equipped?.Speed);
                AppendStat(sb, TranslateKeyEnum.Intellect, parameters.Intellect, equipped?.Intellect);
                AppendStat(sb, TranslateKeyEnum.Armor, parameters.Armor, equipped?.Armor);
                AppendStat(sb, TranslateKeyEnum.StatFishing, parameters.Fishing, equipped?.Fishing);
                AppendStat(sb, TranslateKeyEnum.StatHerbalism, parameters.Herbalism, equipped?.Herbalism);
                AppendStat(sb, TranslateKeyEnum.StatLumberjack, parameters.Lumberjack, equipped?.Lumberjack);
                AppendStat(sb, TranslateKeyEnum.StatMining, parameters.Mining, equipped?.Mining);
            }

            if (item.Type == InventoryItemEnum.StrengthPotion)
            {
                sb.AppendLine($"{TranslateManager.Instance.GetByKey(TranslateKeyEnum.Strength)}: {StrengthPotionUsableItem.Bonus}");
            }

            if (item.Type == InventoryItemEnum.SpeedPotion)
            {
                sb.AppendLine($"{TranslateManager.Instance.GetByKey(TranslateKeyEnum.Speed)}: {SpeedPotionUsableItem.Bonus}");
            }

            var professionStat = item.Type switch
            {
                InventoryItemEnum.FishingPotion => TranslateKeyEnum.StatFishing,
                InventoryItemEnum.HerbalismPotion => TranslateKeyEnum.StatHerbalism,
                InventoryItemEnum.LumberjackPotion => TranslateKeyEnum.StatLumberjack,
                InventoryItemEnum.MiningPotion => TranslateKeyEnum.StatMining,
                _ => (TranslateKeyEnum?)null,
            };

            if (professionStat.HasValue)
            {
                sb.AppendLine($"{TranslateManager.Instance.GetByKey(professionStat.Value)}: {GatheringPotionUsableItem.Bonus}");
            }

            if (item.Type is not InventoryItemEnum.Currency and not InventoryItemEnum.Xp)
            {
                if (parameters == null && item.Type is not InventoryItemEnum.StrengthPotion and not InventoryItemEnum.SpeedPotion && !professionStat.HasValue)
                {
                    sb.AppendLine();
                }

                sb.AppendLine($"{TranslateManager.Instance.GetByKey(TranslateKeyEnum.Price)}: {MerchantManager.Instance.GetSellPrice(item)}");
            }

            return sb.ToString();
        }

        private static void AppendStat(StringBuilder text, TranslateKeyEnum key, int value, int? equipped, string suffix = "")
        {
            if (value == 0 && equipped.GetValueOrDefault() == 0)
            {
                return;
            }

            var delta = equipped.HasValue ? value - equipped.Value : 0;
            var difference = delta == 0 ? string.Empty
                : delta > 0 ? $" <color=#65D98A>(+{delta}{suffix})</color>"
                : $" <color=#FF7474>({delta}{suffix})</color>";

            text.AppendLine($"{TranslateManager.Instance.GetByKey(key)}: {value}{suffix}{difference}");
        }

        public void UpdateLoot(InventoryItemDto[] items, ulong clientId)
        {
            var remainingTypes = items.Select(x => x.Type).ToHashSet();

            foreach (var type in _lootPoolObjects.Keys.Where(x => !remainingTypes.Contains(x)).ToArray())
            {
                var removedSlot = _lootPoolObjects[type];

                if (_draggedLootSlot == removedSlot)
                {
                    ClearDragPreview();
                }

                _lootPoolObjects.Remove(type);
                _lootObjectPool.Release(removedSlot);
            }

            Loot.SetActive(items.Length > 0);

            foreach (var item in items)
            {
                if (!_lootPoolObjects.TryGetValue(item.Type, out var slot))
                {
                    slot = _lootObjectPool.Get();
                    var lootSlot = slot;
                    slot.Button.OnRightClick.AddListener(() => TakeLoot(lootSlot));
                    _lootPoolObjects.Add(item.Type, slot);
                }

                slot.Item = CloneItem(item);
                slot.Type = item.Type;
                slot.LootClientId = clientId;
                slot.Mesh.text = item.Count.ToString();
                slot.Image.color = ColorUI.White;
                slot.Image.texture = Textures[item.Type];

                ItemRarityUI.Apply(slot.Image.transform.parent, item.Type);

                UpdatePreviewText(slot, item);
                slot.HoverUI.enabled = true;
                slot.DragTrigger.enabled = true;
            }
        }

        protected override void OnDestroy()
        {
            UserManager.Instance.LanguageChanged -= RefreshLocalizedPreviews;

            base.OnDestroy();
        }

        private void TakeLoot(InventorySlot slot)
        {
            if (Assets.Scripts.Areas.Trade.Mono.Trade.Local?.IsInventoryLocked == true)
            {
                Assets.Scripts.Areas.Trade.Mono.Trade.NotifyInventoryLocked(NetworkManager.Singleton.LocalClientId);

                return;
            }

            if (slot?.Item == null
                || !_lootPoolObjects.TryGetValue(slot.Type, out var activeSlot)
                || activeSlot != slot)
            {
                return;
            }

            var item = CloneItem(slot.Item);
            var type = slot.Type;
            var request = new UpdateCharacterInventoryCommand
            {
                Add = new[] { item },
            };

            if (!InventoryManager.Instance.CanApply(request))
            {
                LogUI.Instance.ShowAsync(
                    TranslateManager.Instance.GetByKey(TranslateKeyEnum.InventoryFull),
                    color: ColorUI.Red)
                    .Forget();

                return;
            }

            UpdateInventorySubscription.Instance.Invoke(
                slot.LootClientId.ToString(),
                new UpdateInventorySubscriptionEvent
                {
                    Request = request,
                });

            _lootPoolObjects.Remove(type);

            _lootObjectPool.Release(slot);

            if (_lootPoolObjects.Count == 0)
            {
                Loot.SetActive(false);
            }
        }

        private void InitTextures()
        {
            foreach (var type in Enum.GetValues(typeof(InventoryItemEnum)).Cast<InventoryItemEnum>())
            {
                var texture = Resources.Load<Texture>($"Icons/{type}") ?? Resources.Load<Texture>($"Icons/{InventoryItemEnum.None}");

                Debug.Log($"UIManager -> Add texture. Type: {type}");

                Textures.Add(type, texture);
            }
        }

        private IEnumerable<InventorySlot> InstantiateInventorySlots(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var slotGameObject = Instantiate(_inventorySlotPrefab, InventoryContent.transform);
                var preview = slotGameObject.transform.Find("Preview").gameObject;
                var slot = new InventorySlot
                {
                    Index = i,
                    GameObject = slotGameObject,
                    Image = slotGameObject.transform.Find("Background").GetComponent<RawImage>(),
                    Mesh = slotGameObject.transform.Find("Text").GetComponent<TextMeshProUGUI>(),
                    HoverUI = slotGameObject.GetComponent<HoverUI>(),
                    Preview = preview,
                    PreviewTitleMesh = preview.transform.Find("Title").GetComponent<TextMeshProUGUI>(),
                    PreviewDescriptionMesh = preview.transform.Find("Description").GetComponent<TextMeshProUGUI>(),
                    Button = slotGameObject.GetComponent<ButtonUI>(),
                    DragTrigger = slotGameObject.AddComponent<EventTrigger>(),
                };

                ItemComparisonUI.Bind(preview, () => slot.Item);

                var key = slotGameObject.GetInstanceID().ToString();

                OnPointerEnterSubscription.Instance.Subscribe(key, (e) =>
                {
                    if (!IsDragging && slot.Type != InventoryItemEnum.None)
                    {
                        slot.Preview.SetActive(true);
                    }
                });

                OnPointerExitSubscription.Instance.Subscribe(key, (e) =>
                {
                    slot.Preview.SetActive(false);
                });

                AddDragEvent(slot.DragTrigger, EventTriggerType.BeginDrag, (eventData) => BeginDrag(slot, eventData));
                AddDragEvent(slot.DragTrigger, EventTriggerType.Drag, Drag);
                AddDragEvent(slot.DragTrigger, EventTriggerType.EndDrag, EndDrag);

                yield return slot;
            }
        }

        private static void AddDragEvent(EventTrigger trigger, EventTriggerType eventType, Action<PointerEventData> action)
        {
            var entry = new EventTrigger.Entry
            {
                eventID = eventType,
            };

            entry.callback.AddListener((eventData) =>
            {
                var pointer = (PointerEventData)eventData;
                var button = trigger.GetComponent<ButtonUI>();

                if (eventType != EventTriggerType.Scroll && button != null && button.IsConsumedPointer(pointer))
                {
                    return;
                }

                action(pointer);
            });

            trigger.triggers.Add(entry);
        }

        private class InventorySlot
        {
            public int Index { get; set; }

            public GameObject GameObject { get; set; }

            public RawImage Image { get; set; }

            public TextMeshProUGUI Mesh { get; set; }

            public HoverUI HoverUI { get; set; }

            public ButtonUI Button { get; set; }

            public EventTrigger DragTrigger { get; set; }

            public GameObject Preview { get; set; }

            public TextMeshProUGUI PreviewTitleMesh { get; set; }

            public TextMeshProUGUI PreviewDescriptionMesh { get; set; }

            public InventoryItemEnum Type { get; set; }

            public InventoryItemDto Item { get; set; }

            public ulong LootClientId { get; set; }
        }

    }
}
