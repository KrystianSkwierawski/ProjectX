using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Professions.Enums;
using Assets.Scripts.Areas.Professions.Mono;
using Assets.Scripts.Areas.Professions.UI;
using Assets.Scripts.Areas.Quest.Mono;
using Assets.Scripts.Areas.Shared.Extensions;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.Mono;
using Cysharp.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Areas.Hideout
{
    public sealed class CharacterHideout : NetworkBehaviour
    {
        private CancellationTokenSource _lifetime;
        private HideoutBuilding _clientBuilding;
        private HideoutBuilding[] _clientBuildings = Array.Empty<HideoutBuilding>();
        private bool _busy;
        private float _nextRequest;

        public static CharacterHideout Local { get; private set; }

        public HideoutBuilding SelectedBuilding => _clientBuilding;

        public override void OnNetworkSpawn()
        {
            _lifetime?.Dispose();
            _lifetime = new CancellationTokenSource();
            _busy = false;
            _nextRequest = 0f;

            if (IsOwner)
            {
                Local = this;
            }
        }

        public async UniTask LoadRoomAsync(LocationEnvironment room, int instanceId, CancellationToken travelToken)
        {
            var lifetime = _lifetime.Token;
            var quests = GetComponent<CharacterQuests>();
            using var mutation = TradeServerState.TrackInventoryMutation(OwnerClientId);
            var operationToken = TradeCommitCoordinator.GetServerLifetimeCancellationToken();

            await quests.WaitForInventoryQuestMutationAsync(operationToken);

            HideoutDto result;

            try
            {
                if (!Alive(lifetime) || travelToken.IsCancellationRequested)
                {
                    return;
                }

                result = await UnityWebRequestHelper.ExecutePostAsync<HideoutDto>("Hideouts",
                    new { Building = HideoutBuildingEnum.None }, UserManager.Instance.GetPlayerSessionId(OwnerClientId), cancellationToken: operationToken);
            }
            finally
            {
                quests.ReleaseInventoryQuestMutation();
            }

            if (!Alive(lifetime) || travelToken.IsCancellationRequested || room == null)
            {
                return;
            }

            foreach (var building in room.GetComponentsInChildren<HideoutBuilding>(true))
            {
                building.Bind(this, instanceId);

                var definition = result.Buildings
                    .Where(x => x.Id == building.BuildingId)
                    .Single();

                building.Apply(definition, result.CurrentTime, true);
            }

            Debug.Log($"Hideout restored. CharacterId: {result.CharacterInventory.CharacterId}, Buildings: {result.Buildings.Length}.");
        }

        public void RestoreRoom(string json, int instanceId, double elapsedSeconds)
        {
            var result = JsonSerializer.Deserialize<HideoutDto>(json);
            RestoreClientRoom(result, instanceId, elapsedSeconds);
        }

        private void RestoreClientRoom(HideoutDto result, int instanceId, double elapsedSeconds)
        {
            var scene = SceneManager.GetSceneByName(nameof(LocationEnum.HideoutScene));
            _clientBuildings = scene.GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<HideoutBuilding>(true))
                .ToArray();

            foreach (var building in _clientBuildings)
            {
                building.Bind(this, instanceId);

                var definition = result.Buildings
                    .Where(x => x.Id == building.BuildingId)
                    .Single();

                building.Apply(definition, result.CurrentTime.AddSeconds(elapsedSeconds), false);
            }

            Debug.Log($"Hideout client projection updated. Buildings: {_clientBuildings.Length}.");
        }

        private void Update()
        {
            if (!IsOwner || !IsSpawned)
            {
                return;
            }

            var travel = GetComponent<DungeonTravel>();
            var available = _clientBuilding != null && _clientBuilding.CanManage
                && _clientBuilding.IsInRange(transform) && !travel.IsTransitioning;

            var craftingUi = CraftingUI.Instance;

            if (craftingUi == null || craftingUi.Crafting == null)
            {
                return;
            }

            if (craftingUi.BuildHideout != null && (!available || Keyboard.current?.escapeKey.wasPressedThisFrame == true))
            {
                craftingUi.Hide();
            }

            var mouse = Mouse.current;

            HideoutBuilding hoveredBuilding = null;

            if (!travel.IsTransitioning && mouse != null && Camera.main != null && !InputFocusUI.IsAnyInputFocused
                && !(EventSystem.current?.IsPointerOverGameObject() ?? false)
                && Physics.Raycast(Camera.main.ScreenPointToRay(mouse.position.ReadValue()), out var hit))
            {
                var stashStation = hit.collider.GetComponentInParent<StashStation>();

                if (stashStation == null || !stashStation.IsAvailable)
                {
                    hoveredBuilding = hit.collider.GetComponentInParent<HideoutBuilding>();
                }
            }

            var hover = hoveredBuilding != null && _clientBuildings.Contains(hoveredBuilding)
                && hoveredBuilding.CanManage && hoveredBuilding.IsInRange(transform)
                && (!hoveredBuilding.IsComplete || hoveredBuilding.RecipeType == CraftingRecipeTypeEnum.None
                    || Vector3.Distance(hoveredBuilding.transform.position, transform.position) <= Crafting.StationDistance);

            if (!hover)
            {
                CursorUI.Instance.ShowDefault();

                return;
            }

            CursorUI.Instance.ShowPointer();

            if (mouse.rightButton.wasPressedThisFrame)
            {
                _clientBuilding = hoveredBuilding;
                var crafting = GetComponent<Crafting>();
                crafting.CancelForTravel();

                if (hoveredBuilding.IsComplete && hoveredBuilding.RecipeType != CraftingRecipeTypeEnum.None)
                {
                    crafting.OpenHideoutStation(hoveredBuilding);

                    return;
                }

                ShowPanel();
                Request(HideoutOperationEnum.Read);
            }
        }

        private void ShowPanel()
        {
            var building = _clientBuilding;

            CraftingUI.Instance.ShowHideout(building.Definition, () =>
                Request(building.CanBuild ? HideoutOperationEnum.Build : HideoutOperationEnum.Upgrade));
        }

        public void Request(HideoutOperationEnum operation, int slot = -1, int inventorySlot = -1, InventoryItemDto item = null)
        {
            if (_clientBuilding == null || !IsSpawned
                || !GetComponent<DungeonTravel>().IsViewingHideout(_clientBuilding.InstanceId))
            {
                return;
            }

            AccessServerRpc(_clientBuilding.BuildingId, operation, slot, inventorySlot,
                item?.Type ?? InventoryItemEnum.None, item?.Count ?? 0,
                _clientBuilding.ResourceState?.Revision ?? _clientBuilding.Definition.Stash?.Revision ?? 0);
        }

        public void Refresh(HideoutBuilding building)
        {
            if (_busy || !IsSpawned || TradeServerState.IsInventoryReserved(OwnerClientId) || !UserManager.Instance.TryGetPlayerSessionId(OwnerClientId, out var session))
            {
                return;
            }

            _busy = true;
            AccessAsync(building.BuildingId, building, building.InstanceId, session,
                _lifetime.Token, HideoutOperationEnum.Read).Forget();
        }

        public bool TryHarvest(GameObject crop)
        {
            var travel = GetComponent<DungeonTravel>();
            var building = travel.CurrentRoom?.GetComponentsInChildren<HideoutBuilding>(true)
                .Where(x => x.FindCrop(crop) >= 0)
                .SingleOrDefault();

            if (building == null)
            {
                return false;
            }

            if (building.IsComplete && building.ResourceState != null
                && Vector3.Distance(transform.position, crop.transform.position) <= 2f)
            {
                Access(building.BuildingId, HideoutOperationEnum.Harvest, building.FindCrop(crop), -1,
                    InventoryItemEnum.None, 0, building.ResourceState.Revision);
            }

            return true;
        }

        [ServerRpc]
        private void AccessServerRpc(HideoutBuildingEnum buildingId, HideoutOperationEnum operation, int slot,
            int inventorySlot, InventoryItemEnum item, int count, long revision)
        {
            if (operation == HideoutOperationEnum.Harvest || !Enum.IsDefined(typeof(HideoutOperationEnum), operation))
            {
                Debug.LogWarning($"Hideout RPC operation rejected. ClientId: {OwnerClientId}, Operation: {operation}.");
                return;
            }

            Access(buildingId, operation, slot, inventorySlot, item, count, revision);
        }

        private void Access(HideoutBuildingEnum buildingId, HideoutOperationEnum operation, int slot,
            int inventorySlot, InventoryItemEnum item, int count, long revision)
        {
            var travel = GetComponent<DungeonTravel>();
            var building = travel.CurrentRoom?.GetComponentsInChildren<HideoutBuilding>(true)
                .Where(x => x.BuildingId == buildingId)
                .SingleOrDefault();
            var allowed = !_busy && (operation == HideoutOperationEnum.Read || Time.unscaledTime >= _nextRequest) && building != null
                && travel.CurrentSceneName == nameof(LocationEnum.HideoutScene)
                && building.InstanceId == travel.CurrentInstanceId
                && DungeonTravel.CanInteract(OwnerClientId)
                && UserManager.Instance.TryGetPlayerSessionId(OwnerClientId, out _)
                && UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character) && character.Health > 0
                && !TradeServerState.IsInventoryReserved(OwnerClientId)
                && building.CanManage && (operation == HideoutOperationEnum.Harvest || building.IsInRange(transform));

            if (!allowed)
            {
                Debug.LogWarning($"Hideout request rejected. ClientId: {OwnerClientId}, Building: {buildingId}, Busy: {_busy}.");
                ResultClientRpc(string.Empty, DungeonTravel.GetInstanceId(OwnerClientId), false, OwnerClientId.ToClientRpcParams());

                return;
            }

            _busy = true;
            if (operation != HideoutOperationEnum.Read)
            {
                _nextRequest = Time.unscaledTime + 0.25f;
            }

            AccessAsync(buildingId, building, DungeonTravel.GetInstanceId(OwnerClientId),
                UserManager.Instance.GetPlayerSessionId(OwnerClientId), _lifetime.Token,
                operation, slot, inventorySlot, item, count, revision).Forget();
        }

        private async UniTask AccessAsync(HideoutBuildingEnum buildingId, HideoutBuilding building, int instanceId, string session, CancellationToken lifetime,
            HideoutOperationEnum operation, int slot = -1, int inventorySlot = -1,
            InventoryItemEnum item = InventoryItemEnum.None, int count = 0, long revision = 0)
        {
            using var mutation = TradeServerState.TrackInventoryMutation(OwnerClientId);
            var operationToken = TradeCommitCoordinator.GetServerLifetimeCancellationToken();
            var quests = GetComponent<CharacterQuests>();
            var respawnInterval = building.Interval(slot, item);
            var room = building.GetComponentInParent<LocationEnvironment>();

            try
            {
                await quests.WaitForInventoryQuestMutationAsync(operationToken);

                HideoutDto result;

                try
                {
                    result = await UnityWebRequestHelper.ExecutePostAsync<HideoutDto>("Hideouts",
                        new
                        {
                            Building = buildingId, Operation = operation, Slot = slot,
                            InventorySlot = inventorySlot, Item = item, Count = count, Revision = revision,
                            RespawnInterval = respawnInterval,
                            HarvestExperience = operation == HideoutOperationEnum.Harvest ? 50 : 0
                        }, session,
                        cancellationToken: operationToken);
                }
                finally
                {
                    quests.ReleaseInventoryQuestMutation();
                }

                Debug.Log($"Hideout request completed. ClientId: {OwnerClientId}, Building: {buildingId}, Outcome: {result.Outcome}.");

                // The accepted write belongs to the server, even if its owner has left this room.
                if (!operationToken.IsCancellationRequested && room != null)
                {
                    foreach (var roomBuilding in room.GetComponentsInChildren<HideoutBuilding>(true))
                    {
                        var definition = result.Buildings
                            .Where(x => x.Id == roomBuilding.BuildingId)
                            .Single();

                        roomBuilding.Apply(definition, result.CurrentTime, true);
                    }
                }

                if (Alive(lifetime))
                {
                    if (operation == HideoutOperationEnum.Harvest && result.Outcome == "Applied")
                    {
                        var player = GetComponent<Assets.Scripts.Areas.Character.Mono.Player>();

                        switch (buildingId)
                        {
                            case HideoutBuildingEnum.Farm:
                                player.ApplyPersistedExperienceLevel(ExperienceTypeEnum.Herbalism, result.HerbalismLevel);
                                break;
                            case HideoutBuildingEnum.Forestry:
                                player.ApplyPersistedExperienceLevel(ExperienceTypeEnum.Lumberjack, result.LumberjackLevel);
                                break;
                            default:
                                player.ApplyPersistedExperienceLevel(ExperienceTypeEnum.Mining, result.MiningLevel);
                                break;
                        }
                    }

                    ResultClientRpc(JsonSerializer.Serialize(result), instanceId,
                        operation != HideoutOperationEnum.Read, OwnerClientId.ToClientRpcParams());
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Hideout request failed; reload before retry. ClientId: {OwnerClientId}, Error: {exception.GetType().Name}.");

                if (Alive(lifetime))
                {
                    ResultClientRpc(string.Empty, instanceId, operation != HideoutOperationEnum.Read, OwnerClientId.ToClientRpcParams());
                }
            }
            finally
            {
                if (Alive(lifetime))
                {
                    _busy = false;
                }
            }
        }

        [ClientRpc]
        private void ResultClientRpc(string json, int instanceId, bool inventoryMayHaveChanged,
            ClientRpcParams rpcParams = default)
        {
            if (string.IsNullOrEmpty(json))
            {
                if (inventoryMayHaveChanged)
                {
                    GetComponent<CharacterInventory>().ReloadAuthoritativeInventory();
                    GetComponent<CharacterStash>().RefreshQuestsAsync().Forget();
                }

                if (GetComponent<DungeonTravel>().IsViewingHideout(instanceId))
                {
                    LogUI.Instance.ShowAsync(TranslateManager.Instance.GetByKey("HideoutUnavailable"), color: ColorUI.Red).Forget();
                }

                return;
            }

            var travel = GetComponent<DungeonTravel>();

            var result = JsonSerializer.Deserialize<HideoutDto>(json);

            if (travel.IsViewingHideout(instanceId))
            {
                RestoreClientRoom(result, instanceId, 0);
            }

            if (inventoryMayHaveChanged)
            {
                GetComponent<CharacterInventory>().ReloadAuthoritativeInventory();
                GetComponent<CharacterStash>().RefreshQuestsAsync().Forget();
            }

            if (result.Outcome != "Applied" && result.Outcome != "AlreadyBuilt")
            {
                LogUI.Instance.ShowAsync(TranslateManager.Instance.GetByKey("Hideout" + result.Outcome), color: ColorUI.Red).Forget();
            }
        }

        private bool Alive(CancellationToken token) => IsSpawned && _lifetime != null
            && _lifetime.Token == token && !token.IsCancellationRequested;

        public override void OnNetworkDespawn()
        {
            _lifetime?.Cancel();

            if (Local == this)
            {
                Local = null;
                CraftingUI.Instance?.Hide();
            }

            if (IsOwner)
            {
                CursorUI.Instance?.ShowDefault();
            }

            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            _lifetime?.Cancel();
            _lifetime?.Dispose();

            base.OnDestroy();
        }
    }
}
