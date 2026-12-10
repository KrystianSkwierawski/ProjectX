using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.Subscriptions;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Professions.UI;
using Assets.Scripts.Areas.Quest.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.UI;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Character.UI
{
    public class GearUI : MonoSingleton<GearUI>
    {
        #region GameObject

        public GameObject GearCanvas { get; private set; }

        public GameObject Gear { get; private set; }

        public GameObject LeftPanel { get; private set; }

        public GearSlot Helmet { get; private set; }

        public GearSlot Chest { get; private set; }

        public GearSlot Boots { get; private set; }

        public GearSlot Weapon { get; private set; }

        public GearSlot Ammo { get; private set; }

        public GearSlot FishingTool { get; private set; }

        public GearSlot HerbalismTool { get; private set; }

        public GearSlot LumberjackTool { get; private set; }

        public GearSlot MiningTool { get; private set; }

        public GameObject RightPanel { get; private set; }

        #endregion

        public void Start()
        {
            GearCanvas = GameObject.Find("GearCanvas");
            Gear = GearCanvas.transform.Find("Gear").gameObject;
            Gear.transform.Find("Close").GetComponent<Button>().onClick.AddListener(Hide);
            LeftPanel = Gear.transform.Find("LeftPanel").gameObject;
            Helmet = GetGearSlot(nameof(Helmet));
            Chest = GetGearSlot(nameof(Chest));
            Boots = GetGearSlot(nameof(Boots));
            Weapon = GetGearSlot(nameof(Weapon));
            Ammo = GetGearSlot(nameof(Ammo));
            ConfigureAmmoCount(Ammo.Mesh);
            RightPanel = Gear.transform.Find("RightPanel").gameObject;
            var toolPanel = Gear.transform.Find("ToolPanel");
            FishingTool = GetGearSlot(nameof(FishingTool), toolPanel);
            HerbalismTool = GetGearSlot(nameof(HerbalismTool), toolPanel);
            LumberjackTool = GetGearSlot(nameof(LumberjackTool), toolPanel);
            MiningTool = GetGearSlot(nameof(MiningTool), toolPanel);

            UserManager.Instance.LanguageChanged += RefreshLocalizedContent;
        }

        private static void ConfigureAmmoCount(TMP_Text count)
        {
            count.transform.SetParent(count.transform.parent.Find("Background"), false);
            var rect = count.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;

            count.raycastTarget = false;
            count.enableAutoSizing = true;
            count.fontSizeMin = 10;
            count.fontSizeMax = 22;
            count.alignment = TextAlignmentOptions.BottomRight;
            count.textWrappingMode = TextWrappingModes.NoWrap;
            count.margin = Vector4.zero;
        }

        public void Show()
        {
            if (Gear.activeSelf)
            {
                return;
            }

            if (TradeUI.Instance?.OpenAfterTrade(Show) == true)
            {
                return;
            }

            CharacterStash.Local?.Close();

            // FIXME: array
            CraftingUI.Instance.Hide();
            QuestUI.Instance.Hide();
            QuestJournalUI.Instance?.Hide();
            MerchantUI.Instance.Hide();
            CharacterUI.Instance.Hide();
            Gear.SetActive(true);

            UpdateLeftPanel();

            UpdateRightPanel();
        }

        public void UpdateLeftPanel()
        {
            var character = UserManager.Instance.Characters[NetworkManager.Singleton.LocalClientId];

            Wear(Helmet, new InventoryItemDto
            {
                Type = character.HelmetType,
                Count = 1
            });

            Wear(Chest, new InventoryItemDto
            {
                Type = character.ChestType,
                Count = 1
            });

            Wear(Boots, new InventoryItemDto
            {
                Type = character.BootsType,
                Count = 1
            });

            Wear(Weapon, new InventoryItemDto
            {
                Type = character.WeaponType,
                Count = 1
            });

            Wear(FishingTool, new InventoryItemDto { Type = character.FishingToolType, Count = 1 });
            Wear(HerbalismTool, new InventoryItemDto { Type = character.HerbalismToolType, Count = 1 });
            Wear(LumberjackTool, new InventoryItemDto { Type = character.LumberjackToolType, Count = 1 });
            Wear(MiningTool, new InventoryItemDto { Type = character.MiningToolType, Count = 1 });

            Wear(Ammo, new InventoryItemDto
            {
                Type = character.AmmoType,
                Count = UserManager.Instance.Characters[NetworkManager.Singleton.LocalClientId].AmmoCount
            });
        }

        public void Wear(GearSlot slot, InventoryItemDto item)
        {
            slot.Button.OnRightClick.RemoveAllListeners();

            slot.Item = new InventoryItemDto
            {
                Type = item.Type,
                Count = item.Count,
            };

            ChatItemSource.Bind(slot.GameObject.transform, item.Type);
            ItemRarityUI.Apply(slot.Image.transform.parent, item.Type);

            slot.Image.texture = InventoryUI.Instance.Textures[item.Type];

            if (item.Type == InventoryItemEnum.None || item.Type == InventoryItemEnum.HelmetTemplate || item.Type == InventoryItemEnum.ChestTemplate || item.Type == InventoryItemEnum.BootsTemplate || item.Type == InventoryItemEnum.WeaponTemplate || item.Type == InventoryItemEnum.AmmoTemplate || item.Type == InventoryItemEnum.FishingToolTemplate || item.Type == InventoryItemEnum.HerbalismToolTemplate || item.Type == InventoryItemEnum.LumberjackToolTemplate || item.Type == InventoryItemEnum.MiningToolTemplate)
            {
                slot.Button.interactable = false;
                slot.HoverUI.enabled = false;
                slot.DragTrigger.enabled = false;
                slot.Preview.SetActive(false);
                slot.Mesh.text = "0";
                slot.Mesh.enabled = false;

                return;
            }

            UpdatePreviewText(slot);

            if (item.Type.IsAmmo())
            {
                slot.Mesh.text = item.Count.ToString();
                slot.Mesh.enabled = true;
            }
           
            slot.Button.interactable = true;
            slot.HoverUI.enabled = true;
            slot.DragTrigger.enabled = true;

            slot.Button.OnRightClick.AddListener(() =>
            {
                UseItemSubscribtion.Instance.Invoke(UserManager.Instance.OwnerClientId.ToString(), new UseItemSubscribtionEvent
                {
                    Item = item,
                    From = UsableItemFromEnum.Gear,
                });
            });
        }

        private void RefreshLocalizedContent()
        {
            if (!Gear.activeInHierarchy)
            {
                return;
            }

            var slots = new[] { Helmet, Chest, Boots, Weapon, Ammo, FishingTool, HerbalismTool, LumberjackTool, MiningTool };

            foreach (var slot in slots)
            {
                if (slot.HasItem)
                {
                    UpdatePreviewText(slot);
                }
            }

            UpdateRightPanel();
        }

        private static void UpdatePreviewText(GearSlot slot)
        {
            var item = slot.Item;

            slot.PreviewTitleMesh.text = TranslateManager.Instance.GetByKey($"{item.Type}Title");
            slot.PreviewDescriptionMesh.text = InventoryUI.Instance.PrepareDescription(item);
        }

        public void UpdateRightPanel()
        {
            if (Gear.activeSelf)
            {
                var character = UserManager.Instance.Characters[NetworkManager.Singleton.LocalClientId];

                RightPanel.GetComponent<TextMeshProUGUI>().text = string.Format(
                    TranslateManager.Instance.GetByKey(TranslateKeyEnum.GearRightPanelDescription),
                    character.MaxHealth,
                    character.EffectiveStrength,
                    character.Dexterity,
                    character.EffectiveSpeed,
                    character.Intellect,
                    character.Armor,
                    character.EffectiveFishing,
                    character.EffectiveHerbalism,
                    character.EffectiveLumberjack,
                    character.EffectiveMining
                );
            }
        }

        public GearSlot GetSlot(ButtonUI button)
        {
            if (button == null)
            {
                return null;
            }

            if (Helmet?.Button == button)
            {
                return Helmet;
            }

            if (Chest?.Button == button)
            {
                return Chest;
            }

            if (Boots?.Button == button)
            {
                return Boots;
            }

            if (Weapon?.Button == button)
            {
                return Weapon;
            }

            if (Ammo?.Button == button) return Ammo;
            if (FishingTool?.Button == button) return FishingTool;
            if (HerbalismTool?.Button == button) return HerbalismTool;
            if (LumberjackTool?.Button == button) return LumberjackTool;

            return MiningTool?.Button == button ? MiningTool : null;
        }

        public void HidePreviews()
        {
            Helmet?.Preview.SetActive(false);
            Chest?.Preview.SetActive(false);
            Boots?.Preview.SetActive(false);
            Weapon?.Preview.SetActive(false);
            Ammo?.Preview.SetActive(false);
            FishingTool?.Preview.SetActive(false);
            HerbalismTool?.Preview.SetActive(false);
            LumberjackTool?.Preview.SetActive(false);
            MiningTool?.Preview.SetActive(false);
        }

        private GearSlot GetGearSlot(string name, Transform panel = null)
        {
            var obj = (panel != null ? panel : LeftPanel.transform).Find(name).gameObject;

            var preview = obj.transform.Find("Preview").gameObject;

            var slot = new GearSlot
            {
                TemplateType = name switch
                {
                    nameof(Helmet) => InventoryItemEnum.HelmetTemplate,
                    nameof(Chest) => InventoryItemEnum.ChestTemplate,
                    nameof(Boots) => InventoryItemEnum.BootsTemplate,
                    nameof(Weapon) => InventoryItemEnum.WeaponTemplate,
                    nameof(Ammo) => InventoryItemEnum.AmmoTemplate,
                    nameof(FishingTool) => InventoryItemEnum.FishingToolTemplate,
                    nameof(HerbalismTool) => InventoryItemEnum.HerbalismToolTemplate,
                    nameof(LumberjackTool) => InventoryItemEnum.LumberjackToolTemplate,
                    nameof(MiningTool) => InventoryItemEnum.MiningToolTemplate,
                    _ => InventoryItemEnum.None,
                },
                GameObject = obj,
                Image = obj.transform.Find("Background").GetComponent<RawImage>(),
                Mesh = obj.transform.Find("Text").GetComponent<TextMeshProUGUI>(),
                HoverUI = obj.GetComponent<HoverUI>(),
                Button = obj.GetComponent<ButtonUI>(),
                Preview = preview,
                PreviewTitleMesh = preview.transform.Find("Title").GetComponent<TextMeshProUGUI>(),
                PreviewDescriptionMesh = preview.transform.Find("Description").GetComponent<TextMeshProUGUI>(),
            };

            var key = slot.GameObject.GetInstanceID().ToString();

            OnPointerEnterSubscription.Instance.Subscribe(key, (e) =>
            {
                if (!InventoryUI.Instance.IsDragging && slot.HasItem)
                {
                    slot.Preview.SetActive(true);
                }
            });

            OnPointerExitSubscription.Instance.Subscribe(key, (e) =>
            {
                slot.Preview.SetActive(false);
            });

            InventoryUI.Instance.ConfigureGearDrag(slot);

            return slot;
        }

        public void Hide()
        {
            if (Gear.activeSelf)
            {
                InventoryUI.Instance.CancelDrag();

                Gear.SetActive(false);
            }
        }

        public void Toggle()
        {
            if (Gear.activeSelf)
            {
                Hide();

                return;
            }

            Show();
        }

        protected override void OnDestroy()
        {
            UserManager.Instance.LanguageChanged -= RefreshLocalizedContent;

            base.OnDestroy();
        }
    }

    public class GearSlot
    {
        public InventoryItemEnum TemplateType { get; set; }

        public InventoryItemDto Item { get; set; }

        public GameObject GameObject { get; set; }

        public RawImage Image { get; set; }

        public TextMeshProUGUI Mesh { get; set; }

        public ButtonUI Button { get; set; }

        public HoverUI HoverUI { get; set; }

        public EventTrigger DragTrigger { get; set; }

        public GameObject Preview { get; set; }

        public TextMeshProUGUI PreviewTitleMesh { get; set; }

        public TextMeshProUGUI PreviewDescriptionMesh { get; set; }

        public bool HasItem => Item != null
            && Item.Type != InventoryItemEnum.None
            && Item.Type != InventoryItemEnum.HelmetTemplate
            && Item.Type != InventoryItemEnum.ChestTemplate
            && Item.Type != InventoryItemEnum.BootsTemplate
            && Item.Type != InventoryItemEnum.WeaponTemplate
            && Item.Type != InventoryItemEnum.AmmoTemplate
            && Item.Type != InventoryItemEnum.FishingToolTemplate
            && Item.Type != InventoryItemEnum.HerbalismToolTemplate
            && Item.Type != InventoryItemEnum.LumberjackToolTemplate
            && Item.Type != InventoryItemEnum.MiningToolTemplate;
    }
}
