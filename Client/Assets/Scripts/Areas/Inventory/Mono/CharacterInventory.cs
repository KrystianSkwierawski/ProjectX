using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Character.Subscriptions;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.Shared;
using Assets.Scripts.Areas.Inventory.Subscriptions;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Professions.UI;
using Assets.Scripts.Areas.Quest.Enums;
using Assets.Scripts.Areas.Quest.Subscriptions;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Extensions;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Trade.Mono;
using TradeController = Assets.Scripts.Areas.Trade.Mono.Trade;
using Cysharp.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Areas.Inventory.Mono
{
    public class CharacterInventory : NetworkBehaviour, ICharacterBuffController
    {
        private IList<InventoryItemDto> _currentLoot = new List<InventoryItemDto>();
        private bool _gearMutationPending;
        private bool _layoutMutationPending;
        private readonly SemaphoreSlim _layoutMutationGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _equipmentMutationGate = new SemaphoreSlim(1, 1);

        public UniTask WaitForEquipmentMutationAsync(CancellationToken token) => _equipmentMutationGate.WaitAsync(token).AsUniTask();

        internal SemaphoreSlim EquipmentMutationGate => _equipmentMutationGate;

        public void ReleaseEquipmentMutation() => _equipmentMutationGate.Release();
        private readonly IDictionary<InventoryItemEnum, ActiveBuff> _activeBuffs = new Dictionary<InventoryItemEnum, ActiveBuff>();
        private CancellationTokenSource _networkLifetimeCancellationTokenSource;

        #region LootDictionary

        private readonly IDictionary<string, LootItem[]> _loot = new Dictionary<string, LootItem[]>
        {
            {
               "Bean(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.Can,
                        Chance = 50,
                        Min = 0,
                        Max = 2
                    }
                }
            },

            {
                nameof(InventoryItemEnum.Fish),
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.Fish,
                        Chance = 90,
                        Min = 1,
                        Max = 1
                    },
                }
            },

            {
                "BlackRock(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.BlackOre,
                        Chance = 90,
                        Min = 1,
                        Max = 6
                    },
                }
            },

            {
                "CopperRock(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.CopperOre,
                        Chance = 90,
                        Min = 1,
                        Max = 3
                    },
                }
            },

            {
                "WhiteRock(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.WhiteOre,
                        Chance = 90,
                        Min = 1,
                        Max = 2
                    },
                }
            },

            {
                "PurpleRock(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.PurpleOre,
                        Chance = 90,
                        Min = 1,
                        Max = 4
                    },
                }
            },

            {
                "Chamomile(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.Chamomile,
                        Chance = 90,
                        Min = 1,
                        Max = 4
                    },
                }
            },

            {
                "Strawberry(Clone)",
                new[] { new LootItem { Type = InventoryItemEnum.Strawberry, Chance = 90, Min = 1, Max = 4 } }
            },

            {
                "Mint(Clone)",
                new[] { new LootItem { Type = InventoryItemEnum.Mint, Chance = 90, Min = 1, Max = 4 } }
            },

            {
                "Lavender(Clone)",
                new[] { new LootItem { Type = InventoryItemEnum.Lavender, Chance = 90, Min = 1, Max = 4 } }
            },

            {
                "Calendula(Clone)",
                new[] { new LootItem { Type = InventoryItemEnum.Calendula, Chance = 90, Min = 1, Max = 4 } }
            },

            {
                "Raspberry(Clone)",
                new[] { new LootItem { Type = InventoryItemEnum.Raspberry, Chance = 90, Min = 1, Max = 4 } }
            },

            {
                "Tree(Clone)",
                new LootItem[]
                {
                    new LootItem
                    {
                        Type = InventoryItemEnum.Wood,
                        Chance = 90,
                        Min = 1,
                        Max = 4
                    },
                }
            },
        };

        #endregion

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            _layoutMutationPending = false;

            CancelNetworkLifetime();
            _networkLifetimeCancellationTokenSource?.Dispose();
            _networkLifetimeCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        }

        private async void Start()
        {
            var key = OwnerClientId.ToString();

            if (IsOwner)
            {
                await InventoryManager.Instance.LoadAsync(UserManager.Instance.SelectedCharacterId);

                InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);

                UpdateInventorySubscription.Instance.Subscribe(key, (e) =>
                {
                    if (!string.IsNullOrWhiteSpace(e.PlayerSessionId))
                    {
                        return;
                    }

                    if (TradeController.Local?.IsInventoryLocked == true)
                    {
                        TradeController.NotifyInventoryLocked(OwnerClientId);

                        return;
                    }

                    if (!InventoryManager.Instance.CanApply(e.Request))
                    {
                        ShowInventoryFull();

                        return;
                    }

                    UpdateInventoryServerRpc(e.Request);
                });

                SplitInventorySubscription.Instance.Subscribe(key, (e) =>
                {
                    if (_layoutMutationPending)
                    {
                        return;
                    }

                    if (TradeController.Local?.IsInventoryLocked == true)
                    {
                        TradeController.NotifyInventoryLocked(OwnerClientId);

                        return;
                    }

                    if (SplitInventory(e.SourceSlotIndex))
                    {
                        _layoutMutationPending = true;
                        SplitInventoryServerRpc(e.SourceSlotIndex);
                    }
                });

                MoveInventorySubscription.Instance.Subscribe(key, (e) =>
                {
                    if (_layoutMutationPending)
                    {
                        return;
                    }

                    if (TradeController.Local?.IsInventoryLocked == true)
                    {
                        TradeController.NotifyInventoryLocked(OwnerClientId);

                        return;
                    }

                    if (MoveInventory(e.SourceSlotIndex, e.TargetSlotIndex))
                    {
                        _layoutMutationPending = true;
                        MoveInventoryServerRpc(e.SourceSlotIndex, e.TargetSlotIndex);
                    }
                });

                UseItemSubscribtion.Instance.Subscribe(key, (e) =>
                {
                    if (MerchantUI.Instance.Merchant.activeSelf)
                    {
                        return;
                    }

                    if (TradeController.Local?.IsInventoryLocked == true)
                    {
                        TradeController.NotifyInventoryLocked(OwnerClientId);

                        return;
                    }

                    if (UseItem(e.Item, e.From, null))
                    {
                        UseItemServerRpc(e.Item, e.From);
                    }
                });
            }

            if (IsServer)
            {
                UpdateInventorySubscription.Instance.Subscribe(key, (e) => ProcessInventoryUpdateAsync(e).Forget());

                CheckLootSubscription.Instance.Subscribe(key, (e) =>
                {
                    if (_loot.TryGetValue(e.GameObjectName, out var drops))
                    {
                        ProcessLoot(drops);

                        if (_currentLoot.Count > 0)
                        {
                            ShowLootClientRpc(_currentLoot.ToArray(), OwnerClientId.ToClientRpcParams());
                        }
                    }
                });
            }
        }

        private void ProcessLoot(LootItem[] drops)
        {
            foreach (var drop in drops)
            {
                int trials = Mathf.Max(0, drop.Max - drop.Min);

                int successes = Enumerable.Range(0, trials).Count(_ => UnityEngine.Random.Range(0, 100) < drop.Chance);

                int count = drop.Min + successes;

                Debug.Log($"Drop calculated. Type: {drop.Type}, Min: {drop.Min}, Max: {drop.Max}, Trials: {trials}, Successes: {successes}, TotalCount: {count}");

                if (count > 0)
                {
                    var loot = _currentLoot
                        .Where(x => x.Type == drop.Type)
                        .FirstOrDefault();

                    if (loot == null)
                    {
                        _currentLoot.Add(new InventoryItemDto
                        {
                            Type = drop.Type,
                            Count = count,
                        });

                        continue;
                    }

                    loot.Count += count;
                }
            }
        }

        private void Update()
        {
            UpdateActiveBuffs();

            if (IsOwner && !InputFocusUI.IsAnyInputFocused && Keyboard.current.bKey.wasPressedThisFrame)
            {
                InventoryUI.Instance.Toggle();
            }
        }

        [ClientRpc]
        private void ShowLootClientRpc(InventoryItemDto[] items, ClientRpcParams rpcParams = default)
        {
            InventoryUI.Instance.UpdateLoot(items, OwnerClientId);
        }

        [ClientRpc]
        private void RefreshPersistedInventoryClientRpc(bool playAddedItemSound, ClientRpcParams rpcParams = default)
        {
            ReloadInventoryAsync(playAddedItemSound).Forget();
        }

        public bool ApplyAuthoritativeInventory(CharacterInventoryDto inventory)
        {
            if (!IsOwner
                || inventory == null
                || inventory.CharacterId != UserManager.Instance.SelectedCharacterId
                || !InventoryManager.Instance.Replace(inventory))
            {
                return false;
            }

            InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);
            CraftingUI.Instance.UpdateRequirements();
            MerchantUI.Instance.UpdatePriceValidation();

            return true;
        }

        public void ReloadAuthoritativeInventory()
        {
            if (IsOwner && IsSpawned)
            {
                ReloadInventoryAsync().Forget();
            }
        }

        [ClientRpc]
        private void ShowInventoryFullClientRpc(ClientRpcParams rpcParams = default)
        {
            ShowInventoryFull();
        }

        internal async UniTask ReloadInventoryAsync(bool playAddedItemSound = false)
        {
            var networkLifetimeCancellationToken = GetNetworkLifetimeCancellationToken();

            while (CanUseNetworkLifetime(networkLifetimeCancellationToken))
            {
                try
                {
                    var applied = await InventoryManager.Instance.LoadAsync(
                        UserManager.Instance.SelectedCharacterId, networkLifetimeCancellationToken);

                    if (!CanUseNetworkLifetime(networkLifetimeCancellationToken))
                    {
                        return;
                    }

                    if (applied)
                    {
                        InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);
                        CraftingUI.Instance.UpdateRequirements();
                        MerchantUI.Instance.UpdatePriceValidation();

                        if (playAddedItemSound)
                        {
                            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.AddItem, 0.5f);
                        }

                        return;
                    }
                }
                catch (OperationCanceledException) when (networkLifetimeCancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Inventory refresh failed; retrying authoritative read. ClientId: {OwnerClientId}, Error: {exception.GetType().Name}.");
                }

                await UniTask.Delay(TimeSpan.FromSeconds(2), cancellationToken: networkLifetimeCancellationToken)
                    .SuppressCancellationThrow();
            }
        }

        private bool SplitInventory(int sourceSlotIndex)
        {
            if (!InventoryManager.Instance.Split(sourceSlotIndex))
            {
                return false;
            }

            InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);

            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.AddItem, 0.5f);
            //CraftingUI.Instance.UpdateRequirements();
            //MerchantUI.Instance.UpdatePriceValidation();

            return true;
        }

        private bool MoveInventory(int sourceSlotIndex, int targetSlotIndex)
        {
            if (!InventoryManager.Instance.Move(sourceSlotIndex, targetSlotIndex))
            {
                return false;
            }

            InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);

            return true;
        }

        [ServerRpc]
        private void UpdateInventoryServerRpc(UpdateCharacterInventoryCommand request)
        {
            if (TradeServerState.IsInventoryReserved(OwnerClientId))
            {
                TradeController.NotifyInventoryLocked(OwnerClientId);
                ShowLootClientRpc(_currentLoot.ToArray(), OwnerClientId.ToClientRpcParams());

                return;
            }

            var isValid = TryReserveLoot(request);

            Debug.Log($"UpdateInventoryServerRpc -> IsValid: {isValid}");

            if (isValid)
            {
                var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);
                ProcessLootInventoryUpdateAsync(
                        request,
                        playerSessionId,
                        GetNetworkLifetimeCancellationToken())
                    .Forget();
            }
        }

        private bool TryReserveLoot(UpdateCharacterInventoryCommand request)
        {
            if (request?.Add == null || request.Add.Length == 0 || request.Remove == null
                || request.Remove.Length != 0 || request.SplitSlotIndex.HasValue
                || request.MoveSourceSlotIndex.HasValue || request.MoveTargetSlotIndex.HasValue
                || request.Add.Any(x => x == null || x.Type == InventoryItemEnum.None || x.Count <= 0)
                || request.Add.Select(x => x.Type).Distinct().Count() != request.Add.Length)
            {
                return false;
            }

            if (!request.Add.All(x => _currentLoot.Any(c => c.Type == x.Type && c.Count >= x.Count)))
            {
                return false;
            }

            foreach (var item in request.Add)
            {
                var loot = _currentLoot.Where(x => x.Type == item.Type).Single();
                loot.Count -= item.Count;

                if (loot.Count == 0)
                {
                    _currentLoot.Remove(loot);
                }
            }

            return true;
        }

        private void RestoreReservedLoot(UpdateCharacterInventoryCommand request)
        {
            foreach (var item in request.Add)
            {
                var loot = _currentLoot.Where(x => x.Type == item.Type).SingleOrDefault();

                if (loot == null)
                {
                    _currentLoot.Add(new InventoryItemDto { Type = item.Type, Count = item.Count });
                }
                else
                {
                    loot.Count += item.Count;
                }
            }
        }

        [ServerRpc]
        private void SplitInventoryServerRpc(int sourceSlotIndex)
        {
            if (TradeServerState.IsInventoryReserved(OwnerClientId))
            {
                TradeController.NotifyInventoryLocked(OwnerClientId);
                CompleteLayoutMutationClientRpc(OwnerClientId.ToClientRpcParams());

                return;
            }

            var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);
            SaveLayoutMutationAsync(
                    new UpdateCharacterInventoryCommand { SplitSlotIndex = sourceSlotIndex },
                    playerSessionId,
                    GetNetworkLifetimeCancellationToken())
                .SuppressCancellationThrow()
                .Forget();
        }

        [ServerRpc]
        private void MoveInventoryServerRpc(int sourceSlotIndex, int targetSlotIndex)
        {
            if (TradeServerState.IsInventoryReserved(OwnerClientId))
            {
                TradeController.NotifyInventoryLocked(OwnerClientId);
                CompleteLayoutMutationClientRpc(OwnerClientId.ToClientRpcParams());

                return;
            }

            var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);
            SaveLayoutMutationAsync(
                    new UpdateCharacterInventoryCommand
                    {
                        MoveSourceSlotIndex = sourceSlotIndex,
                        MoveTargetSlotIndex = targetSlotIndex,
                    },
                    playerSessionId,
                    GetNetworkLifetimeCancellationToken())
                .SuppressCancellationThrow()
                .Forget();
        }

        private async UniTask SaveLayoutMutationAsync(
            UpdateCharacterInventoryCommand request,
            string playerSessionId,
            CancellationToken networkLifetimeCancellationToken)
        {
            request.HealthOperationId = Guid.NewGuid();

            using var inventoryMutation = TradeServerState.TrackInventoryMutation(OwnerClientId);
            var operationCancellationToken = TradeCommitCoordinator.GetServerLifetimeCancellationToken();

            await _layoutMutationGate.WaitAsync(operationCancellationToken);

            try
            {
                var status = await UpdateInventoryAsync(request, playerSessionId, operationCancellationToken);

                Debug.Log($"Inventory layout saved. ClientId: {OwnerClientId}, OperationId: {request.HealthOperationId}, Split: {request.SplitSlotIndex}, Source: {request.MoveSourceSlotIndex}, Target: {request.MoveTargetSlotIndex}, Status: {status}.");
            }
            catch (OperationCanceledException) when (operationCancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Inventory layout save outcome unknown; holding layout writes until receipt recovery. ClientId: {OwnerClientId}, OperationId: {request.HealthOperationId}, Error: {exception.GetType().Name}.");

                await ReconcileCharacterMutationAsync(new UpdateInventorySubscriptionEvent { Request = request },
                    playerSessionId, operationCancellationToken);
            }
            finally
            {
                _layoutMutationGate.Release();
            }

            if (CanUseNetworkLifetime(networkLifetimeCancellationToken))
            {
                // Other item mutations can interleave with the optimistic slot layout.
                // Even Applied must reconcile the exact persisted slot counts/order.
                CompleteLayoutMutationClientRpc(OwnerClientId.ToClientRpcParams());
            }
        }

        [ClientRpc]
        private void CompleteLayoutMutationClientRpc(ClientRpcParams rpcParams = default)
        {
            RecoverLayoutMutationAsync(GetNetworkLifetimeCancellationToken())
                .SuppressCancellationThrow()
                .Forget();
        }

        private async UniTask RecoverLayoutMutationAsync(CancellationToken networkLifetimeCancellationToken)
        {
            // Do not submit another index-based command until the optimistic layout is reconciled.
            _layoutMutationPending = true;

            while (CanUseNetworkLifetime(networkLifetimeCancellationToken))
            {
                try
                {
                    var applied = await InventoryManager.Instance.LoadAsync(
                        UserManager.Instance.SelectedCharacterId, networkLifetimeCancellationToken);

                    if (!CanUseNetworkLifetime(networkLifetimeCancellationToken))
                    {
                        return;
                    }

                    if (!applied)
                    {
                        await UniTask.Delay(TimeSpan.FromSeconds(2), cancellationToken: networkLifetimeCancellationToken);

                        continue;
                    }

                    InventoryUI.Instance.UpdateInventory(InventoryManager.Instance.Dto);
                    CraftingUI.Instance.UpdateRequirements();
                    MerchantUI.Instance.UpdatePriceValidation();
                    _layoutMutationPending = false;

                    Debug.Log($"Inventory layout reconciled. ClientId: {OwnerClientId}.");

                    return;
                }
                catch (OperationCanceledException) when (networkLifetimeCancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Inventory layout reload failed; moves remain blocked until retry succeeds. ClientId: {OwnerClientId}, Error: {exception.GetType().Name}.");
                }

                await UniTask.Delay(TimeSpan.FromSeconds(2), cancellationToken: networkLifetimeCancellationToken);
            }
        }

        internal async UniTask<bool> ProcessInventoryUpdateAsync(UpdateInventorySubscriptionEvent e, bool refreshOwner = true)
        {
            try
            {
                return await ProcessInventoryUpdateCoreAsync(e, refreshOwner);
            }
            finally
            {
                e.OnCompleted?.Invoke();
            }
        }

        private async UniTask<bool> ProcessInventoryUpdateCoreAsync(UpdateInventorySubscriptionEvent e, bool refreshOwner)
        {
            var networkLifetimeCancellationToken = GetNetworkLifetimeCancellationToken();

            if (e.PersistInApi && TradeServerState.IsInventoryReserved(OwnerClientId))
            {
                RejectInventoryUpdate(e);
                TradeController.NotifyInventoryLocked(OwnerClientId);

                return false;
            }

            if (!e.PersistInApi)
            {
                SendInventoryUpdateToOwner(e.Request);
                e.OnSucceeded?.Invoke();

                return true;
            }

            using var inventoryMutation = TradeServerState.TrackInventoryMutation(OwnerClientId);
            var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);
            var operationCancellationToken = TradeCommitCoordinator.GetServerLifetimeCancellationToken();
            UpdateCharacterInventoryStatusEnum status;

            try
            {
                status = await UpdateInventoryAsync(e.Request, playerSessionId, operationCancellationToken);
            }
            catch
            {
                if (e.Request.HealthOperationId.HasValue)
                {
                    Debug.LogWarning($"Character-state save outcome unknown; holding item-state writes until operation recovery. ClientId: {OwnerClientId}.");

                    if (CanUseNetworkLifetime(networkLifetimeCancellationToken))
                    {
                        NetworkManager.Singleton.DisconnectClient(OwnerClientId);
                    }

                    await ReconcileCharacterMutationAsync(e, playerSessionId, operationCancellationToken);

                    return false;
                }

                if (CanUseNetworkLifetime(networkLifetimeCancellationToken))
                {
                    RejectInventoryUpdate(e);
                }

                throw;
            }

            if (status == UpdateCharacterInventoryStatusEnum.Applied)
            {
                e.OnPersisted?.Invoke();

                if (e.OnPersistedAsync != null)
                {
                    try
                    {
                        await e.OnPersistedAsync(operationCancellationToken);
                    }
                    catch (OperationCanceledException) when (operationCancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning($"Inventory persisted, but its follow-up failed; continuing owner synchronization. ClientId: {OwnerClientId}, Error: {exception.GetType().Name}.");
                    }
                }
            }

            if (!CanUseNetworkLifetime(networkLifetimeCancellationToken))
            {
                return false;
            }

            if (status != UpdateCharacterInventoryStatusEnum.Applied)
            {
                RejectInventoryUpdate(e);

                if (status == UpdateCharacterInventoryStatusEnum.InventoryFull)
                {
                    SendInventoryFullToOwner();
                }
                else if (refreshOwner)
                {
                    ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
                }

                return false;
            }

            if (refreshOwner)
            {
                SendInventoryUpdateToOwner(e.Request);
            }

            e.OnSucceeded?.Invoke();

            if (e.ResynchronizeCharacterOnRejected)
            {
                ResynchronizeCharacterClientRpc(UserManager.Instance.Characters[OwnerClientId],
                    OwnerClientId.ToClientRpcParams());
            }

            return true;
        }

        private async UniTask ReconcileCharacterMutationAsync(UpdateInventorySubscriptionEvent e,
            string session, CancellationToken operationToken)
        {
            while (true)
            {
                operationToken.ThrowIfCancellationRequested();

                try
                {
                    // Replay only this immutable, receipt-backed transaction. A GET of current
                    // HP cannot establish whether an earlier timed-out POST has finished.
                    var result = await InventoryManager.Instance.UpdateAsync(e.Request, session, operationToken);

                    operationToken.ThrowIfCancellationRequested();

                    if (result.Status == UpdateCharacterInventoryStatusEnum.Applied)
                    {
                        e.OnPersisted?.Invoke();
                    }
                    else if (result.Status != UpdateCharacterInventoryStatusEnum.OperationRejected)
                    {
                        throw new InvalidOperationException("Character mutation recovery did not return a final operation result.");
                    }

                    Debug.Log($"Character mutation resolved before queued item-state writes. ClientId: {OwnerClientId}, OperationId: {e.Request.HealthOperationId}, Status: {result.Status}.");

                    return;
                }
                catch (OperationCanceledException) when (operationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Character mutation recovery failed; item-state writes remain blocked until retry succeeds. ClientId: {OwnerClientId}, OperationId: {e.Request.HealthOperationId}, Error: {exception.GetType().Name}.");
                }

                await UniTask.Delay(TimeSpan.FromSeconds(2), cancellationToken: operationToken);
            }
        }

        private void RejectInventoryUpdate(UpdateInventorySubscriptionEvent e)
        {
            e.OnRejected?.Invoke();

            if (!e.ResynchronizeCharacterOnRejected)
            {
                return;
            }

            ResynchronizeCharacterClientRpc(
                UserManager.Instance.Characters[OwnerClientId],
                OwnerClientId.ToClientRpcParams());
        }

        private async UniTask ProcessLootInventoryUpdateAsync(
            UpdateCharacterInventoryCommand request,
            string playerSessionId,
            CancellationToken networkLifetimeCancellationToken)
        {
            using var inventoryMutation = TradeServerState.TrackInventoryMutation(OwnerClientId);
            var operationCancellationToken = TradeCommitCoordinator.GetServerLifetimeCancellationToken();
            UpdateCharacterInventoryStatusEnum status;

            try
            {
                status = await UpdateInventoryAsync(request, playerSessionId, operationCancellationToken);
            }
            catch (Exception)
            {
                Debug.LogWarning($"Loot persistence outcome unknown; reserved loot will not be offered again. ClientId: {OwnerClientId}.");

                if (CanUseNetworkLifetime(networkLifetimeCancellationToken))
                {
                    ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
                    ShowLootClientRpc(_currentLoot.ToArray(), OwnerClientId.ToClientRpcParams());
                }

                throw;
            }

            if (status != UpdateCharacterInventoryStatusEnum.Applied)
            {
                RestoreReservedLoot(request);
            }

            if (!CanUseNetworkLifetime(networkLifetimeCancellationToken))
            {
                return;
            }

            if (status != UpdateCharacterInventoryStatusEnum.Applied)
            {
                if (status == UpdateCharacterInventoryStatusEnum.InventoryFull)
                {
                    SendInventoryFullToOwner();
                }

                ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
                ShowLootClientRpc(_currentLoot.ToArray(), OwnerClientId.ToClientRpcParams());

                return;
            }

            SendInventoryUpdateToOwner(request);
            ShowLootClientRpc(_currentLoot.ToArray(), OwnerClientId.ToClientRpcParams());
        }

        private async UniTask<UpdateCharacterInventoryStatusEnum> UpdateInventoryAsync(
            UpdateCharacterInventoryCommand request,
            string playerSessionId,
            CancellationToken operationCancellationToken)
        {
            var result = await InventoryManager.Instance.UpdateAsync(
                request,
                playerSessionId,
                operationCancellationToken);

            if (result.Status != UpdateCharacterInventoryStatusEnum.Applied)
            {
                return result.Status;
            }

            var changedItemTypes = request.Add
                .Concat(request.Remove)
                .Select(x => x.Type)
                .Where(x => x != InventoryItemEnum.None)
                .Distinct();

            foreach (var itemType in changedItemTypes)
            {
                CheckCharacterQuestSubscription.Instance.Invoke(OwnerClientId.ToString(), new CheckCharacterQuestSubscriptionEvent
                {
                    Progress = request.Add
                        .Where(x => x.Type == itemType)
                        .Sum(x => x.Count),
                    QuestType = QuestTypeEnum.Collect,
                    GameObjectName = itemType.ToString(),
                    PlayerSessionId = playerSessionId,
                });
            }

            return result.Status;
        }

        private void SendInventoryUpdateToOwner(UpdateCharacterInventoryCommand request)
        {
            // Any concurrent authoritative snapshot may already contain this write.
            // Refresh instead of applying an unversioned delta a second time.
            RefreshPersistedInventoryClientRpc(request.Add.Length > 0, OwnerClientId.ToClientRpcParams());
        }

        private void SendInventoryFullToOwner()
        {
            ShowInventoryFullClientRpc(OwnerClientId.ToClientRpcParams());
        }

        private static void ShowInventoryFull()
        {
            LogUI.Instance.ShowAsync(
                TranslateManager.Instance.GetByKey(TranslateKeyEnum.InventoryFull),
                color: ColorUI.Red)
                .Forget();
        }

        [ClientRpc]
        private void ResynchronizeCharacterClientRpc(CharacterDto character, ClientRpcParams rpcParams = default)
        {
            RestoreActiveBuffs(character);
            UserManager.Instance.Characters[NetworkManager.Singleton.LocalClientId] = character;

            PlayerUI.Instance.SetPlayer();
            GearUI.Instance.UpdateLeftPanel();
            GearUI.Instance.UpdateRightPanel();
        }

        [ServerRpc]
        private void UseItemServerRpc(InventoryItemDto item, UsableItemFromEnum from)
        {
            if (_gearMutationPending)
            {
                Debug.Log($"Item use rejected while character state is being saved. ClientId: {OwnerClientId}.");
                ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
                ResynchronizeCharacterClientRpc(UserManager.Instance.Characters[OwnerClientId],
                    OwnerClientId.ToClientRpcParams());

                return;
            }

            if (TradeServerState.IsInventoryReserved(OwnerClientId))
            {
                RejectLockedInventoryMutation();

                return;
            }

            UseItem(item, from, UserManager.Instance.GetPlayerSessionId(OwnerClientId));
        }

        private void RejectLockedInventoryMutation()
        {
            TradeController.NotifyInventoryLocked(OwnerClientId);
            ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
            ResynchronizeCharacterClientRpc(
                UserManager.Instance.Characters[OwnerClientId],
                OwnerClientId.ToClientRpcParams());
        }

        [ClientRpc]
        private void ReloadInventoryClientRpc(ClientRpcParams rpcParams = default)
        {
            ReloadInventoryAsync().Forget();
        }

        private bool UseItem(InventoryItemDto item, UsableItemFromEnum from, string playerSessionId)
        {
            AbstractGearUsableItem gearItem = null;

            if (item.Type.IsAmmo())
            {
                gearItem = new AmmoUsableItem(item, playerSessionId, OwnerClientId);
            }
            else if (item.Type.IsTool())
            {
                gearItem = new ToolUsableItem(item, playerSessionId, OwnerClientId);
            }
            else if (item.Type.IsWeapon())
            {
                gearItem = new WeaponUsableItem(item, playerSessionId, OwnerClientId);
            }
            else
            {
                gearItem = item.Type.GetGearSlot() switch
                {
                    InventoryItemEnum.HelmetTemplate => new HelmetUsableItem(item, playerSessionId, OwnerClientId),
                    InventoryItemEnum.ChestTemplate => new ChestUsableItem(item, playerSessionId, OwnerClientId),
                    InventoryItemEnum.BootsTemplate => new BootsUsableItem(item, playerSessionId, OwnerClientId),
                    _ => null
                };
            }

            var healthPotion = item.Type == InventoryItemEnum.HealthPotion
                ? new HealthPotionUsableItem(item, playerSessionId, OwnerClientId)
                : null;

            if (gearItem != null || healthPotion != null)
            {
#if UNITY_SERVER && !UNITY_EDITOR
                if (!_equipmentMutationGate.Wait(0))
                {
                    ReloadInventoryClientRpc(OwnerClientId.ToClientRpcParams());
                    ResynchronizeCharacterClientRpc(UserManager.Instance.Characters[OwnerClientId],
                        OwnerClientId.ToClientRpcParams());

                    return false;
                }

                _gearMutationPending = true;

                try
                {
                    var completed = false;
                    void Complete()
                    {
                        if (completed) return;

                        completed = true;
                        _gearMutationPending = false;
                        ReleaseEquipmentMutation();
                    }

                    var accepted = gearItem != null
                        ? gearItem.TryUse(from, Complete)
                        : healthPotion.TryUse(from, Complete);

                    if (!accepted)
                    {
                        Complete();
                    }

                    return accepted;
                }
                catch
                {
                    if (_gearMutationPending)
                    {
                        _gearMutationPending = false;
                        ReleaseEquipmentMutation();
                    }

                    throw;
                }
#else
                return gearItem != null ? gearItem.TryUse(from) : healthPotion.TryUse(from);
#endif
            }

            IUsableItem usableItem = item.Type switch
            {
                InventoryItemEnum.StrengthPotion => new StrengthPotionUsableItem(item, playerSessionId, OwnerClientId, this),
                InventoryItemEnum.SpeedPotion => new SpeedPotionUsableItem(item, playerSessionId, OwnerClientId, this),
                _ when item.Type.IsGatheringPotion() => new GatheringPotionUsableItem(item, playerSessionId, OwnerClientId, this),
                InventoryItemEnum.Currency => new CurrencyUsableItem(item, playerSessionId, OwnerClientId),
                _ => null
            };

            if (usableItem == null)
            {
                return false;
            }

            usableItem.Use(from);

            return true;
        }

        public void ApplyOrRefreshBuff(
            InventoryItemEnum type,
            float durationSeconds,
            Action<CharacterDto, bool> setActive)
        {
            ApplyOrRefreshBuffLocal(type, durationSeconds, setActive);

            if (!IsServer)
            {
                return;
            }

            ApplyOrRefreshBuffClientRpc(
                type,
                durationSeconds,
                OwnerClientId.ToClientRpcParams());
        }

        [ClientRpc]
        private void ApplyOrRefreshBuffClientRpc(
            InventoryItemEnum type,
            float durationSeconds,
            ClientRpcParams rpcParams = default)
        {
            Action<CharacterDto, bool> setActive = type switch
            {
                InventoryItemEnum.StrengthPotion => StrengthPotionUsableItem.ApplyBuff,
                InventoryItemEnum.SpeedPotion => SpeedPotionUsableItem.ApplyBuff,
                _ when type.IsGatheringPotion() => (character, active) => GatheringPotionUsableItem.ApplyBuff(character, type, active),
                _ => null
            };

            if (setActive == null)
            {
                Debug.LogWarning($"CharacterInventory -> Unsupported buff type. Type: {type}");

                return;
            }

            ApplyOrRefreshBuffLocal(type, durationSeconds, setActive);
        }

        private void ApplyOrRefreshBuffLocal(
            InventoryItemEnum type,
            float durationSeconds,
            Action<CharacterDto, bool> setActive)
        {
            if (durationSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            }

            if (setActive == null)
            {
                throw new ArgumentNullException(nameof(setActive));
            }

            var character = UserManager.Instance.Characters[OwnerClientId];

            if (!_activeBuffs.TryGetValue(type, out var buff))
            {
                buff = new ActiveBuff
                {
                    SetActive = setActive
                };
                _activeBuffs.Add(type, buff);
                setActive(character, true);
            }

            buff.ExpiresAt = Time.unscaledTime + durationSeconds;
            buff.SetActive = setActive;

            if (IsOwner)
            {
                BuffUI.Instance?.ShowOrRefresh(type, durationSeconds);
                GearUI.Instance?.UpdateRightPanel();
            }
        }

        private void UpdateActiveBuffs()
        {
            if (_activeBuffs.Count == 0)
            {
                return;
            }

            var now = Time.unscaledTime;

            foreach (var pair in _activeBuffs.ToArray())
            {
                var remaining = pair.Value.ExpiresAt - now;

                if (remaining > 0f)
                {
                    if (IsOwner)
                    {
                        BuffUI.Instance?.SetRemaining(pair.Key, remaining);
                    }

                    continue;
                }

                RemoveBuff(pair.Key, pair.Value);
            }
        }

        private void RemoveBuff(InventoryItemEnum type, ActiveBuff buff)
        {
            if (UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character))
            {
                buff.SetActive(character, false);
            }

            _activeBuffs.Remove(type);

            if (IsOwner)
            {
                BuffUI.Instance?.Hide(type);
                GearUI.Instance?.UpdateRightPanel();
            }
        }

        private void RestoreActiveBuffs(CharacterDto character)
        {
            foreach (var buff in _activeBuffs.Values)
            {
                buff.SetActive(character, true);
            }
        }

        private void ClearActiveBuffs()
        {
            foreach (var pair in _activeBuffs.ToArray())
            {
                RemoveBuff(pair.Key, pair.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            CancelNetworkLifetime();
            ClearActiveBuffs();

            UpdateInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());
            SplitInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());
            MoveInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());

            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            CancelNetworkLifetime();
            _networkLifetimeCancellationTokenSource?.Dispose();
            _networkLifetimeCancellationTokenSource = null;

            ClearActiveBuffs();

            UpdateInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());
            SplitInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());
            MoveInventorySubscription.Instance.Unsubscribe(OwnerClientId.ToString());

            base.OnDestroy();
        }

        private CancellationToken GetNetworkLifetimeCancellationToken()
        {
            return _networkLifetimeCancellationTokenSource?.Token ?? new CancellationToken(canceled: true);
        }

        private bool CanUseNetworkLifetime(CancellationToken cancellationToken)
        {
            return _networkLifetimeCancellationTokenSource != null
                && _networkLifetimeCancellationTokenSource.Token == cancellationToken
                && !cancellationToken.IsCancellationRequested
                && IsSpawned;
        }

        private void CancelNetworkLifetime()
        {
            if (_networkLifetimeCancellationTokenSource?.IsCancellationRequested == false)
            {
                _networkLifetimeCancellationTokenSource.Cancel();
            }
        }

        private class LootItem
        {
            public InventoryItemEnum Type { get; set; }

            public int Chance { get; set; }

            public int Min { get; set; }

            public int Max { get; set; }
        }

        private sealed class ActiveBuff
        {
            public float ExpiresAt { get; set; }

            public Action<CharacterDto, bool> SetActive { get; set; }
        }
    }
}
