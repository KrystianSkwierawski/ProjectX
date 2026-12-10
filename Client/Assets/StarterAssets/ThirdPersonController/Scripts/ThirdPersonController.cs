using Assets.Scripts.Areas.Character.Mono;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Shared.Mono;
using Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Areas.Shared.UI;
using Assets.Scripts.Areas.Character.Models;




#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM 
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class ThirdPersonController : NetworkBehaviour
    {
        [Header("Player")]
        [Tooltip("Lock speed of the character in m/s")]
        public float LockSpeed = 3f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 5.335f;

        [Tooltip("How fast the character turns to face movement direction")]
        [Range(0.0f, 0.3f)]
        public float RotationSmoothTime = 0.12f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.2f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.50f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Player Grounded")]
        [Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("Cinemachine")]
        [Tooltip("The follow target set in the Cinemachine Virtual Camera that the camera will follow")]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees can you move the camera up")]
        public float TopClamp = 80.0f;

        [Tooltip("How far in degrees can you move the camera down")]
        public float BottomClamp = -30.0f;

        private float _cameraAngleOverride;

        [Tooltip("For locking the camera position on all axis")]
        public bool LockCameraPosition = false;

        private float _cinemachineTargetYaw;
        private float _cinemachineTargetPitch;

        private float _speed;
        private bool _resetMovementVelocity;
        private float _animationBlend;
        private float _targetRotation = 0.0f;
        private float _rotationVelocity;
        private float _verticalVelocity;
        private float _terminalVelocity = 53.0f;

        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;

#if ENABLE_INPUT_SYSTEM 
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        public StarterAssetsInputs Input { get; set; }
        private GameObject _mainCamera;
        private CinemachineVirtualCamera _cinemachineVirtualCamera;
        private TargetSelector _targetSelector;

        [Header("Camera Zoom")]
        [SerializeField] private float _minZoom = 0f;
        [SerializeField] private float _maxZoom = 20f;
        [Tooltip("Camera distance per scroll step (independent of frame rate)")]
        [SerializeField] private float _zoomSpeed = 0.8f;

        [Tooltip("How quickly the camera reaches the requested distance")]
        [Min(0.01f)]
        [SerializeField] private float _zoomResponse = 18f;

        private Cinemachine3rdPersonFollow _thirdPersonFollow;
        private float _currentZoom;
        [SerializeField] private GameObject _geometry;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;

        private Vector3? _lastMousePos = null;

        private bool _orbitPending;
        private bool _isOrbiting;
        private bool _manualTargetCamera;
        private Vector2 _orbitStartPosition;
        private float _orbitMovementYaw;

        private bool IsCameraRotating => Input.Rotate || _isOrbiting;

        private Transform _lockTarget = null;
        [SerializeField] private float _lockLerpSpeed = 6f;

        private bool IsCurrentDeviceMouse
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return _playerInput.currentControlScheme == "KeyboardMouse";
#else
                return false;
#endif
            }
        }

        private void Awake()
        {
            // get a reference to our main camera
            _mainCamera = transform.parent.Find("MainCamera").gameObject;
            _cinemachineVirtualCamera = transform.parent.Find("PlayerFollowCamera").GetComponent<CinemachineVirtualCamera>();
        }

        private void Start()
        {
            _cinemachineTargetYaw = CinemachineCameraTarget.transform.rotation.eulerAngles.y;

            _animator = GetComponent<Animator>();
            _hasAnimator = _animator != null;
            _controller = GetComponent<CharacterController>();
            Input = GetComponent<StarterAssetsInputs>();

            AssignAnimationIDs();

            // reset our timeouts on start
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;

            UnityEngine.Cursor.visible = true;
            UnityEngine.Cursor.lockState = CursorLockMode.None;

            if (IsOwner)
            {
                var audioSource = GetComponent<AudioSource>();
                audioSource.enabled = true;
                AudioManager.Instance.Init(audioSource);

                _thirdPersonFollow = _cinemachineVirtualCamera.GetCinemachineComponent<Cinemachine3rdPersonFollow>();
                _currentZoom = Mathf.Clamp(_thirdPersonFollow.CameraDistance, _minZoom, _maxZoom);
                if (_geometry == null)
                {
                    var visual = transform.Find("DuckVisual") ?? transform.Find("Geometry");
                    _geometry = visual != null ? visual.gameObject : null;
                }

                if (_geometry == null)
                {
                    Debug.LogWarning($"[CameraZoom] Owner {OwnerClientId}: character visual is missing; close-camera hiding is unavailable.", this);
                }

                _targetSelector = GetComponent<TargetSelector>();

                Debug.Log($"[CameraZoom] Initialized for owner {OwnerClientId}: distance={_currentZoom}, range={_minZoom}-{_maxZoom}, step={_zoomSpeed}, response={_zoomResponse}.", this);
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

#if ENABLE_INPUT_SYSTEM
            if (IsClient && IsOwner)
            {
                _playerInput = GetComponent<PlayerInput>();
                _playerInput.enabled = true;
#endif
                _mainCamera.SetActive(true);
                transform.parent.Find("PlayerFollowCamera").gameObject.SetActive(true);
                transform.parent.Find("UI_EventSystem").gameObject.SetActive(true);
                _cinemachineVirtualCamera.Follow = transform.Find("PlayerCameraRoot");
#if ENABLE_INPUT_SYSTEM
            }
#endif
        }

        public override void OnNetworkDespawn()
        {
            Input?.StopAutoRun();

            base.OnNetworkDespawn();
        }

        public void ResetAfterTeleport(Vector3 positionDelta)
        {
            _speed = 0f;
            _resetMovementVelocity = true;
            _animationBlend = 0f;
            _verticalVelocity = 0f;
            _rotationVelocity = 0f;
            _targetRotation = transform.eulerAngles.y;
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;

            Input.StopAutoRun();
            Input.MoveInput(Vector2.zero);
            Input.LookInput(Vector2.zero);
            Input.JumpInput(false);
            Input.RotateInput(false);
            _orbitPending = false;
            _isOrbiting = false;

            _lockTarget = null;
            _cinemachineTargetYaw = transform.eulerAngles.y;
            CinemachineCameraTarget.transform.rotation = Quaternion.Euler(
                _cinemachineTargetPitch + _cameraAngleOverride, _cinemachineTargetYaw, 0f);

            // A portal is a discontinuity, not a movement for the follow camera to damp.
            _cinemachineVirtualCamera.OnTargetObjectWarped(CinemachineCameraTarget.transform, positionDelta);
            _cinemachineVirtualCamera.PreviousStateIsValid = false;
            GroundedCheck();
        }

        private void Update()
        {
            if (!IsOwner || !UserManager.Instance.Characters.ContainsKey(NetworkManager.Singleton.LocalClientId))
            {
                return;
            }

            var allowInput = Application.isFocused && !InputFocusUI.IsMovementInputBlocked;

#if ENABLE_INPUT_SYSTEM
            var preferences = CharacterSettingsManager.Instance.Preferences;
            Input.UpdateKeyboardMouse(preferences);

            if (IsSpawned && IsClient && GameplayShortcuts.WasPressed(preferences.AutoRunKey))
            {
                Input.ToggleAutoRun();
            }

            HandleCameraInput(allowInput, preferences);
#endif

            HandleCusor();

            JumpAndGravity(allowInput);
            GroundedCheck();
            Move(allowInput);

            HandleZoom(allowInput);
        }

        private void HandleCameraInput(bool allowInput, GameplayPreferences preferences)
        {
            var mouse = Mouse.current;

            if (!allowInput || mouse == null)
            {
                Input.RotateInput(false);
                _orbitPending = false;
                _isOrbiting = false;

                return;
            }

            var rotate = GameplayShortcuts.GetControl(preferences.CameraRotateKey);
            Input.RotateInput(rotate?.isPressed == true
                && (Input.Rotate || rotate.wasPressedThisFrame && !GameplayShortcuts.IsMouseOverUi()));

            var orbit = GameplayShortcuts.GetControl(preferences.CameraOrbitKey);

            if (orbit?.isPressed != true)
            {
                _orbitPending = false;
                _isOrbiting = false;

                return;
            }

            if (orbit.wasPressedThisFrame)
            {
                _orbitPending = !GameplayShortcuts.IsMouseOverUi();
                _orbitStartPosition = mouse.position.ReadValue();
            }

            if (Input.Rotate)
            {
                _isOrbiting = false;

                return;
            }

            if (_orbitPending && !_isOrbiting &&
                (mouse.position.ReadValue() - _orbitStartPosition).sqrMagnitude >= 16f)
            {
                // Keep keyboard movement in its original frame while looking around.
                _orbitMovementYaw = _mainCamera.transform.eulerAngles.y;
                _isOrbiting = true;
                _manualTargetCamera = true;
            }
        }

        private void HandleCusor()
        {
            if (IsCameraRotating && Cursor.lockState == CursorLockMode.None)
            {
                if (_lastMousePos == null)
                {
                    _lastMousePos = Mouse.current?.position.ReadValue();
                }

                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.Locked;
            }

            if (!IsCameraRotating && Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;

                if (_lastMousePos.HasValue)
                {
                    Mouse.current?.WarpCursorPosition(_lastMousePos.Value);
                    _lastMousePos = null;
                }
            }
        }

        private void HandleZoom(bool allowInput)
        {
            if (_thirdPersonFollow == null)
            {
                return;
            }

            var mouse = Mouse.current;
            var scroll = allowInput && mouse != null ? mouse.scroll.ReadValue().y : 0f;

            if (scroll != 0f && !IsNotScrollReact())
            {
                // Scroll is an accumulated delta, not a velocity. Do not scale it by frame time.
                _currentZoom = Mathf.Clamp(_currentZoom - scroll * _zoomSpeed, _minZoom, _maxZoom);
            }

            // Continue settling between scroll events, including when the pointer moves over UI.
            var blend = 1f - Mathf.Exp(-_zoomResponse * Time.unscaledDeltaTime);
            var distance = Mathf.Lerp(_thirdPersonFollow.CameraDistance, _currentZoom, blend);

            if (Mathf.Abs(distance - _currentZoom) < 0.001f)
            {
                distance = _currentZoom;
            }

            _thirdPersonFollow.CameraDistance = distance;

            var showGeometry = distance > 0.5f;

            if (_geometry != null && _geometry.activeSelf != showGeometry)
            {
                _geometry.SetActive(showGeometry);
            }
        }

        private bool IsNotScrollReact()
        {
            if (EventSystem.current == null)
            {
                return false;
            }

            var eventData = new PointerEventData(EventSystem.current)
            {
                position = Mouse.current.position.ReadValue()
            };

            var results = new List<RaycastResult>();

            EventSystem.current.RaycastAll(eventData, results);

            return results
                .Where(x => x.gameObject != null)
                .Where(x => x.gameObject.GetComponentInParent<ScrollRect>() != null)
                .Any();
        }

        private void LateUpdate()
        {
            if (!IsOwner || !Application.isFocused || InputFocusUI.IsMovementInputBlocked)
            {
                return;
            }

            CameraRotation();
            RotateCharacterWithCamera();
        }

        private void RotateCharacterWithCamera()
        {
            if (!Input.Rotate || _lockTarget != null || LockCameraPosition)
            {
                return;
            }

            // Steering rotates the character with the camera. Orbiting leaves its heading alone.
            _targetRotation = _cinemachineTargetYaw;
            _rotationVelocity = 0f;
            var cameraRotation = CinemachineCameraTarget.transform.rotation;
            transform.rotation = Quaternion.Euler(0f, _targetRotation, 0f);
            CinemachineCameraTarget.transform.rotation = cameraRotation;
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
        }

        private void GroundedCheck()
        {
            // set sphere position, with offset
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z);
            Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers, QueryTriggerInteraction.Ignore);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        private void CameraRotation()
        {
            if (_manualTargetCamera && _lockTarget != null && Input.Rotate && Input.Look.sqrMagnitude >= _threshold)
            {
                // Manual steering releases camera focus. Combat/gathering own their
                // facing-angle validation and may continue within that tolerance.
                UnlockCamera();
                return;
            }

            if (_lockTarget != null && !_isOrbiting && !_manualTargetCamera)
            {
                if (Input.Rotate && Input.Look.sqrMagnitude >= _threshold)
                {
                    UnlockCamera();

                    return;
                }

                Vector3 origin = CinemachineCameraTarget.transform.position;
                Vector3 dir = (_lockTarget.position - origin).normalized;

                if (dir.sqrMagnitude > 0.0001f)
                {
                    Quaternion desired = Quaternion.LookRotation(dir);

                    // clamp pitch
                    Vector3 e = desired.eulerAngles;
                    float pitch = e.x;

                    if (pitch > 180f)
                    {
                        pitch -= 360f;
                    }

                    pitch = Mathf.Clamp(pitch, BottomClamp, TopClamp);
                    desired = Quaternion.Euler(pitch + _cameraAngleOverride, e.y, 0f);

                    CinemachineCameraTarget.transform.rotation = Quaternion.Slerp(CinemachineCameraTarget.transform.rotation, desired, Time.deltaTime * _lockLerpSpeed);

                    // keep yaw/pitch consistent with current rotation so other code can read them
                    Vector3 cur = CinemachineCameraTarget.transform.rotation.eulerAngles;
                    _cinemachineTargetYaw = cur.y;
                    float curPitch = cur.x;

                    if (curPitch > 180f)
                    {
                        curPitch -= 360f;
                    }

                    _cinemachineTargetPitch = curPitch - _cameraAngleOverride;
                }

                return;
            }

            if (IsCameraRotating && Input.Look.sqrMagnitude >= _threshold && (!LockCameraPosition || _isOrbiting || _manualTargetCamera))
            {
                var preferences = CharacterSettingsManager.Instance.Preferences;
                var sensitivity = preferences.MouseSensitivity / 100f;
                var deltaTimeMultiplier = IsCurrentDeviceMouse ? 1f : Time.deltaTime;
                var pitchDirection = preferences.InvertMouseY ? -1f : 1f;

                _cinemachineTargetYaw += Input.Look.x * sensitivity * deltaTimeMultiplier;
                _cinemachineTargetPitch += Input.Look.y * sensitivity * deltaTimeMultiplier * pitchDirection;
            }

            // clamp our rotations so our values are limited 360 degrees
            _cinemachineTargetYaw = ClampAngle(_cinemachineTargetYaw, float.MinValue, float.MaxValue);
            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

            // Cinemachine will follow this target
            CinemachineCameraTarget.transform.rotation = Quaternion.Euler(_cinemachineTargetPitch + _cameraAngleOverride, _cinemachineTargetYaw, 0.0f);
        }

        private void Move(bool allowInput)
        {
            var moveInput = allowInput ? Input.Move : Vector2.zero;

            // Forward diagonals keep forward speed; backpedaling keeps lock speed.
            // Strafing is slightly faster than backpedaling while free movement is enabled.
            var baseSpeed = LockSpeed;

            if (allowInput && Input.Sprint)
            {
                if (moveInput.y > 0f)
                {
                    baseSpeed = SprintSpeed;
                }
                else if (moveInput.y == 0f && moveInput.x != 0f)
                {
                    baseSpeed = Mathf.Lerp(LockSpeed, SprintSpeed, 0.2f);
                }
            }

            var targetSpeed = UserManager.Instance.Characters[NetworkManager.Singleton.LocalClientId].ApplySpeed(baseSpeed);

            // if there is no input, set the target speed to 0
            if (moveInput == Vector2.zero)
            {
                targetSpeed = 0.0f;
            }

            // a reference to the players current horizontal velocity
            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

            if (_resetMovementVelocity)
            {
                currentHorizontalSpeed = 0f;
                _resetMovementVelocity = false;
            }

            float speedOffset = 0.1f;
            float inputMagnitude = allowInput ? Input.AnalogMovement ? moveInput.magnitude : 1f : 0f;

            // accelerate or decelerate to target speed
            if (!allowInput || moveInput == Vector2.zero)
            {
                // Collision correction is not movement input; never feed it back into idle movement.
                _speed = 0f;
            }
            else if (currentHorizontalSpeed < targetSpeed - speedOffset || currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                // creates curved result rather than a linear one giving a more organic speed change
                // note T in Lerp is clamped, so we don't need to clamp our speed
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude, Time.deltaTime * SpeedChangeRate);

                // round speed to 3 decimal places
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f) _animationBlend = 0f;

            // normalise input direction
            Vector3 inputDirection = new Vector3(moveInput.x, 0.0f, moveInput.y).normalized;

            // When locked on to a target, move relative to the target axis and rotate to face the target.
            if (_lockTarget != null)
            {
                // compute yaw of the vector from player -> target
                Vector3 toTarget = (_lockTarget.position - transform.position);
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude < 0.0001f) toTarget = transform.forward;

                float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

                // smoothly rotate player to face target (so player is oriented toward enemy)
                float rotation = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref _rotationVelocity, RotationSmoothTime);
                transform.rotation = Quaternion.Euler(0.0f, rotation, 0.0f);

                // movement axes relative to target
                Quaternion targetYawRot = Quaternion.Euler(0f, targetYaw, 0f);
                Vector3 forward = targetYawRot * Vector3.forward;
                Vector3 right = targetYawRot * Vector3.right;

                Vector3 moveDir = (right * moveInput.x + forward * moveInput.y);
                if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

                _controller.Move(moveDir * (_speed * Time.deltaTime) + new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

                // update animator
                if (_hasAnimator)
                {
                    _animator.SetFloat(_animIDSpeed, _animationBlend);
                    _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
                }

                return;
            }

            // Movement axes follow actor facing. A/D strafe and S backpedals without
            // turning the actor; RMB steers facing independently in LateUpdate.
            var targetDirection = transform.TransformDirection(inputDirection);

            // move the player
            _controller.Move(targetDirection.normalized * (_speed * Time.deltaTime) + new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        private void JumpAndGravity(bool allowInput)
        {
            if (Grounded)
            {
                HandleGrounded(allowInput);
            }
            else
            {
                HandleAirborne();
            }

            ApplyGravity();
        }

        private void HandleGrounded(bool allowInput)
        {
            // reset the fall timeout timer
            _fallTimeoutDelta = FallTimeout;

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDJump, false);
                _animator.SetBool(_animIDFreeFall, false);
            }

            // stop our velocity dropping infinitely when grounded
            if (_verticalVelocity < 0.0f)
            {
                _verticalVelocity = -2f;
            }

            // Jump
            if (allowInput && Input.Jump && _jumpTimeoutDelta <= 0.0f)
            {
                PerformJump();
            }

            // jump timeout
            if (_jumpTimeoutDelta >= 0.0f)
            {
                _jumpTimeoutDelta -= Time.deltaTime;
            }
        }

        private void PerformJump()
        {
            // the square root of H * -2 * G = how much velocity needed to reach desired height
            _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDJump, true);
            }
        }

        private void HandleAirborne()
        {
            // reset the jump timeout timer
            _jumpTimeoutDelta = JumpTimeout;

            // fall timeout
            if (_fallTimeoutDelta >= 0.0f)
            {
                _fallTimeoutDelta -= Time.deltaTime;
            }
            else if (_hasAnimator)
            {
                // update animator if using character
                _animator.SetBool(_animIDFreeFall, true);
            }

            // if we are not grounded, do not jump
            Input.JumpInput(false);
        }

        private void ApplyGravity()
        {
            // apply gravity over time if under terminal (multiply by delta time twice to linearly speed up over time)
            if (_verticalVelocity < _terminalVelocity)
            {
                _verticalVelocity += Gravity * Time.deltaTime;
            }
        }

        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f) lfAngle += 360f;
            if (lfAngle > 360f) lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.35f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            Gizmos.color = Grounded ? transparentGreen : transparentRed;

            // when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
            Gizmos.DrawSphere(
                new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z),
                GroundedRadius);
        }

        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f && FootstepAudioClips.Length > 0)
            {
                var index = Random.Range(0, FootstepAudioClips.Length);
                AudioManager.PlayEffectAtPoint(FootstepAudioClips[index], transform.TransformPoint(_controller.center), FootstepAudioVolume);
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                AudioManager.PlayEffectAtPoint(LandingAudioClip, transform.TransformPoint(_controller.center), FootstepAudioVolume);
            }
        }

        public void LockCameraToTarget(Transform target, float angleOverride = 10f)
        {
            if (_lockTarget == target && _manualTargetCamera)
            {
                return;
            }

            _manualTargetCamera = false;
            _cameraAngleOverride = angleOverride;
            _lockTarget = target;
            LockCameraPosition = true;

            var origin = CinemachineCameraTarget.transform.position;
            var dir = (target.position - origin).normalized;

            if (dir.sqrMagnitude < 0.0001f)
            {
                return;
            }

            var lookRot = Quaternion.LookRotation(dir);
            _cinemachineTargetYaw = lookRot.eulerAngles.y;
            float pitch = lookRot.eulerAngles.x;

            if (pitch > 180f)
            {
                pitch -= 360f;
            }

            _cinemachineTargetPitch = Mathf.Clamp(pitch, BottomClamp, TopClamp);
            Input.SprintInput(false);
        }

        public void UnlockCamera()
        {
            _manualTargetCamera = false;
            _lockTarget = null;
            LockCameraPosition = false;
            Input.SprintInput(true);
        }
    }
}
