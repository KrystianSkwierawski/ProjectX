using System.Collections.Generic;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Shared.UI;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
    public class StarterAssetsInputs : MonoBehaviour
    {
        [Header("Character Input Values")]
        public Vector2 Move
        {
            get
            {
                if (InputFocusUI.IsMovementInputBlocked)
                {
                    return Vector2.zero;
                }

                var move = ManualMove;

                return _autoRun && move.y >= 0f
                    ? Vector2.ClampMagnitude(new Vector2(move.x, 1f), 1f)
                    : move;
            }
        }

        public Vector2 Look => InputFocusUI.IsMovementInputBlocked ? Vector2.zero : _look;
        public bool Jump => !InputFocusUI.IsMovementInputBlocked && (_jump || _keyboardJump);
        public bool Sprint => !InputFocusUI.IsMovementInputBlocked && _sprint;
        public bool Rotate => !InputFocusUI.IsMovementInputBlocked && _rotate;

        private Vector2 ManualMove => _keyboardMove != Vector2.zero ? _keyboardMove : _move;

        private Vector2 _move;
        private Vector2 _keyboardMove;
        private Vector2 _look;
        private bool _jump;
        private bool _keyboardJump;
        private bool _sprint;
        private bool _rotate;
        private bool _autoRun;
#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
        private readonly HashSet<string> _mousePressedOutsideUi = new HashSet<string>();
        private string _jumpBinding;
        private bool _jumpWasHeld;
#endif

        [Header("Movement Settings")]
        public bool AnalogMovement;

        [Header("Mouse Cursor Settings")]
        public bool CursorLocked = true;
        public bool CursorInputForLook = true;

        public void Start()
        {
#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
#endif
            SprintInput(true);
        }

#if ENABLE_INPUT_SYSTEM
        public void OnMove(InputValue value)
        {
            if (_playerInput?.currentControlScheme == "Gamepad")
            {
                MoveInput(value.Get<Vector2>());
            }
        }

        public void OnLook(InputValue value)
        {
            if (CursorInputForLook)
            {
                LookInput(value.Get<Vector2>());
            }
        }

        public void OnJump(InputValue value)
        {
            if (_playerInput?.currentControlScheme == "Gamepad")
            {
                JumpInput(value.isPressed);
            }
        }

        public void OnSprint(InputValue value)
        {
            //SprintInput(value.isPressed);
        }

        public void UpdateKeyboardMouse(GameplayPreferences preferences)
        {
            var keyboard = Keyboard.current;
            var jumpHeld = IsMovementBindingHeld(preferences.JumpKey);
            var movementBlocked = InputFocusUI.IsMovementInputBlocked;

            var right = IsMovementBindingHeld(preferences.MoveRightKey) || keyboard?.rightArrowKey.isPressed == true;
            var left = IsMovementBindingHeld(preferences.MoveLeftKey) || keyboard?.leftArrowKey.isPressed == true;
            var forward = IsMovementBindingHeld(preferences.MoveForwardKey) || keyboard?.upArrowKey.isPressed == true;
            var backward = IsMovementBindingHeld(preferences.MoveBackwardKey) || keyboard?.downArrowKey.isPressed == true;
            _keyboardMove = new Vector2((right ? 1f : 0f) - (left ? 1f : 0f), (forward ? 1f : 0f) - (backward ? 1f : 0f));

            if (_jumpBinding != preferences.JumpKey || !jumpHeld || movementBlocked)
            {
                _keyboardJump = false;
                _jumpBinding = preferences.JumpKey;
            }

            if (jumpHeld && !_jumpWasHeld && !movementBlocked)
            {
                _keyboardJump = true;
            }

            _jumpWasHeld = jumpHeld;
            StopAutoRunIfMovingBackward();
        }

        private bool IsMovementBindingHeld(string binding)
        {
            var control = GameplayShortcuts.GetControl(binding);

            if (!GameplayShortcuts.IsMouseBinding(binding))
            {
                return control?.isPressed == true;
            }

            if (control?.isPressed != true || InputFocusUI.IsMovementInputBlocked)
            {
                _mousePressedOutsideUi.Remove(binding);

                return false;
            }

            if (control.wasPressedThisFrame)
            {
                if (GameplayShortcuts.IsMouseOverUi())
                {
                    _mousePressedOutsideUi.Remove(binding);
                }
                else
                {
                    _mousePressedOutsideUi.Add(binding);
                }
            }

            return _mousePressedOutsideUi.Contains(binding);
        }
#endif

        public void MoveInput(Vector2 newMoveDirection)
        {
            _move = newMoveDirection;

            StopAutoRunIfMovingBackward();
        }

        private void StopAutoRunIfMovingBackward()
        {
            if (_autoRun && ManualMove.y < 0f && !InputFocusUI.IsMovementInputBlocked)
            {
                StopAutoRun();
            }
        }

        public void ToggleAutoRun()
        {
            _autoRun = !_autoRun && ManualMove.y >= 0f;

            Debug.Log($"[AutoRun] Enabled={_autoRun}.", this);
        }

        public void StopAutoRun()
        {
            _autoRun = false;
        }

        public void LookInput(Vector2 newLookDirection)
        {
            _look = newLookDirection;
        }

        public void RotateInput(bool newRotateState)
        {
            _rotate = newRotateState;
        }

        public void JumpInput(bool newJumpState)
        {
            _jump = newJumpState;

            if (!newJumpState)
            {
                _keyboardJump = false;
            }
        }

        public void SprintInput(bool newSprintState)
        {
            _sprint = newSprintState;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                StopAutoRun();
            }

            SetCursorState(CursorLocked);
        }

        private void SetCursorState(bool newState)
        {
            Cursor.lockState = newState ? CursorLockMode.Locked : CursorLockMode.None;
        }
    }
}
