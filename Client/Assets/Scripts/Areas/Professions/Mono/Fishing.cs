using Assets.Scripts.Areas.Character.Mono;
using System;
using System.Threading;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Subscriptions;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Hideout;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Extensions;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Cysharp.Threading.Tasks;
using StarterAssets;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Pool;

namespace Assets.Scripts.Areas.Professions.Mono
{
[DefaultExecutionOrder(200)]
public class Fishing : NetworkBehaviour
{
    [SerializeField] private GameObject _baitPrefab;

    [Header("Casting")]
    [SerializeField] private float _maxDistance = 4f;
    [SerializeField] private float _baitSurfaceOffset = 0f;
    [SerializeField] private float _preferredCastDistance = 8f;
    [SerializeField] private float _minCastDistance = 4f;
    [SerializeField] private float _maxCastDistance = 16f;
    [SerializeField] private float _castDistanceStep = 1f;
    [SerializeField] private float _maxCastAngleDegrees = 35f;
    [SerializeField] private float _verticalRaycastHeight = 5f;
    [SerializeField] private float _verticalRaycastDepth = 10f;

    [Header("Line Renderer")]
    [SerializeField] private float _lineWidth = 0.01f;
    [SerializeField] private float _sagAmount = 0.05f;
    [SerializeField] private int _lineSegments = 20;

    private LineRenderer _line;
    private Transform _tip;
    private GameObject _fishingRod;
    private GameObject[] _waters;
    private bool _isCasting = false;
    private float _castTime = 30f;
    private InventoryItemEnum _castingTool;
    private InventoryItemEnum _serverTool;
    private float _serverFishingRate;
    private Vector3 _serverPosition;
    private double _serverExpiresAt;
    private CancellationTokenSource _spawnCancellation;

    private Assets.Scripts.Areas.Character.Models.CharacterDto Character =>
        UserManager.Instance.Characters.TryGetValue(OwnerClientId, out var character) ? character : null;
    private float _castTimer = 0f;

    private bool _isInterrupted = false;
    private float _interruptDuration = 0.2f;
    private float _interruptTimer = 0f;

    private Color _originalBarColor;
    private StarterAssetsInputs _input;

    private float _fishBrokeOffTimer = 0f;
    private float _fishBrokeOffTime = 3f;

    private GameObject _bait;
    private int _baitVersion;
    private ObjectPool<GameObject> _pool;

    private readonly NetworkVariable<NetworkObjectReference> _visibleBait = new NetworkVariable<NetworkObjectReference>();

    private readonly NetworkVariable<bool> _active =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private readonly NetworkVariable<bool> _canFishOut =
       new NetworkVariable<bool>(
           false,
           NetworkVariableReadPermission.Owner,
           NetworkVariableWritePermission.Server
       );

    private void Awake()
    {
        _fishingRod = transform.Find("FishingRod").gameObject;
        _line = _fishingRod.GetComponent<LineRenderer>();
        _tip = _fishingRod.transform.Find("Tip");
    }

    public override void OnNetworkSpawn()
    {
        _spawnCancellation = new CancellationTokenSource();
        _isCasting = false;
        ToggleLine(false);
        SetFishingRodActive(_active.Value);
        _active.OnValueChanged += OnRodActiveChanged;
        base.OnNetworkSpawn();
    }

    private void Start()
    {
        if (IsOwner)
        {
            _input = GetComponent<StarterAssetsInputs>();
        }

        if (IsServer)
        {
            _pool = new ObjectPool<GameObject>(
               createFunc: () => Instantiate(_baitPrefab),
               actionOnRelease: (GameObject gameObject) => gameObject.GetComponent<NetworkObject>().Despawn(false)
            );
        }
    }

    [ServerRpc]
    private void CheckLootServerRpc()
    {
        if (!IsServerCastInCurrentLocation()
            || !GatheringTools.Require(Character, ExperienceTypeEnum.Fishing, false)
            || GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing) != _serverTool
            || !_active.Value || !_canFishOut.Value || _bait == null
            || Time.timeAsDouble > _serverExpiresAt
            || Vector3.Distance(transform.position, _serverPosition) > 0.15f)
        {
            Debug.LogWarning($"[Fishing] Catch rejected: travel, tool, bait or bite invalid; owner={OwnerClientId}.");

            if (!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing), ExperienceTypeEnum.Fishing))
            {
                FishingRejectedClientRpc(true, OwnerClientId.ToClientRpcParams());
            }

            return;
        }

        _canFishOut.Value = false;
        var playerSessionId = UserManager.Instance.GetPlayerSessionId(OwnerClientId);

        Debug.Log($"[Fishing] Catch accepted; owner={OwnerClientId}.");

        CheckLootSubscription.Instance.Invoke(OwnerClientId.ToString(), new CheckLootSubscriptionEvent
        {
            GameObjectName = nameof(InventoryItemEnum.Fish)
        });

        AddExperienceSubscription.Instance.Invoke(OwnerClientId.ToString(), new AddExperienceSubscriptionEvent
        {
            Amount = 50,
            Type = ExperienceTypeEnum.Fishing,
            PlayerSessionId = playerSessionId
        });

        DespawnBait();
    }

    private void Update()
    {
        if (IsOwner && !GetComponent<DungeonTravel>().IsTransitioning)
        {
            CheckFishOut();

            CheckInterrupt();

            CheckInput();

            CheckCasting();
        }

        if (IsServer)
        {
            if (_active.Value && (!IsServerCastInCurrentLocation()
                || GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing) != _serverTool
                || Vector3.Distance(transform.position, _serverPosition) > 0.15f
                || Time.timeAsDouble > _serverExpiresAt))
            {
                Debug.Log($"[Fishing] Cast cancelled: movement, timeout or equipped tool changed; owner={OwnerClientId}.");
                var missingTool = !GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing), ExperienceTypeEnum.Fishing);
                DespawnBait();
                FishingRejectedClientRpc(missingTool, OwnerClientId.ToClientRpcParams());
            }

            CheckCanFishOut();

            CheckFishBrokeOff();
        }
    }

    private bool IsServerCastInCurrentLocation() => DungeonTravel.CanInteract(OwnerClientId)
        && _bait != null
        && _bait.GetComponent<DungeonWorldObject>().InstanceId == DungeonTravel.GetInstanceId(OwnerClientId);

    private void LateUpdate()
    {
        if (!IsSpawned)
        {
            return;
        }

        if (_active.Value && _bait == null && _visibleBait.Value.TryGet(out var visibleBait))
        {
            _bait = visibleBait.gameObject;
            ToggleLine(true);
        }

        if (_bait != null)
        {
            DrawSagLine();
        }
    }

    private void CheckCanFishOut()
    {
        if (_canFishOut.Value || !_active.Value)
        {
            return;
        }

        float perSecondProb = 0.10f;
        float chance = 1f - Mathf.Pow(1f - perSecondProb, Time.deltaTime * _serverFishingRate);

        if (UnityEngine.Random.value < chance)
        {
            Debug.Log($"Can fish out. OwnerClientId: {OwnerClientId}");

            _fishBrokeOffTime = UnityEngine.Random.Range(2f, 5f);
            _canFishOut.Value = true;

            SimulateBaitBiteAsync().Forget();

            NotifyCanFishOutClientRpc(OwnerClientId.ToClientRpcParams());
        }
    }

    private void CheckFishBrokeOff()
    {
        if (!_canFishOut.Value)
        {
            _fishBrokeOffTimer = 0f;
            return;
        }

        _fishBrokeOffTimer += Time.deltaTime;

        if (_fishBrokeOffTimer >= _fishBrokeOffTime)
        {
            _fishBrokeOffTimer = 0;
            _canFishOut.Value = false;

            NotifyFishBrokeOffClientRpc(OwnerClientId.ToClientRpcParams());
        }
    }

    [ClientRpc]
    private void NotifyCanFishOutClientRpc(ClientRpcParams rpcParams = default)
    {
        AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.FishReelIn);
    }

    [ClientRpc]
    private void NotifyFishBrokeOffClientRpc(ClientRpcParams rpcParams = default)
    {
        StopCasting();
    }

    private async UniTask SimulateBaitBiteAsync()
    {
        var version = _baitVersion;
        var cancellationToken = _spawnCancellation.Token;
        var baitTransform = _bait.transform;
        var startPos = baitTransform.position;

        float downAmount = UnityEngine.Random.Range(0.03f, 0.12f);
        Vector3 downPos = startPos + Vector3.down * downAmount;

        // Smooth sink duration (longer => smoother)
        float sinkDuration = UnityEngine.Random.Range(0.5f, 0.9f);
        float elapsed = 0f;
        while (elapsed < sinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / sinkDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            baitTransform.position = Vector3.Lerp(startPos, downPos, smooth);
            await UniTask.Yield(cancellationToken);

            if (!IsSpawned || version != _baitVersion || baitTransform == null)
            {
                return;
            }
        }

        // short pause at the bottom so movement is noticeable
        await UniTask.Delay(TimeSpan.FromSeconds(UnityEngine.Random.Range(0.05f, 0.15f)), cancellationToken: cancellationToken);

        if (!IsSpawned || version != _baitVersion || baitTransform == null)
        {
            return;
        }

        // Smooth return to start position
        float returnDuration = UnityEngine.Random.Range(0.35f, 0.55f);
        elapsed = 0f;
        Vector3 fromPos = baitTransform.position;
        while (elapsed < returnDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / returnDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            baitTransform.position = Vector3.Lerp(fromPos, startPos, smooth);
            await UniTask.Yield(cancellationToken);

            if (!IsSpawned || version != _baitVersion || baitTransform == null)
            {
                return;
            }
        }

        // small, quick bob at the end to make the return feel natural
        float bobTime = UnityEngine.Random.Range(0.18f, 0.35f);
        float bobElapsed = 0f;
        float bobFreq = UnityEngine.Random.Range(6.0f, 9.0f); // quick, small bounce
        float bobAmp = Mathf.Clamp(downAmount * 0.06f, 0.002f, 0.008f);
        while (bobElapsed < bobTime)
        {
            bobElapsed += Time.deltaTime;
            float bob = Mathf.Sin(bobElapsed * bobFreq) * bobAmp;
            baitTransform.position = startPos + Vector3.up * bob;
            await UniTask.Yield(cancellationToken);

            if (!IsSpawned || version != _baitVersion || baitTransform == null)
            {
                return;
            }
        }

        baitTransform.position = startPos;
    }

    private void CheckFishOut()
    {
        var mouse = Mouse.current;

        if (!_canFishOut.Value || !_isCasting)
        {
            CursorUI.Instance.ShowDefault();

            return;
        }

        var ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());

        var hover = Physics.Raycast(ray, out RaycastHit hit) && hit.transform.tag == "Bait" && hit.transform.gameObject.GetComponent<NetworkObject>().OwnerClientId == NetworkManager.Singleton.LocalClientId;

        if (!hover)
        {
            CursorUI.Instance.ShowDefault();

            return;
        }

        CursorUI.Instance.ShowPointer();

        if (GameplayShortcuts.WasWorldInteractionPressed())
        {
            CheckLootServerRpc();
            StopCasting();
        }
    }

    private void CheckInput()
    {
        if (!InputFocusUI.IsGameplayInputBlocked && !_isCasting && !_isInterrupted && _input.Move == Vector2.zero && !_input.Jump && Keyboard.current.fKey.wasPressedThisFrame)
        {
            if (!GatheringTools.Require(Character, ExperienceTypeEnum.Fishing, true))
            {
                return;
            }

            if (!TryGetNearestWater(out var water, out var waterCollider))
            {
                Debug.Log("Not near water");

                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);

                return;
            }

            if (!TryFindSpawnPointInWater(transform.position, ClampAimAngle(_maxCastAngleDegrees), water, waterCollider, out var spawnPos))
            {
                AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);

                Debug.Log("Not found spawn point in water");

                return;
            }

            _castingTool = GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing);
            _castTime = GatheringTools.Duration(30f, Character.EffectiveFishing);

            _originalBarColor = PlayerUI.Instance.CastProgressBar.color;
            _isCasting = true;
            _castTimer = _castTime;
            PlayerUI.Instance.UpdateCastBar(_castTimer / _castTime);

            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.FishCast, 0.5f);
            SpawnBaitServerRpc(spawnPos);
        }
    }

    [ServerRpc]
    private void SpawnBaitServerRpc(Vector3 spawnPos)
    {
        if (!DungeonTravel.CanInteract(OwnerClientId)
            || !GatheringTools.Require(Character, ExperienceTypeEnum.Fishing, false)
            || _active.Value || !TryGetNearestWater(out _, out var waterCollider)
            || !IsPointInsideBoundsHorizontalXZ(spawnPos, waterCollider.bounds)
            || float.IsNaN(spawnPos.sqrMagnitude) || float.IsInfinity(spawnPos.sqrMagnitude)
            || Mathf.Abs(spawnPos.y - waterCollider.bounds.max.y) > 1f
            || Vector3.Distance(transform.position, spawnPos) > _maxCastDistance + 1f)
        {
            Debug.LogWarning($"[Fishing] Cast rejected; owner={OwnerClientId}.");
            FishingRejectedClientRpc(!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing), ExperienceTypeEnum.Fishing), OwnerClientId.ToClientRpcParams());
            return;
        }

        _serverTool = GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing);
        _serverPosition = transform.position;
        var stat = Character.EffectiveFishing;
        var duration = GatheringTools.Duration(30f, stat);

        _serverFishingRate = GatheringTools.Rate(stat);
        _serverExpiresAt = Time.timeAsDouble + duration;

        _bait = _pool.Get();
        _bait.transform.SetPositionAndRotation(spawnPos, Quaternion.identity);
        _bait.GetComponent<DungeonWorldObject>().InstanceId = DungeonTravel.GetInstanceId(OwnerClientId);
        var networkObject = _bait.GetComponent<NetworkObject>();
        networkObject.SpawnWithOwnership(OwnerClientId);
        _visibleBait.Value = networkObject;

        _active.Value = true;
        GetComponent<DuckActionPresentation>()?.SetProfession(DuckActionEnum.Fishing, true);

        NotifyBaitSpawnedClientRpc((NetworkObjectReference)networkObject, duration);
        Debug.Log($"[Fishing] Cast started; owner={OwnerClientId}, bait={networkObject.NetworkObjectId}, stat={stat}, duration={duration:F2}s.");
    }

    [ServerRpc]
    private void DespawnServerRpc()
    {
        DespawnBait();
    }

    private void DespawnBait()
    {
        var bait = _bait;
        _bait = null;
        _baitVersion++;
        _visibleBait.Value = default;
        _active.Value = false;
        GetComponent<DuckActionPresentation>()?.SetProfession(DuckActionEnum.Fishing, false);
        _canFishOut.Value = false;
        _fishBrokeOffTimer = 0f;

        if (IsSpawned)
        {
            NotifyBaitDespawnedClientRpc();
        }

        if (bait != null && bait.GetComponent<NetworkObject>().IsSpawned)
        {
            _pool.Release(bait);
        }
    }

    public void CancelForTravel()
    {
        _isCasting = false;
        _castTimer = 0f;
        _isInterrupted = false;
        _interruptTimer = 0f;
        ToggleLine(false);
        PlayerUI.Instance.HideCastBar();
        DespawnServerRpc();
    }

    private void CheckCasting()
    {
        if (!_isCasting)
        {
            return;
        }

        if (GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing) != _castingTool)
        {
            if (!GatheringTools.Matches(GatheringTools.GetTool(Character, ExperienceTypeEnum.Fishing), ExperienceTypeEnum.Fishing))
            {
                GatheringTools.ShowFailure(ExperienceTypeEnum.Fishing);
            }

            InterruptCast();
            return;
        }

        if (_input.Move != Vector2.zero || _input.Jump)
        {
            InterruptCast();
            return;
        }

        _castTimer -= Time.deltaTime;
        var normalized = _castTime > 0f ? (_castTimer / _castTime) : 0f;
        PlayerUI.Instance.UpdateCastBar(Mathf.Clamp01(normalized));

        if (_castTimer <= 0f)
        {
            StopCasting();
        }
    }

    private void StopCasting()
    {
        _isCasting = false;
        _castTimer = 0f;

        PlayerUI.Instance.HideCastBar();

        AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.FishingBobber, 1f);

        DespawnServerRpc();
    }

    private void InterruptCast()
    {
        _isCasting = false;
        _isInterrupted = true;
        _interruptTimer = 0f;

        PlayerUI.Instance.FailCastBar();

        AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);

        DespawnServerRpc();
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

    private bool TryGetNearestWater(out GameObject nearest, out Collider nearestCollider)
    {
        // Environments are unloaded on travel; resolve the current scene's water per cast.
        _waters = GameObject.FindGameObjectsWithTag("Water");

        nearest = null;
        nearestCollider = null;

        float bestScore = float.MaxValue;

        foreach (var water in _waters)
        {
            if (!CanFishIn(water))
            {
                continue;
            }

            var col = water.GetComponent<Collider>();
            Vector3 closestPoint = (col != null) ? col.ClosestPoint(transform.position) : water.transform.position;
            float dist = Vector3.Distance(closestPoint, transform.position);

            if (dist > _maxDistance)
            {
                continue;
            }

            float yScore = (col != null) ? col.bounds.min.y : water.transform.position.y;
            float score = dist + (yScore * 0.001f);

            if (score >= bestScore)
            {
                continue;
            }

            bestScore = score;
            nearest = water;
            nearestCollider = col;
        }

        return nearest != null && nearestCollider != null;
    }

    private bool CanFishIn(GameObject water)
    {
        var travel = GetComponent<DungeonTravel>();
        var building = water.GetComponentInParent<HideoutBuilding>();

        if (building == null)
        {
            return travel.CurrentInstanceId == 0 && water.scene.name == DungeonTravel.WorldScene;
        }

        if (building.BuildingId != HideoutBuildingEnum.FishingPond || !building.IsComplete)
        {
            return false;
        }

        return IsServer ? travel.CurrentRoom != null && building.InstanceId == travel.CurrentInstanceId
            && building.transform.IsChildOf(travel.CurrentRoom.transform)
            : travel.IsViewingHideout(building.InstanceId);
    }

    private Vector3 ClampAimAngle(float maxDegrees)
    {
        var aim = transform.forward.normalized;
        var horizontal = Vector3.ProjectOnPlane(aim, Vector3.up);
        float horizMag = horizontal.magnitude;

        if (horizMag < 1e-6f)
        {
            horizontal = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

            if (horizontal.magnitude < 1e-6f)
            {
                horizontal = Vector3.forward;
            }

            horizMag = horizontal.magnitude;
        }

        float angleDeg = Mathf.Abs(Mathf.Atan2(aim.y, horizMag) * Mathf.Rad2Deg);

        if (angleDeg <= maxDegrees)
        {
            return aim;
        }

        float sign = Mathf.Sign(aim.y);
        float constrainedRad = maxDegrees * Mathf.Deg2Rad;

        var newDir = (horizontal.normalized * Mathf.Cos(constrainedRad)) +
                     (Vector3.up * Mathf.Sin(constrainedRad) * sign);

        return newDir.normalized;
    }

    private bool TryFindSpawnPointInWater(Vector3 origin, Vector3 aimDir, GameObject waterObject, Collider waterCollider, out Vector3 spawn)
    {
        spawn = Vector3.zero;

        // The pond can end before the world cast reaches its first sample.
        const float pondStep = 0.25f;
        var isHideoutPond = waterObject.GetComponentInParent<HideoutBuilding>()?.BuildingId == HideoutBuildingEnum.FishingPond;
        var start = isHideoutPond ? pondStep : Mathf.Clamp(_preferredCastDistance, _minCastDistance, _maxCastDistance);
        var step = isHideoutPond ? pondStep : _castDistanceStep;
        var bounds = waterCollider.bounds;

        Debug.Log($"TryFindSpawnPointInWater: bounds.min.y={bounds.min.y:F3}, bounds.max.y={bounds.max.y:F3}, startD={start}, maxD={_maxCastDistance}");

        for (float d = start; d <= _maxCastDistance; d += step)
        {
            var candidate = origin + aimDir * d;
            var rayStart = candidate + Vector3.up * _verticalRaycastHeight;
            var rayLength = _verticalRaycastHeight + _verticalRaycastDepth;
            var downRay = new Ray(rayStart, Vector3.down);

            if (waterCollider.Raycast(downRay, out RaycastHit waterHit, rayLength))
            {
                bool insideXZ = IsPointInsideBoundsHorizontalXZ(waterHit.point, bounds);

                bool withinY = waterHit.point.y <= bounds.max.y + 0.15f &&
                               waterHit.point.y >= bounds.min.y - 0.15f;

                Debug.Log($"TryFindSpawnPointInWater: d={d:F2} candidate={candidate} -> waterCollider.Raycast HIT point={waterHit.point} insideXZ={insideXZ} withinY={withinY}");

                if (insideXZ && withinY)
                {
                    float y = Mathf.Min(waterHit.point.y, bounds.max.y) + _baitSurfaceOffset;
                    spawn = new Vector3(waterHit.point.x, y, waterHit.point.z);
                    Debug.Log($"TryFindSpawnPointInWater: accepted spawn={spawn} (waterCollider.Raycast)");

                    return true;
                }

                continue;
            }
        }

        if (Physics.SphereCast(origin + Vector3.up * 0.5f, 0.25f, aimDir, out RaycastHit sphereHit, _maxCastDistance) && IsColliderPartOfWater(sphereHit.collider, waterObject.transform))
        {
            var pt = sphereHit.point;
            float y = Mathf.Min(pt.y, bounds.max.y) + _baitSurfaceOffset;
            spawn = new Vector3(pt.x, y, pt.z);

            return true;
        }

        Debug.Log("TryFindSpawnPointInWater: no valid spawn found");

        return false;
    }

    private bool IsColliderPartOfWater(Collider collider, Transform waterTransform)
    {
        if (collider == null || waterTransform == null)
        {
            return false;
        }

        var transform = collider.transform;

        while (transform != null)
        {
            if (transform == waterTransform)
            {
                return true;
            }

            transform = transform.parent;
        }

        return false;
    }

    private void SetFishingRodActive(bool value)
    {
        _fishingRod.SetActive(value);
    }

    private void OnRodActiveChanged(bool prev, bool next)
    {
        SetFishingRodActive(next);

        if (IsOwner)
        {
            ToggleLine(next);
        }
    }

    private bool IsPointInsideBoundsHorizontalXZ(Vector3 point, Bounds bounds)
    {
        return point.x >= bounds.min.x - 0.01f && point.x <= bounds.max.x + 0.01f
            && point.z >= bounds.min.z - 0.01f && point.z <= bounds.max.z + 0.01f;
    }

    public override void OnNetworkDespawn()
    {
        _spawnCancellation?.Cancel();
        _spawnCancellation?.Dispose();
        _spawnCancellation = null;
        _isCasting = false;

        if (IsServer && _bait != null)
        {
            DespawnBait();
        }

        _baitVersion++;
        _bait = null;
        ToggleLine(false);

        _active.OnValueChanged -= OnRodActiveChanged;
        base.OnNetworkDespawn();
    }

    public override void OnDestroy()
    {
        _spawnCancellation?.Cancel();
        _spawnCancellation?.Dispose();
        _spawnCancellation = null;

        base.OnDestroy();
    }

    [ClientRpc]
    private void FishingRejectedClientRpc(bool toolMissing, ClientRpcParams rpcParams = default)
    {
        if (_isCasting)
        {
            InterruptCast();
        }

        if (toolMissing)
        {
            GatheringTools.ShowFailure(ExperienceTypeEnum.Fishing);
        }
    }

    [ClientRpc]
    private void NotifyBaitSpawnedClientRpc(NetworkObjectReference networkObjectRef, float duration)
    {
        if (networkObjectRef.TryGet(out var networkObject))
        {
            _bait = networkObject.gameObject;
            ToggleLine(true);

            if (IsOwner && _isCasting)
            {
                _castTime = duration;
                _castTimer = duration;
            }
        }
    }

    [ClientRpc]
    private void NotifyBaitDespawnedClientRpc()
    {
        ToggleLine(false);
        _bait = null;
    }

    private void DrawSagLine()
    {
        var tipPosition = _tip.position;
        var baitPosition = _bait.transform.position;
        var segments = _lineSegments;

        segments = Mathf.Max(2, segments);

        if (_line.positionCount != segments + 1)
        {
            _line.positionCount = segments + 1;
        }

        float dist = Vector3.Distance(tipPosition, baitPosition);

        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector3 p = Vector3.Lerp(tipPosition, baitPosition, t);

            float parabola = 1f - Mathf.Pow(2f * t - 1f, 2f);
            p += Vector3.down * (_sagAmount * dist * parabola);

            _line.SetPosition(i, p);
        }
    }

    private void ToggleLine(bool enable)
    {
        if (enable)
        {
            _line.widthMultiplier = _lineWidth;

            var tipPosition = _tip.position;

            _line.positionCount = _lineSegments + 1;

            for (int i = 0; i <= _lineSegments; i++)
            {
                _line.SetPosition(i, tipPosition);
            }

            return;
        }

        _line.positionCount = 0;
    }
}
}
