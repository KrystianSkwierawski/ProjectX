using System;
using System.Linq;
using System.Threading;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Character.Mono;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Hideout;
using Assets.Scripts.Areas.Inventory;
using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.Subscriptions;
using Assets.Scripts.Areas.Professions.Enums;
using Assets.Scripts.Areas.Professions.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Extensions;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.Mono;
using Cysharp.Threading.Tasks;
using StarterAssets;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Areas.Professions.Mono
{
    public class Crafting : NetworkBehaviour
    {
        private StarterAssetsInputs _input;
        private GameObject _crafting;
        private CancellationTokenSource _lifetime;
        private int _stationSelection;
        private bool _isOpeningStation;
        private bool _isHideoutCrafting;
        private bool _isSavingHideoutCraft;
        private int _hideoutCastId;
        private (int Id, CraftingRecipeEnum Recipe, HideoutBuilding Station, Vector3 Origin, double EndsAt)? _hideoutCast;

        private const float CraftingTime = 4f;
        private const float MovementTolerance = 0.15f;
        private Color _originalBarColor;
        private bool _isCrafting = false;
        private DuckActionEnum _presentationAction;
        private float _craftingTimer = 0f;
        private float _sfxTimer;
        private float _sfxTime;
        public const float StationDistance = 3f;

        public bool IsOpeningStation => _isOpeningStation;

        public override void OnNetworkSpawn()
        {
            _lifetime?.Dispose();
            _lifetime = new CancellationTokenSource();
        }

        public override void OnNetworkDespawn()
        {
            _lifetime?.Cancel();
            _hideoutCast = null;
            _isHideoutCrafting = false;
            _isSavingHideoutCraft = false;

            if (IsOwner)
            {
                if (CraftingUI.Instance != null)
                {
                    CraftingUI.Instance.HasPendingHideoutCraft = false;
                }

                Exit();
            }
        }

        public override void OnDestroy()
        {
            _lifetime?.Cancel();
            _lifetime?.Dispose();

            base.OnDestroy();
        }

        private void Start()
        {
            if (IsOwner)
            {
                _input = GetComponent<StarterAssetsInputs>();

                CraftingUI.Instance.ExitButton.onClick.AddListener(Exit);
                CraftingUI.Instance.CraftButton.onClick.AddListener(StartCrafting);
            }
        }

        private void Update()
        {
            if (IsSpawned && IsServer)
            {
                UpdateHideoutCast();
            }

            if (IsSpawned && IsOwner && !GetComponent<DungeonTravel>().IsTransitioning)
            {
                CheckHide();

                if (GetComponent<DungeonTravel>().CurrentInstanceId == 0)
                {
                    CheckCraftingClicked();
                }
                else
                {
                    CursorUI.Instance.ShowDefault();
                }

                CheckCrafting();

                CheckSfx();
            }
        }

        private void StartCrafting()
        {
            if (CraftingUI.Instance.BuildHideout != null)
            {
                CraftingUI.Instance.BuildHideout.Invoke();

                return;
            }

            if (_isCrafting || CraftingUI.Instance.HasPendingHideoutCraft || _crafting == null || CraftingUI.Instance.CurrentRecipe == null
                || GetComponent<DungeonTravel>().IsTransitioning)
            {
                return;
            }

            var inventoryRequest = new UpdateCharacterInventoryCommand
            {
                Add = new[] { CraftingUI.Instance.CurrentRecipe.Reward.Item },
                Remove = CraftingUI.Instance.CurrentRecipe.Requirement.Items
            };

            if (!InventoryManager.Instance.CanApply(inventoryRequest))
            {
                LogUI.Instance.ShowAsync(
                    TranslateManager.Instance.GetByKey(TranslateKeyEnum.InventoryFull),
                    color: ColorUI.Red)
                    .Forget();

                return;
            }

            _sfxTimer = CraftingUI.Instance.CurrentType switch
            {
                CraftingRecipeTypeEnum.Cooking => AudioManager.Instance.AudioClips[AudioTypeEnum.CookingPrepare].length,
                CraftingRecipeTypeEnum.Blacksmithing => AudioManager.Instance.AudioClips[AudioTypeEnum.Blacksmithing].length + 0.5f,
                CraftingRecipeTypeEnum.Alchemy => AudioManager.Instance.AudioClips[AudioTypeEnum.Alchemy].length,
                _ => 0f
            };

            _sfxTime = _sfxTimer;

            _originalBarColor = PlayerUI.Instance.CastProgressBar.color;
            _isCrafting = true;
            _isHideoutCrafting = _crafting.GetComponent<HideoutBuilding>() != null;

            _presentationAction = CraftingUI.Instance.CurrentType == CraftingRecipeTypeEnum.Cooking ? DuckActionEnum.Cooking
                : CraftingUI.Instance.CurrentType == CraftingRecipeTypeEnum.Alchemy ? DuckActionEnum.Alchemy : DuckActionEnum.Crafting;
            GetComponent<DuckActionPresentation>()?.RequestWork(_presentationAction, true, _crafting);
            _craftingTimer = 0f;
            PlayerUI.Instance.UpdateCastBar(_craftingTimer / CraftingTime);
            CraftingUI.Instance.CraftButton.interactable = false;

            if (_isHideoutCrafting)
            {
                CraftingUI.Instance.HasPendingHideoutCraft = true;
                BeginHideoutCraftServerRpc(CraftingUI.Instance.CurrentRecipe.Id, CraftingUI.Instance.CurrentType, ++_hideoutCastId);
            }
        }

        private void CheckCrafting()
        {
            if (!_isCrafting)
            {
                return;
            }

            if (_input.Move != Vector2.zero
                || _crafting == null
                || !CraftingUI.Instance.Crafting.activeSelf
                || _crafting.transform.IsFarToTarget(transform.gameObject, StationDistance))
            {
                InterruptCrafting();

                return;
            }

            _craftingTimer += Time.deltaTime;
            PlayerUI.Instance.UpdateCastBar(Mathf.Clamp01(_craftingTimer / CraftingTime));

            if (!_isHideoutCrafting && _craftingTimer >= CraftingTime)
            {
                StopCrafting();
                CraftServerRpc(CraftingUI.Instance.CurrentRecipe.Id, CraftingUI.Instance.CurrentType);
            }
        }

        private void StopCrafting()
        {
            _isCrafting = false;
            _isHideoutCrafting = false;
            GetComponent<DuckActionPresentation>()?.RequestWork(_presentationAction, false, null);
            _craftingTimer = 0f;
            PlayerUI.Instance.CastProgressBar.color = _originalBarColor;
            PlayerUI.Instance.HideCastBar();
            CraftingUI.Instance.CraftButton.interactable = CraftingUI.Instance.HasAllRequirements;
        }

        public void CancelForTravel()
        {
            Exit();
        }

        public void InterruptCrafting()
        {
            if (!_isCrafting)
            {
                return;
            }

            if (_isHideoutCrafting && IsSpawned)
            {
                CancelHideoutCraftServerRpc(_hideoutCastId);
            }

            StopCrafting();
        }

        [ServerRpc]
        private void CraftServerRpc(CraftingRecipeEnum id, CraftingRecipeTypeEnum type)
        {
            if (!IsSpawned || !CanCraftInWorld(type)
                || !UserManager.Instance.TryGetPlayerSessionId(OwnerClientId, out var playerSessionId))
            {
                Debug.LogWarning($"Crafting station rejected. ClientId: {OwnerClientId}, Type: {type}.");

                return;
            }

            CraftAsync(id, type, playerSessionId, _lifetime.Token).Forget();
        }

        private bool CanCraftInWorld(CraftingRecipeTypeEnum type) => !_isSavingHideoutCraft && type != CraftingRecipeTypeEnum.None
            && Enum.IsDefined(typeof(CraftingRecipeTypeEnum), type) && DungeonTravel.CanInteract(OwnerClientId)
            && DungeonTravel.GetInstanceId(OwnerClientId) == 0;

        [ServerRpc]
        private void BeginHideoutCraftServerRpc(CraftingRecipeEnum recipe, CraftingRecipeTypeEnum type, int castId)
        {
            if (_hideoutCast.HasValue || _isSavingHideoutCraft)
            {
                FinishHideoutCraftClientRpc(castId, false, false, OwnerClientId.ToClientRpcParams());

                return;
            }

            var travel = GetComponent<DungeonTravel>();
            var station = type == CraftingRecipeTypeEnum.None ? null
                : travel.CurrentRoom?.GetComponentsInChildren<HideoutBuilding>(true)
                    .Where(building => building.RecipeType == type)
                    .SingleOrDefault();

            if (!CanCraftInHideout(station)
                || !UserManager.Instance.TryGetPlayerSessionId(OwnerClientId, out _))
            {
                Debug.LogWarning($"Hideout crafting start rejected. ClientId: {OwnerClientId}, Type: {type}, Recipe: {recipe}.");
                FinishHideoutCraftClientRpc(castId, false, false, OwnerClientId.ToClientRpcParams());

                return;
            }

            _hideoutCast = (castId, recipe, station, transform.position, Time.timeAsDouble + CraftingTime);
            Debug.Log($"Hideout crafting started. ClientId: {OwnerClientId}, Instance: {station.InstanceId}, Recipe: {recipe}.");
        }

        [ServerRpc]
        private void CancelHideoutCraftServerRpc(int castId)
        {
            if (_hideoutCast?.Id == castId)
            {
                _hideoutCast = null;
                Debug.Log($"Hideout crafting cancelled by owner. ClientId: {OwnerClientId}.");
                FinishHideoutCraftClientRpc(castId, false, false, OwnerClientId.ToClientRpcParams());
            }
        }

        private void UpdateHideoutCast()
        {
            if (_hideoutCast is not { } cast)
            {
                return;
            }

            if (!CanCraftInHideout(cast.Station) || Vector3.Distance(cast.Origin, transform.position) > MovementTolerance
                || !UserManager.Instance.TryGetPlayerSessionId(OwnerClientId, out var playerSessionId))
            {
                _hideoutCast = null;
                Debug.Log($"Hideout crafting interrupted. ClientId: {OwnerClientId}, Recipe: {cast.Recipe}.");
                FinishHideoutCraftClientRpc(cast.Id, false, false, OwnerClientId.ToClientRpcParams());

                return;
            }

            if (Time.timeAsDouble < cast.EndsAt)
            {
                return;
            }

            _hideoutCast = null;
            _isSavingHideoutCraft = true;
            ResolveHideoutCraftAsync(cast.Id, cast.Recipe, cast.Station, playerSessionId, _lifetime.Token).Forget();
        }

        private async UniTask ResolveHideoutCraftAsync(int castId, CraftingRecipeEnum recipe, HideoutBuilding station,
            string playerSessionId, CancellationToken lifetime)
        {
            var applied = false;

            try
            {
                applied = await CraftAsync(recipe, station.RecipeType, playerSessionId, lifetime, station);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Hideout crafting failed. ClientId: {OwnerClientId}, Recipe: {recipe}, Error: {exception.GetType().Name}.");
            }
            finally
            {
                if (Alive(lifetime))
                {
                    _isSavingHideoutCraft = false;
                    Debug.Log($"Hideout crafting resolved. ClientId: {OwnerClientId}, Recipe: {recipe}, Applied: {applied}.");
                    FinishHideoutCraftClientRpc(castId, true, applied, OwnerClientId.ToClientRpcParams());
                }
            }
        }

        [ClientRpc]
        private void FinishHideoutCraftClientRpc(int castId, bool refreshInventory, bool applied, ClientRpcParams rpcParams = default)
        {
            var ui = CraftingUI.Instance;

            if (IsSpawned && ui != null && ui.HasPendingHideoutCraft && _hideoutCastId == castId)
            {
                FinishHideoutCraftAsync(castId, refreshInventory, applied, _lifetime.Token).Forget();
            }
        }

        private async UniTask FinishHideoutCraftAsync(int castId, bool refreshInventory, bool applied, CancellationToken lifetime)
        {
            if (refreshInventory)
            {
                await GetComponent<CharacterInventory>().ReloadInventoryAsync(playAddedItemSound: applied);
            }

            if (!Alive(lifetime) || _hideoutCastId != castId || CraftingUI.Instance == null)
            {
                return;
            }

            var ui = CraftingUI.Instance;
            ui.HasPendingHideoutCraft = false;

            if (_isHideoutCrafting)
            {
                StopCrafting();
            }
            else
            {
                ui.UpdateRequirements();
            }
        }

        private bool CanCraftInHideout(HideoutBuilding station)
        {
            var travel = GetComponent<DungeonTravel>();

            return station != null && station.IsComplete && station.InstanceId == travel.CurrentInstanceId
                && travel.CurrentSceneName == nameof(LocationEnum.HideoutScene) && travel.CurrentRoom != null
                && station.transform.IsChildOf(travel.CurrentRoom.transform)
                && Vector3.Distance(station.transform.position, transform.position) <= StationDistance
                && DungeonTravel.CanInteract(OwnerClientId) && !TradeServerState.IsInventoryReserved(OwnerClientId)
                && UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character) && character.Health > 0;
        }

        private bool Alive(CancellationToken token) => IsSpawned && _lifetime != null
            && _lifetime.Token == token && !token.IsCancellationRequested;

        private async UniTask<bool> CraftAsync(CraftingRecipeEnum id, CraftingRecipeTypeEnum type, string playerSessionId,
            CancellationToken lifetime, HideoutBuilding hideoutStation = null)
        {
            var isHideoutCraft = !ReferenceEquals(hideoutStation, null);
            var dto = await CraftingRecipeManager.Instance.GetAsync(type);

            if (!Alive(lifetime) || !(isHideoutCraft ? CanCraftInHideout(hideoutStation) : CanCraftInWorld(type)))
            {
                return false;
            }

            var recipe = dto.CraftingRecipes
                .Where(x => x.Id == id)
                .SingleOrDefault();

            var experienceType = type switch
            {
                CraftingRecipeTypeEnum.Cooking => ExperienceTypeEnum.Cooking,
                CraftingRecipeTypeEnum.Blacksmithing => ExperienceTypeEnum.Blacksmithing,
                CraftingRecipeTypeEnum.Alchemy => ExperienceTypeEnum.Alchemy,
                _ => ExperienceTypeEnum.None,
            };

            if (recipe == null || !UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character)
                || character.Health <= 0 || !character.Levels.TryGetValue(experienceType, out var level)
                || level < recipe.Requirement.Level)
            {
                Debug.LogWarning($"Crafting recipe rejected. ClientId: {OwnerClientId}, Type: {type}, Recipe: {id}.");

                return false;
            }

            var clientId = OwnerClientId;
            var player = GetComponent<Player>();

            var update = new UpdateInventorySubscriptionEvent
            {
                Request = new UpdateCharacterInventoryCommand
                {
                    Add = new InventoryItemDto[] { recipe.Reward.Item },
                    Remove = recipe.Requirement.Items
                },
                PlayerSessionId = playerSessionId,
                OnPersistedAsync = async operationToken =>
                {
                    if (experienceType != ExperienceTypeEnum.None)
                    {
                        var result = await UnityWebRequestHelper.ExecutePostAsync<AddCharacterExperienceDto>("CharacterExperiences", new AddCharacterExperienceCommand
                        {
                            Amount = recipe.Reward.Experience,
                            type = experienceType,
                        }, playerSessionId, cancellationToken: operationToken);

                        Debug.Log($"Crafting experience persisted. ClientId: {clientId}, Recipe: {id}, Type: {experienceType}, Amount: {recipe.Reward.Experience}, Level: {result.Level}.");

                        if (Alive(lifetime) && player != null && player.IsSpawned)
                        {
                            player.ApplyPersistedExperienceLevel(experienceType, result.Level);
                        }
                    }
                }
            };

            return await GetComponent<CharacterInventory>().ProcessInventoryUpdateAsync(update, refreshOwner: !isHideoutCraft);
        }

        private void CheckHide()
        {
            var leftCraftingStation = _crafting != null
                && _crafting.transform.IsFarToTarget(transform.gameObject, StationDistance);

            if (leftCraftingStation)
            {
                Exit();
            }
        }

        private void CheckCraftingClicked()
        {
            var mouse = Mouse.current;

            if (mouse == null || Camera.main == null)
            {
                return;
            }

            var ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());

            var hover = Physics.Raycast(ray, out RaycastHit hit) && hit.transform.CompareTag("Crafting")
                && hit.transform.GetComponentInParent<HideoutBuilding>() == null;

            if (!hover)
            {
                CursorUI.Instance.ShowDefault();

                return;
            }

            if (hit.transform.IsFarToTarget(transform.gameObject, StationDistance))
            {
                CursorUI.Instance.ShowDefault();

                return;
            }

            CursorUI.Instance.ShowPointer();

            if (GameplayShortcuts.WasWorldInteractionPressed())
            {
                _crafting = hit.transform.gameObject;

                var type = hit.transform.gameObject.name switch
                {
                    "CookingCrafting" => CraftingRecipeTypeEnum.Cooking,
                    "BlacksmithingCrafting" => CraftingRecipeTypeEnum.Blacksmithing,
                    "AlchemyCrafting" => CraftingRecipeTypeEnum.Alchemy,
                    _ => CraftingRecipeTypeEnum.None
                };

                ShowCrafting(type, ++_stationSelection, _lifetime.Token).Forget();
            }
        }

        public void OpenHideoutStation(HideoutBuilding building)
        {
            _crafting = building.gameObject;
            ShowCrafting(building.RecipeType, ++_stationSelection, _lifetime.Token).Forget();
        }

        private async UniTask ShowCrafting(CraftingRecipeTypeEnum type, int selection, CancellationToken lifetime)
        {
            if (type == CraftingRecipeTypeEnum.None)
            {
                return;
            }

            _isOpeningStation = true;

            try
            {
                var dto = await CraftingRecipeManager.Instance.GetAsync(type);

                if (!Alive(lifetime) || selection != _stationSelection || GetComponent<DungeonTravel>().IsTransitioning
                    || _crafting == null || _crafting.transform.IsFarToTarget(transform.gameObject, StationDistance))
                {
                    return;
                }

                CraftingUI.Instance.Show(dto, type);
            }
            finally
            {
                if (selection == _stationSelection)
                {
                    _isOpeningStation = false;
                }
            }
        }

        private void CheckSfx()
        {
            if (!_isCrafting)
            {
                return;
            }

            _sfxTimer += Time.deltaTime;

            if (_sfxTimer >= _sfxTime)
            {
                var audioType = CraftingUI.Instance.CurrentType switch
                {
                    CraftingRecipeTypeEnum.Cooking => AudioTypeEnum.CookingPrepare,
                    CraftingRecipeTypeEnum.Blacksmithing => AudioTypeEnum.Blacksmithing,
                    CraftingRecipeTypeEnum.Alchemy => AudioTypeEnum.Alchemy,
                    _ => AudioTypeEnum.None
                };

                if (audioType != AudioTypeEnum.None)
                {
                    AudioManager.Instance.TryPlayOneShot(audioType, 0.5f);
                }

                _sfxTimer = 0f;
            }
        }

        public void Exit()
        {
            InterruptCrafting();
            CraftingUI.Instance?.Hide();
            _crafting = null;
            _isOpeningStation = false;
            _stationSelection++;
        }
    }
}
