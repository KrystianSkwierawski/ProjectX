using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Hideout;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Inventory;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Professions.Enums;
using Assets.Scripts.Areas.Professions.Models;
using Assets.Scripts.Areas.Quest.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Professions.UI
{
    public class CraftingUI : MonoSingleton<CraftingUI>
    {
        #region Prefab

        [SerializeField] private GameObject _inventorySlotPrefab;
        [SerializeField] private GameObject _textButtonPrefab;

        #endregion

        #region GameObject

        public GameObject CraftingCanvas { get; private set; }

        public GameObject Crafting { get; private set; }

        public GameObject Recipes { get; private set; }

        public GameObject RecipesContent { get; private set; }

        public GameObject Recipe { get; private set; }

        public GameObject Reward { get; private set; }

        public GameObject RewardText { get; private set; }

        public GameObject Requirements { get; private set; }

        public GameObject RequirementsText { get; private set; }

        #endregion

        #region Button

        public Button CraftButton { get; private set; }

        public Button ExitButton { get; private set; }

        #endregion

        public CraftingRecipeDto CurrentRecipe { get; private set; }

        public CraftingRecipeTypeEnum CurrentType { get; private set; }

        public System.Action BuildHideout { get; private set; }

        private TranslateUI _craftButtonTranslation;
        private HideoutBuildingDto _hideout;
        private bool _hideoutComplete;
        private readonly List<GameObject> _farmSlots = new List<GameObject>();

        private HideoutBuilding SelectedBuilding => CharacterHideout.Local?.SelectedBuilding;

        private FarmStateDto Resource => _hideout?.Farm ?? _hideout?.Resource;

        private int? BuildingLevel => Resource?.Level ?? _hideout?.Stash?.Level;

        private System.DateTimeOffset? UpgradeEndsAt => Resource?.UpgradeEndsAt ?? _hideout?.Stash?.UpgradeEndsAt;

        private bool UsesSeeds => _hideout?.Id == HideoutBuildingEnum.Farm || _hideout?.Id == HideoutBuildingEnum.Forestry;

        public bool IsFarmOpen => BuildHideout != null && UsesSeeds && Resource != null && Crafting.activeSelf
            && SelectedBuilding?.IsComplete == true;

        private bool CanUpgradeHideout => _hideout == null || !_hideout.BuildEndsAt.HasValue
            || (_hideout.UpgradeTime > 0 && !UpgradeEndsAt.HasValue && SelectedBuilding?.IsComplete == true);

        private ObjectPool<RecipesPoolObject> _recipesObjectPool;

        private IDictionary<InventoryItemEnum, RecipesPoolObject> _recipesPoolObjects = new Dictionary<InventoryItemEnum, RecipesPoolObject>();

        private ObjectPool<RecipePoolObject> _recipeObjectPool;

        private IDictionary<InventoryItemEnum, RecipePoolObject> _recipeObjects = new Dictionary<InventoryItemEnum, RecipePoolObject>();

        internal bool HasPendingHideoutCraft { get; set; }

        public bool HasAllRequirements => CurrentRecipe != null && (BuildHideout != null || !HasPendingHideoutCraft)
            && HasRequiredItems && HasRequiredLevel && CanUpgradeHideout;

        public bool HasRequiredItems => CurrentRecipe.Requirement.Items.All(x =>
        {
            var count = InventoryManager.Instance.Dto.Inventory.Items
                .Where(i => i.Type == x.Type)
                .Sum(i => i.Count);

            return count >= x.Count;
        });

        public bool HasRequiredLevel => BuildHideout != null || UserManager.Instance.GetLevelByRecipeType(CurrentType) >= CurrentRecipe.Requirement.Level;

        public void ShowHideout(HideoutBuildingDto definition, System.Action build)
        {
            InventoryUI.Instance.CancelDrag();
            Hide();
            ClearRecipes();
            ClearRecipe();
            CurrentType = CraftingRecipeTypeEnum.None;
            BuildHideout = build;
            _hideout = definition;
            _hideoutComplete = SelectedBuilding?.IsComplete == true;

            var built = definition.BuildEndsAt.HasValue;
            var requirement = (built ? definition.UpgradeRequirement : definition.Requirement)?.Items
                ?? System.Array.Empty<InventoryItemDto>();

            _craftButtonTranslation.SetKey(built ? TranslateKeyEnum.HideoutUpgrade : TranslateKeyEnum.HideoutBuild);
            CurrentRecipe = new CraftingRecipeDto
            {
                Requirement = new CraftingRecipeRequirementDto { Items = requirement, Level = 0 }
            };

            CharacterStash.Local?.Close();
            QuestUI.Instance.Hide();
            QuestJournalUI.Instance?.Hide();
            CharacterUI.Instance.Hide();
            MerchantUI.Instance.Hide();
            GearUI.Instance.Hide();

            var title = _recipesObjectPool.Get();
            title.Mesh.color = ColorUI.Green;
            ChatItemSource.Bind(title.GameObject.transform, InventoryItemEnum.None);
            _recipesPoolObjects.Add(InventoryItemEnum.None, title);

            RewardText.SetActive(true);
            var preview = _recipeObjectPool.Get();
            preview.GameObject.transform.SetParent(Reward.transform, false);
            preview.Image.texture = Resources.Load<Texture2D>("Icons/" + definition.Name) ?? GetHideoutIcon(definition);
            preview.Mesh.text = string.Empty;
            preview.Mesh.gameObject.SetActive(false);

            ConfigurePreview(preview);

            _recipeObjects.Add(InventoryItemEnum.None, preview);

            RequirementsText.SetActive(requirement.Length > 0);

            foreach (var item in requirement)
            {
                AddInventoryItem(item, Requirements.transform);
            }

            if (_hideoutComplete && Resource != null)
            {
                _recipeObjectPool.Release(preview);
                _recipeObjects.Remove(InventoryItemEnum.None);
                ShowResourceSlots(Resource);

                if (UsesSeeds)
                {
                    InventoryUI.Instance.Inventory.SetActive(true);
                }
            }

            Crafting.SetActive(true);
            CraftButton.gameObject.SetActive(!built || definition.UpgradeTime > 0);
            CraftButton.interactable = HasAllRequirements;

            RefreshHideoutLanguage();
        }

        private static Texture GetHideoutIcon(HideoutBuildingDto definition)
        {
            if (definition.Id == HideoutBuildingEnum.Stash)
            {
                return Resources.Load<Texture2D>("Icons/QuickAccessInventory");
            }

            var item = definition.Id switch
            {
                HideoutBuildingEnum.Alchemy => InventoryItemEnum.HealthPotion,
                HideoutBuildingEnum.Blacksmithing => InventoryItemEnum.CopperBar,
                HideoutBuildingEnum.Cooking => InventoryItemEnum.CookedFish,
                HideoutBuildingEnum.Forestry => InventoryItemEnum.OakWood,
                HideoutBuildingEnum.FishingPond => InventoryItemEnum.Fish,
                _ => definition.HarvestItem
            };

            return InventoryUI.Instance.Textures[item];
        }

        public int GetFarmSlotIndex(GameObject target)
        {
            if (!IsFarmOpen || target == null)
            {
                return -1;
            }

            return _farmSlots.FindIndex(x => target.transform == x.transform || target.transform.IsChildOf(x.transform));
        }

        public void DepositSeed(int inventorySlot, int targetSlot = -1)
        {
            if (!IsFarmOpen)
            {
                return;
            }

            var items = InventoryManager.Instance.Dto.Inventory.Items;

            if (inventorySlot < 0 || inventorySlot >= items.Count)
            {
                return;
            }

            var item = items[inventorySlot];

            if (!CharacterHideout.Local.SelectedBuilding.IsSeed(item.Type))
            {
                return;
            }

            if (targetSlot < 0)
            {
                targetSlot = System.Array.FindIndex(Resource.Slots, 0, Resource.Capacity,
                    x => x.Seeds.Count == 0 || x.Seeds.Type == item.Type && x.Seeds.Count + item.Count <= 1024);
            }

            if (targetSlot >= 0)
            {
                CharacterHideout.Local.Request(HideoutOperationEnum.Deposit, targetSlot, inventorySlot, item);
            }
        }

        private void ShowResourceSlots(FarmStateDto resource)
        {
            for (var i = 0; i < resource.Capacity; i++)
            {
                var index = i;
                var state = resource.Slots[i];
                var slot = Instantiate(_inventorySlotPrefab, Reward.transform);
                _farmSlots.Add(slot);
                var image = slot.transform.Find("Background").GetComponent<RawImage>();
                var count = slot.transform.Find("Text").GetComponent<TextMeshProUGUI>();
                var preview = slot.transform.Find("Preview").gameObject;
                var shownType = state.Seeds.Count > 0 ? state.Seeds.Type : state.Ready;

                ChatItemSource.Bind(slot.transform, shownType);

                image.texture = shownType == InventoryItemEnum.None ? null : InventoryUI.Instance.Textures[shownType];
                image.color = shownType == InventoryItemEnum.None ? ColorUI.Black : ColorUI.White;
                count.text = state.Seeds.Count > 0 ? state.Seeds.Count.ToString() : string.Empty;
                count.gameObject.SetActive(state.Seeds.Count > 0);
                count.rectTransform.SetParent(image.rectTransform, false);
                count.rectTransform.anchorMin = Vector2.zero;
                count.rectTransform.anchorMax = Vector2.one;
                count.rectTransform.offsetMin = new Vector2(2, 2);
                count.rectTransform.offsetMax = new Vector2(-2, -2);
                count.enableAutoSizing = true;
                count.fontSizeMin = 8;
                count.fontSizeMax = 18;
                count.textWrappingMode = TextWrappingModes.NoWrap;
                count.alignment = TextAlignmentOptions.BottomRight;
                count.raycastTarget = false;
                preview.SetActive(false);
                slot.GetComponent<HoverUI>().enabled = true;

                var key = slot.GetInstanceID().ToString();
                OnPointerEnterSubscription.Instance.Subscribe(key, _ => preview.SetActive(true));
                OnPointerExitSubscription.Instance.Subscribe(key, _ => preview.SetActive(false));

                if (!UsesSeeds)
                {
                    continue;
                }

                slot.GetComponent<ButtonUI>().OnRightClick.AddListener(() =>
                {
                    if (IsFarmOpen && state.Seeds.Count > 0)
                    {
                        CharacterHideout.Local.Request(HideoutOperationEnum.Withdraw, index);
                    }
                });

                InventoryUI.Instance.ConfigureItemDrag(slot, image, count,
                    () => state.Seeds.Count > 0 ? state.Seeds.Type : InventoryItemEnum.None,
                    data =>
                    {
                        if (InventoryUI.Instance.GetSlotIndex(data.pointerCurrentRaycast.gameObject) >= 0)
                        {
                            CharacterHideout.Local.Request(HideoutOperationEnum.Withdraw, index);
                        }
                    });
            }
        }

        private void ClearFarmSlots()
        {
            foreach (var slot in _farmSlots)
            {
                var key = slot.GetInstanceID().ToString();
                OnPointerEnterSubscription.Instance.Unsubscribe(key);
                OnPointerExitSubscription.Instance.Unsubscribe(key);
                slot.SetActive(false);
                slot.transform.SetParent(CraftingCanvas.transform, false);
                Destroy(slot);
            }

            _farmSlots.Clear();
            _hideout = null;

        }

        private void LateUpdate()
        {
            if (BuildHideout == null || !Crafting.activeSelf || SelectedBuilding == null)
            {
                return;
            }

            var next = SelectedBuilding.Definition;

            if (_hideoutComplete != SelectedBuilding.IsComplete || _hideout.BuildEndsAt != next.BuildEndsAt
                || Resource?.Revision != SelectedBuilding.ResourceState?.Revision
                || _hideout.Stash?.Revision != next.Stash?.Revision)
            {
                ShowHideout(next, BuildHideout);

                return;
            }

            CraftButton.interactable = HasAllRequirements;

            UpdateHideoutLabel();
        }

        private void UpdateHideoutLabel()
        {
            var now = SelectedBuilding?.CurrentTime;
            var deadline = _hideout.BuildEndsAt > now ? _hideout.BuildEndsAt : UpgradeEndsAt;
            var label = RewardText.GetComponent<TMP_Text>();

            if (deadline.HasValue && now.HasValue && deadline > now)
            {
                var remaining = System.Math.Ceiling((deadline.Value - now.Value).TotalSeconds);
                label.text = System.TimeSpan.FromSeconds(remaining).ToString(@"hh\:mm\:ss");
            }
            else if (!_hideout.BuildEndsAt.HasValue)
            {
                label.text = TranslateManager.Instance.GetByKey("HideoutBuildTime") + $": {_hideout.BuildTime}s";
            }
            else
            {
                label.text = UsesSeeds ? TranslateManager.Instance.GetByKey("HideoutSeeds")
                    : Resource != null ? $"{TranslateManager.Instance.GetByKey("HideoutResourceSlots")} {Resource.Capacity}"
                    : _hideout.Stash != null ? $"{TranslateManager.Instance.GetByKey("HideoutStashCapacity")} {_hideout.Stash.Capacity}"
                    : string.Empty;

                if (_hideout.UpgradeTime > 0)
                {
                    var upgrade = $"{TranslateManager.Instance.GetByKey("HideoutUpgrade")}: {_hideout.UpgradeTime}s";
                    label.text = string.IsNullOrEmpty(label.text) ? upgrade : $"{label.text} · {upgrade}";
                }
            }
        }

        private void Start()
        {
            CraftingCanvas = GameObject.Find("CraftingCanvas");
            Crafting = CraftingCanvas.transform.Find("Crafting").gameObject;
            Recipes = Crafting.transform.Find("Recipes").gameObject;
            RecipesContent = Recipes.transform.Find("Viewport/Content").gameObject;
            Recipe = Crafting.transform.Find("Recipe").gameObject;
            Reward = Recipe.transform.Find("Reward").gameObject;
            RewardText = Recipe.transform.Find("RewardText").gameObject;
            Requirements = Recipe.transform.Find("Requirements").gameObject;
            RequirementsText = Recipe.transform.Find("RequirementsText").gameObject;
            CraftButton = Crafting.transform.Find("CraftButton").GetComponent<Button>();
            _craftButtonTranslation = CraftButton.GetComponentInChildren<TranslateUI>(true);
            ExitButton = Crafting.transform.Find("ExitButton").GetComponent<Button>();

            _recipesObjectPool = new ObjectPool<RecipesPoolObject>(
                createFunc: () =>
                {
                    var obj = Instantiate(_textButtonPrefab, RecipesContent.transform);

                    return new RecipesPoolObject
                    {
                        GameObject = obj,
                        Mesh = obj.GetComponent<TextMeshProUGUI>(),
                        Button = obj.GetComponent<Button>()
                    };
                },
                actionOnGet: (RecipesPoolObject obj) =>
                {
                    obj.GameObject.SetActive(true);
                    obj.GameObject.transform.SetAsLastSibling();
                },
                actionOnRelease: (RecipesPoolObject obj) =>
                {
                    obj.GameObject.SetActive(false);
                    obj.Mesh.text = string.Empty;
                    obj.Mesh.color = ColorUI.White;
                    obj.Button.onClick.RemoveAllListeners();
                }
            );

            _recipeObjectPool = new ObjectPool<RecipePoolObject>(
                createFunc: () =>
                {
                    var obj = Instantiate(_inventorySlotPrefab);

                    var preview = obj.transform.Find("Preview").gameObject;
                    var count = obj.transform.Find("Text").GetComponent<TextMeshProUGUI>();
                    count.enableAutoSizing = true;
                    count.fontSizeMin = 8;
                    count.fontSizeMax = 18;
                    count.textWrappingMode = TextWrappingModes.NoWrap;
                    count.alignment = TextAlignmentOptions.BottomRight;

                    return new RecipePoolObject
                    {
                        GameObject = obj,
                        Image = obj.transform.Find("Background").GetComponent<RawImage>(),
                        Mesh = count,
                        HoverUI = obj.GetComponent<HoverUI>(),
                        Preview = preview,
                        PreviewTitleMesh = preview.transform.Find("Title").GetComponent<TextMeshProUGUI>(),
                        PreviewDescriptionMesh = preview.transform.Find("Description").GetComponent<TextMeshProUGUI>(),
                    };
                },
                actionOnGet: (RecipePoolObject obj) =>
                {
                    ItemRarityUI.Apply(obj.GameObject.transform, InventoryItemEnum.None);

                    obj.GameObject.SetActive(true);
                    obj.Image.color = ColorUI.White;
                    obj.Mesh.gameObject.SetActive(true);
                    obj.HoverUI.enabled = true;
                },
                actionOnRelease: (RecipePoolObject obj) =>
                {
                    obj.Item = null;
                    obj.GameObject.SetActive(false);
                    obj.Preview.SetActive(false);
                    obj.GameObject.transform.SetParent(CraftingCanvas.transform, false);

                    var key = obj.GameObject.GetInstanceID().ToString();
                    OnPointerEnterSubscription.Instance.Unsubscribe(key);
                    OnPointerExitSubscription.Instance.Unsubscribe(key);

                    obj.Mesh.gameObject.SetActive(false);
                    obj.Mesh.text = string.Empty;
                    obj.Image.color = ColorUI.Black;
                    obj.Image.texture = null;
                    obj.HoverUI.enabled = false;
                }
            );

            UserManager.Instance.LanguageChanged += RefreshStationLanguage;
        }

        protected override void OnDestroy()
        {
            UserManager.Instance.LanguageChanged -= RefreshStationLanguage;

            base.OnDestroy();
        }

        private void RefreshStationLanguage()
        {
            var user = UserManager.Instance;

            if (BuildHideout != null)
            {
                RefreshHideoutLanguage();

                Debug.Log($"[CraftingUI] Refreshed hideout panel. CharacterId: {user.SelectedCharacterId}, Language: {user.Language}, Building: {_hideout.Id}.", this);

                return;
            }

            if (CurrentType == CraftingRecipeTypeEnum.None)
            {
                return;
            }

            foreach (var recipeRow in _recipesPoolObjects)
            {
                recipeRow.Value.Mesh.text = ItemTitle(recipeRow.Key);
            }

            foreach (var preview in _recipeObjects.Values)
            {
                UpdateItemPreviewText(preview);
            }

            Debug.Log($"[CraftingUI] Refreshed station recipes. CharacterId: {user.SelectedCharacterId}, Language: {user.Language}, Type: {CurrentType}, Recipes: {_recipesPoolObjects.Count}.", this);
        }

        private void RefreshHideoutLanguage()
        {
            var translations = TranslateManager.Instance;
            var title = translations.GetByKey(_hideout.Name + "Title");
            var level = BuildingLevel;

            _recipesPoolObjects[InventoryItemEnum.None].Mesh.text = level.HasValue
                ? $"{title} · {translations.GetByKey("HideoutLevel")} {level.Value}"
                : title;

            foreach (var entry in _recipeObjects)
            {
                if (entry.Key == InventoryItemEnum.None)
                {
                    entry.Value.PreviewTitleMesh.text = title;
                    entry.Value.PreviewDescriptionMesh.text = translations.GetByKey(_hideout.Name + "Description");
                }
                else
                {
                    UpdateItemPreviewText(entry.Value);
                }
            }

            var resource = Resource;

            for (var i = 0; i < _farmSlots.Count; i++)
            {
                var state = resource.Slots[i];
                var shownType = state.Seeds.Count > 0 ? state.Seeds.Type : state.Ready;
                var titleKey = shownType != InventoryItemEnum.None ? shownType + "Title"
                    : UsesSeeds ? "HideoutSeeds" : _hideout.HarvestItem + "Title";
                var descriptionKey = UsesSeeds ? "HideoutSeedHint"
                    : state.Ready != InventoryItemEnum.None ? "HideoutResourceReady" : "HideoutResourceRegrowing";
                var preview = _farmSlots[i].transform.Find("Preview");

                preview.Find("Title").GetComponent<TextMeshProUGUI>().text = translations.GetByKey(titleKey);
                preview.Find("Description").GetComponent<TextMeshProUGUI>().text = translations.GetByKey(descriptionKey);
            }

            UpdateHideoutLabel();
        }

        public void Show(GetCraftingRecipesDto dto, CraftingRecipeTypeEnum type)
        {
            if (Crafting.activeSelf)
            {
                return;
            }

            if (TradeUI.Instance?.OpenAfterTrade(() => Show(dto, type)) == true)
            {
                return;
            }

            CharacterStash.Local?.Close();

            // FIXME: array
            QuestUI.Instance.Hide();
            QuestJournalUI.Instance?.Hide();
            CharacterUI.Instance.Hide();
            MerchantUI.Instance.Hide();
            GearUI.Instance.Hide();
            Crafting.SetActive(true);

            if (CurrentType == type)
            {
                return;
            }

            if (CurrentType != CraftingRecipeTypeEnum.None)
            {
                ClearRecipes();

                ClearRecipe();
            }

            CurrentType = type;

            AddRecipes(dto);
        }

        public void Hide()
        {
            if (BuildHideout != null)
            {
                ClearFarmSlots();
                BuildHideout = null;
                _craftButtonTranslation.SetKey(TranslateKeyEnum.Craft);
                CraftButton.gameObject.SetActive(true);
                ClearRecipes();
                ClearRecipe();
                CurrentRecipe = null;
                RewardText.GetComponent<TMP_Text>().text = TranslateManager.Instance.GetByKey("Reward");
            }

            if (Crafting.activeSelf)
            {
                Crafting.SetActive(false);
            }
        }

        public void UpdateRequirements(InventoryItemEnum? type = null)
        {
            // TODO: only if activeSelf?
            if (_recipeObjects.Count == 0)
            {
                return;
            }

            foreach (var recipeObject in _recipeObjects
                .Where(x => x.Value.GameObject.transform.parent == Requirements.transform)
                .Where(x => type.HasValue ? x.Key == type.Value : true))
            {
                var count = recipeObject.Key == InventoryItemEnum.Xp
                    ? UserManager.Instance.GetLevelByRecipeType(CurrentType)
                    : InventoryManager.Instance.Dto.Inventory.Items
                        .Where(x => x.Type == recipeObject.Key)
                        .Sum(x => x.Count);

                var required = recipeObject.Key == InventoryItemEnum.Xp 
                    ? CurrentRecipe.Requirement.Level
                    : CurrentRecipe.Requirement.Items
                        .Where(x => x.Type == recipeObject.Key)
                        .Sum(x => x.Count);

                recipeObject.Value.Mesh.text = $"{count}/{required}";
                recipeObject.Value.Mesh.color = count >= required ? ColorUI.Green: ColorUI.Red;
            }

            CraftButton.interactable = HasAllRequirements;
        }

        private void AddRecipes(GetCraftingRecipesDto dto)
        {
            foreach (var recipe in dto.CraftingRecipes)
            {
                var obj = _recipesObjectPool.Get();
                obj.Mesh.text = ItemTitle(recipe.Reward.Item.Type);
                ChatItemSource.Bind(obj.GameObject.transform, recipe.Reward.Item.Type);

                obj.Button.onClick.AddListener(() =>
                {
                    SetRecipe(recipe);
                });

                _recipesPoolObjects.Add(recipe.Reward.Item.Type, obj);
            }
        }

        private void SetRecipe(CraftingRecipeDto recipe)
        {
            if (CurrentRecipe == recipe)
            {
                return;
            }

            SetRecipesColor(recipe);

            ClearRecipe();

            CurrentRecipe = recipe;

            CraftButton.interactable = HasAllRequirements;

            SetReward(recipe);

            SetRequirements(recipe);
        }

        private void SetRecipesColor(CraftingRecipeDto recipe)
        {
            foreach (var recipeObject in _recipesPoolObjects)
            {
                recipeObject.Value.Mesh.color = recipeObject.Key == recipe.Reward.Item.Type ? ColorUI.Green : ColorUI.White;
            }
        }

        private void SetReward(CraftingRecipeDto recipe)
        {
            RewardText.SetActive(true);

            AddInventoryItem(recipe.Reward.Item, Reward.transform);
        }

        private void SetRequirements(CraftingRecipeDto recipe)
        {
            RequirementsText.SetActive(true);

            foreach (var item in recipe.Requirement.Items)
            {
                AddInventoryItem(item, Requirements.transform);
            }

            AddInventoryItem(new InventoryItemDto
            {
                Type = InventoryItemEnum.Xp,
                Count = recipe.Requirement.Level
            }, Requirements.transform);
        }

        private void AddInventoryItem(InventoryItemDto item, Transform parent)
        {
            var obj = _recipeObjectPool.Get();

            obj.GameObject.transform.SetParent(parent, false);
            obj.GameObject.transform.SetAsLastSibling();

            ItemRarityUI.Apply(obj.Image.transform.parent, item.Type);

            obj.Image.texture = InventoryUI.Instance.Textures[item.Type];

            obj.Item = item;
            UpdateItemPreviewText(obj);
            ConfigurePreview(obj);

            var count = item.Type == InventoryItemEnum.Xp
                ? UserManager.Instance.GetLevelByRecipeType(CurrentType)
                : InventoryManager.Instance.Dto.Inventory.Items
                    .Where(x => x.Type == item.Type)
                    .Sum(x => x.Count);

            obj.Mesh.text = parent == Requirements.transform
                ? $"{count}/{item.Count}"
                : item.Count.ToString();

            obj.Mesh.rectTransform.SetParent(obj.Image.rectTransform, false);
            obj.Mesh.rectTransform.anchorMin = Vector2.zero;
            obj.Mesh.rectTransform.anchorMax = Vector2.one;
            obj.Mesh.rectTransform.offsetMin = new Vector2(3, 3);
            obj.Mesh.rectTransform.offsetMax = new Vector2(-3, -3);
            obj.Mesh.enableAutoSizing = true;
            obj.Mesh.fontSizeMin = 6;
            obj.Mesh.fontSizeMax = 18;
            obj.Mesh.textWrappingMode = TextWrappingModes.NoWrap;
            obj.Mesh.alignment = TextAlignmentOptions.BottomRight;

            obj.Mesh.color = parent == Reward.transform
                ? ColorUI.White
                : count >= item.Count
                    ? ColorUI.Green
                    : ColorUI.Red;

            _recipeObjects.Add(item.Type, obj);
        }

        private static string ItemTitle(InventoryItemEnum type) => TranslateManager.Instance.GetByKey($"{type}Title");

        private static void UpdateItemPreviewText(RecipePoolObject obj)
        {
            obj.PreviewTitleMesh.text = ItemTitle(obj.Item.Type);
            obj.PreviewDescriptionMesh.text = InventoryUI.Instance.PrepareDescription(obj.Item);
        }

        private static void ConfigurePreview(RecipePoolObject obj)
        {
            obj.Preview.SetActive(false);
            obj.HoverUI.enabled = true;

            var key = obj.GameObject.GetInstanceID().ToString();
            OnPointerEnterSubscription.Instance.Unsubscribe(key);
            OnPointerExitSubscription.Instance.Unsubscribe(key);

            OnPointerEnterSubscription.Instance.Subscribe(key, (e) =>
            {
                obj.Preview.SetActive(true);
            });

            OnPointerExitSubscription.Instance.Subscribe(key, (e) =>
            {
                obj.Preview.SetActive(false);
            });

        }

        private void ClearRecipes()
        {
            foreach (var recipesObject in _recipesPoolObjects)
            {
                _recipesObjectPool.Release(recipesObject.Value);
            }

            _recipesPoolObjects.Clear();
        }

        private void ClearRecipe()
        {
            RewardText.SetActive(false);
            RequirementsText.SetActive(false);

            foreach (var recipeObject in _recipeObjects)
            {
                _recipeObjectPool.Release(recipeObject.Value);
            }

            _recipeObjects.Clear();
        }

        private class RecipesPoolObject
        {
            public GameObject GameObject { get; set; }

            public TextMeshProUGUI Mesh { get; set; }

            public Button Button { get; set; }
        }

        private class RecipePoolObject
        {
            public InventoryItemDto Item { get; set; }

            public GameObject GameObject { get; set; }

            public RawImage Image { get; set; }

            public TextMeshProUGUI Mesh { get; set; }

            public HoverUI HoverUI { get; set; }

            public GameObject Preview { get; set; }

            public TextMeshProUGUI PreviewTitleMesh { get; set; }

            public TextMeshProUGUI PreviewDescriptionMesh { get; set; }
        }
    }
}
