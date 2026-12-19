using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Player
{
    // Publish the current heading before PlayerMotor.Update and Cinemachine's LateUpdate.
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PlayerCamera : MonoBehaviour
    {
        [SerializeField] private Transform cameraTarget;
        [SerializeField, Min(0f), Tooltip("Degrees per pixel of pointer movement.")]
        private float mouseSensitivity = 0.12f;
        [SerializeField, Min(0f), Tooltip("Degrees per second at full stick deflection.")]
        private float stickSensitivity = 180f;
        [SerializeField, Range(-89f, 89f)] private float minPitch = -35f;
        [SerializeField, Range(-89f, 89f)] private float maxPitch = 65f;

        private InputAction look;
        private float yaw;
        private float pitch;
        private bool inputEnabled = true;
        private bool cursorReleased;

        public Transform CameraTarget => cameraTarget;
        /// <summary>
        /// When true, Escape releases the cursor. A GameSession turns this off because it owns Escape for pause.
        /// </summary>
        public bool EscapeReleasesCursor { get; set; } = true;
        public bool GameplayInputReady { get; private set; }

        private void OnValidate()
        {
            maxPitch = Mathf.Max(minPitch, maxPitch);
        }

        private void Awake()
        {
            look = InputSystem.actions?.FindAction("Player/Look");
            if (!cameraTarget || cameraTarget == transform || look == null)
            {
                Debug.LogError("PlayerCamera requires a separate CameraTarget and the Player/Look action.", this);
                enabled = false;
                return;
            }

            Vector3 angles = cameraTarget.eulerAngles;
            yaw = angles.y;
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), minPitch, maxPitch);
        }

        public void SetInputEnabled(bool value)
        {
            // Resuming gameplay takes ownership of the cursor after an Escape release.
            if (value && !inputEnabled)
                cursorReleased = false;

            inputEnabled = value;
            if (isActiveAndEnabled)
                SetCursorLocked(CanLook && !cursorReleased);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Sets the view direction, for automated test drivers (Tests/E2E) that aim like a mouse would.</summary>
        public void SetLook(float worldYaw, float worldPitch)
        {
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, worldPitch), minPitch, maxPitch);
            SetYaw(worldYaw);
        }
#endif

        /// <summary>Points the camera along a world yaw, for spawns and teleports.</summary>
        public void SetYaw(float worldYaw)
        {
            yaw = Mathf.Repeat(worldYaw, 360f);
            if (cameraTarget)
                cameraTarget.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        private bool CanLook => inputEnabled && Time.timeScale > 0f && Application.isFocused;

        private void OnEnable() => SetCursorLocked(CanLook && !cursorReleased);
        private void OnDisable()
        {
            GameplayInputReady = false;
            SetCursorLocked(false);
        }

        private void Update()
        {
            GameplayInputReady = false;
            if (!cameraTarget)
            {
                enabled = false;
                return;
            }

            if (!CanLook)
            {
                SetCursorLocked(false);
                return;
            }

            bool wasReleased = cursorReleased;
            if (EscapeReleasesCursor && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                cursorReleased = true;
            else if (Mouse.current?.leftButton.wasPressedThisFrame == true)
                cursorReleased = false;

            if (wasReleased || cursorReleased || Cursor.lockState != CursorLockMode.Locked)
            {
                // Discard the pointer delta from the frame that recaptures the cursor.
                SetCursorLocked(!cursorReleased);
                return;
            }

            // Only accept gameplay presses on frames that began with control of the cursor.
            GameplayInputReady = true;
            Vector2 input = look.ReadValue<Vector2>();
            // Pointer delta is already accumulated for this frame. A stick supplies a rate.
            float scale = look.activeControl?.device is Pointer
                ? mouseSensitivity * Game.GameSettings.MouseSensitivity
                : stickSensitivity * Time.deltaTime;
            yaw = Mathf.Repeat(yaw + input.x * scale, 360f);
            // In Unity positive X rotation points down, so upward input reduces pitch.
            pitch = Mathf.Clamp(pitch - input.y * scale, minPitch, maxPitch);
            cameraTarget.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        private static void SetCursorLocked(bool locked)
        {
            CursorLockMode mode = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode)
                Cursor.lockState = mode;
            if (Cursor.visible != !locked)
                Cursor.visible = !locked;
        }
    }
}
