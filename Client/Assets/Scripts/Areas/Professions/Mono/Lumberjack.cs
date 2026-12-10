using Assets.Scripts.Areas.Shared.Extensions;
using Assets.Scripts.Areas.Inventory.Enums;
using System.Collections.Generic;
using StarterAssets;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Mono;
using Assets.Scripts.Areas.Character.Subscriptions;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Hideout;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Assets.Scripts.Areas.Shared.UI;
using Cysharp.Threading.Tasks;

namespace Assets.Scripts.Areas.Professions.Mono
{
    public class Lumberjack : NetworkBehaviour
    {
        private readonly IDictionary<string, byte> _requiredLevels = new Dictionary<string, byte>
        {
            { "Tree(Clone)", 1 },
            { "OakTree(Clone)", 1 },
            { "BirchTree(Clone)", 1 },
            { "PineTree(Clone)", 1 },
        };

        private const float _maxDistance = 2f;
        private const float BaseDuration = 3f;
        private readonly GatheringCast _serverCast = new GatheringCast();
        private InventoryItemEnum _castingTool;
        private bool _awaitingStart;
        private uint _castRequest;

        private Assets.Scripts.Areas.Character.Models.CharacterDto Character =>
            UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character) ? character : null;

        private bool HasRequiredTool() => GatheringTools.Require(Character, ExperienceTypeEnum.Lumberjack, IsOwner);

        private GameObject _axe;

        private readonly NetworkVariable<bool> _active =
            new NetworkVariable<bool>(
                false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        private Color _originalBarColor;
        private bool _isCasting = false;
        private float _castingTime = 3f;
        private float _castingTimer = 0f;
        private float _sfxTimer = 0f;
        private float _sfxTime = 1f;
        private bool _isInterrupted = false;
        private float _interruptDuration = 0.2f;
        private float _interruptTimer = 0f;
        private GameObject _target;
        private ThirdPersonController _thirdPersonController;

        public override void OnNetworkSpawn()
        {
            SetActive(_active.Value);
            _active.OnValueChanged += OnSetActiveChanged;
            base.OnNetworkSpawn();
        }

        private void Awake()
        {
            _axe = transform.Find("Axe").gameObject;
        }

        private void Start()
        {
            if (IsOwner)
            {
                _thirdPersonController = GetComponent<ThirdPersonController>();
            }
        }

        private void Update()
        {
            if (IsServer && _serverCast.Active
                && (!_serverCast.IsValid(transform, Character, ExperienceTypeEnum.Lumberjack, _maxDistance)
                    || !DungeonTravel.CanInteract(OwnerClientId)))
            {
                Debug.Log($"[Lumberjack] Gathering cancelled: target, movement or equipped tool changed; owner={OwnerClientId}.");
                _serverCast.Cancel();
                GatheringRejectedClientRpc(!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack), ExperienceTypeEnum.Lumberjack), OwnerClientId.ToClientRpcParams());
            }

            if (IsOwner && !GetComponent<DungeonTravel>().IsTransitioning)
            {
                CheckSfx();

                CheckInput();

                CheckLumberjack();

                CheckInterrupt();
            }
        }

        private void CheckLumberjack()
        {
            if (!_isCasting)
            {
                return;
            }

            if (!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack), ExperienceTypeEnum.Lumberjack))
            {
                GatheringTools.ShowFailure(ExperienceTypeEnum.Lumberjack);
                InterruptCast();
                return;
            }

            if (GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack) != _castingTool || _target == null || !_target.activeInHierarchy || _thirdPersonController.Input.Move != Vector2.zero || _thirdPersonController.Input.Jump)
            {
                InterruptCast();
                return;
            }

            // Initial focus may still be turning the character. Manual RMB steering
            // unlocks it; LMB camera orbit must not cancel gathering.
            if (!_thirdPersonController.LockCameraPosition && !transform.IsFacingTarget(_target.transform))
            {
                Debug.Log($"[{GetType().Name}] Interrupted: facing outside {TransformExtensions.MaxFacingAngle} degrees; owner={OwnerClientId}, target={_target.name}.");
                InterruptCast();
                return;
            }

            if (_awaitingStart)
            {
                return;
            }

            _castingTimer += Time.deltaTime;
            PlayerUI.Instance.UpdateCastBar(_castingTimer / _castingTime);

            if (_castingTimer >= _castingTime)
            {
                ProcessServerRpc((NetworkObjectReference)_target.GetComponent<NetworkObject>());
                StopLumberjack();
                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.MinedOre, 0.1f); // // TODO: change sfx
            }
        }

        private void CheckSfx()
        {
            if (!_isCasting)
            {
                return;
            }

            _sfxTimer += Time.deltaTime;

            if (_sfxTimer >= _sfxTime)
            {
                _sfxTimer -= _sfxTime;
                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.Mining, 0.5f); // // TODO: change sfx
            }
        }

        private void CheckInput()
        {
            if (_isCasting)
            {
                return;
            }

            var mouse = Mouse.current;

            var ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());

            var hover = Physics.Raycast(ray, out RaycastHit hit) && hit.transform.tag == "Tree";

            if (!hover)
            {
                CursorUI.Instance.ShowDefault();

                return;
            }

            if (Vector3.Distance(transform.position, hit.transform.position) > _maxDistance)
            {
                CursorUI.Instance.ShowDefault();

                return;
            }

            CursorUI.Instance.ShowPointer();

            if (GameplayShortcuts.WasWorldInteractionPressed() && HasRequiredTool() && HasRequiredLevel(hit.transform.gameObject.name))
            {
                _target = hit.transform.gameObject;
                StartLumberjack();
                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.Mining, 0.5f); // TODO: change sfx
            }
        }

        private void CheckInterrupt()
        {
            if (!_isInterrupted)
            {
                return;
            }

            _interruptTimer += Time.deltaTime;

            if (_interruptTimer >= _interruptDuration)
            {
                _isInterrupted = false;
                _interruptTimer = 0f;
                PlayerUI.Instance.HideCastBar();
                PlayerUI.Instance.CastProgressBar.color = _originalBarColor;
            }
        }

        private void StartLumberjack()
        {
            _castingTool = GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack);
            _castingTime = GatheringTools.Duration(BaseDuration, GatheringTools.GetStat(Character, ExperienceTypeEnum.Lumberjack));
            _awaitingStart = true;

            SetActiveServerRpc(true);

            _originalBarColor = PlayerUI.Instance.CastProgressBar.color;
            _isCasting = true;
            _castingTimer = 0f;
            _sfxTimer = 0f;

            PlayerUI.Instance.UpdateCastBar(_castingTimer / _castingTime);

            _thirdPersonController.LockCameraToTarget(_target.transform, -30f);
            BeginGatheringServerRpc((NetworkObjectReference)_target.GetComponent<NetworkObject>(), ++_castRequest);
        }

        private void StopLumberjack()
        {
            CancelGatheringServerRpc();
            _awaitingStart = false;
            _castRequest++;

            SetActiveServerRpc(false);

            _target = null;
            _isCasting = false;
            _castingTimer = 0f;
            _sfxTimer = 0f;
            PlayerUI.Instance.HideCastBar();

            _thirdPersonController.UnlockCamera();
        }

        public void CancelForTravel()
        {
            _isInterrupted = false;
            _interruptTimer = 0f;
            StopLumberjack();
        }

        private void InterruptCast()
        {
            CancelGatheringServerRpc();
            _awaitingStart = false;
            _castRequest++;

            _thirdPersonController.UnlockCamera();
            _target = null;
            _isCasting = false;
            _isInterrupted = true;
            _interruptTimer = 0f;

            PlayerUI.Instance.FailCastBar();

            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);

            SetActiveServerRpc(false);
        }

        [ServerRpc]
        public void SetActiveServerRpc(bool value)
        {
            _active.Value = value;
            GetComponent<DuckActionPresentation>()?.SetProfession(DuckActionEnum.Lumberjack, value);
        }

        [ServerRpc]
        private void BeginGatheringServerRpc(NetworkObjectReference targetReference, uint request)
        {
            _serverCast.Cancel();

            if (!IsSpawned || !DungeonTravel.CanInteract(OwnerClientId)
                || !targetReference.TryGet(out var target) || !ValidTarget(target)
                || !GatheringTools.Require(Character, ExperienceTypeEnum.Lumberjack, false) || !HasRequiredLevel(target.gameObject.name))
            {
                Debug.LogWarning($"[Lumberjack] Gathering begin rejected; owner={OwnerClientId}.");
                GatheringRejectedClientRpc(!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack), ExperienceTypeEnum.Lumberjack), OwnerClientId.ToClientRpcParams());

                return;
            }

            var duration = _serverCast.Begin(target, transform, Character, ExperienceTypeEnum.Lumberjack, BaseDuration, out var stat);

            GatheringStartedClientRpc(request, duration, OwnerClientId.ToClientRpcParams());
            Debug.Log($"[Lumberjack] Gathering started; owner={OwnerClientId}, target={target.NetworkObjectId}, stat={stat}, duration={duration:F2}s.");
        }

        private bool ValidTarget(NetworkObject target) => target != null && target.IsSpawned
            && target.gameObject.activeInHierarchy && target.CompareTag("Tree")
            && _requiredLevels.ContainsKey(target.gameObject.name)
            && DungeonWorldObject.SameInstance(gameObject, target.gameObject)
            && Vector3.Distance(transform.position, target.transform.position) <= _maxDistance;

        [ServerRpc]
        private void CancelGatheringServerRpc()
        {
            _serverCast.Cancel();
        }

        [ClientRpc]
        private void GatheringStartedClientRpc(uint request, float duration, ClientRpcParams rpcParams = default)
        {
            if (_isCasting && request == _castRequest)
            {
                _castingTime = duration;
                _awaitingStart = false;
                _castingTimer = 0f;
            }
        }

        [ClientRpc]
        private void GatheringRejectedClientRpc(bool toolMissing, ClientRpcParams rpcParams = default)
        {
            if (_isCasting)
            {
                InterruptCast();
            }

            if (toolMissing)
            {
                GatheringTools.ShowFailure(ExperienceTypeEnum.Lumberjack);
            }
        }

        [ServerRpc]
        private void ProcessServerRpc(NetworkObjectReference networkObjectRef)
        {
            // Completion consumes a server timing claim before any rewards.
            if (DungeonTravel.CanInteract(OwnerClientId)
                && networkObjectRef.TryGet(out NetworkObject networkObject)
                && ValidTarget(networkObject)
                && GatheringTools.Require(Character, ExperienceTypeEnum.Lumberjack, false)
                && HasRequiredLevel(networkObject.gameObject.name)
                && _serverCast.Complete(networkObject, transform, Character, ExperienceTypeEnum.Lumberjack, _maxDistance))
            {
                if (!transform.IsFacingTarget(networkObject.transform))
                {
                    Debug.LogWarning($"[{GetType().Name}] Harvest rejected: facing outside {TransformExtensions.MaxFacingAngle} degrees; owner={OwnerClientId}, target={networkObject.NetworkObjectId}.");
                    return;
                }

                Debug.Log($"[Lumberjack] Gathering completed; owner={OwnerClientId}, target={networkObject.NetworkObjectId}.");

                var gameObject = networkObject.gameObject;

                if (GetComponent<CharacterHideout>().TryHarvest(gameObject))
                {
                    return;
                }

                if (gameObject.name != "Tree(Clone)")
                {
                    Debug.LogWarning($"Forestry target rejected outside its hideout slot. ClientId: {OwnerClientId}, Target: {networkObject.NetworkObjectId}.");

                    return;
                }

                var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);

                CheckLootSubscription.Instance.Invoke(OwnerClientId.ToString(), new CheckLootSubscriptionEvent
                {
                    GameObjectName = gameObject.name,
                });

                AddExperienceSubscription.Instance.Invoke(OwnerClientId.ToString(), new AddExperienceSubscriptionEvent
                {
                    Amount = 50,
                    Type = ExperienceTypeEnum.Lumberjack,
                    PlayerSessionId = playerSessionId
                });

                ReleasePoolSubscription.Instance.Invoke(gameObject.GetInstanceID().ToString(), new ReleasePoolSubscriptionEvent());
            }
            else
            {
                _serverCast.Cancel();
                Debug.LogWarning($"[Lumberjack] Gathering completion rejected: target, tool or timing invalid; owner={OwnerClientId}.");
                if (!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Lumberjack), ExperienceTypeEnum.Lumberjack))
                {
                    GatheringRejectedClientRpc(true, OwnerClientId.ToClientRpcParams());
                }
            }
        }

        private void SetActive(bool value)
        {
            _axe.SetActive(value);
        }

        private void OnSetActiveChanged(bool prev, bool next)
        {
            SetActive(next);
        }

        public override void OnNetworkDespawn()
        {
            _serverCast.Cancel();
            _isCasting = false;
            _awaitingStart = false;
            _castRequest++;
            _active.OnValueChanged -= OnSetActiveChanged;
            base.OnNetworkDespawn();
        }

        private bool HasRequiredLevel(string objectName)
        {
            if (_requiredLevels.TryGetValue(objectName, out byte requiredLevel))
            {
                var level = UserManager.Instance.Characters[OwnerClientId].Levels[ExperienceTypeEnum.Lumberjack];

                if (level < requiredLevel)
                {
                    var message = string.Format(TranslateManager.Instance.GetByKey(TranslateKeyEnum.ProfessionLevelRequired), requiredLevel, level);

                    if (IsOwner)
                    {
                        LogUI.Instance.ShowAsync(message, color: ColorUI.Red).Forget();

                        AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);
                    }

                    Debug.Log(message);

                    return false;
                }
            }

            return true;
        }
    }
}
