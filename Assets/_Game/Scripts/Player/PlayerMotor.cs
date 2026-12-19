using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private Transform cameraTarget;
        [SerializeField] private Transform visual;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float walkSpeed = 3.5f;
        [SerializeField, Min(0f)] private float sprintSpeed = 6f;
        [SerializeField, Min(0.01f)] private float acceleration = 15f;
        [SerializeField, Min(0.01f)] private float deceleration = 20f;
        [SerializeField, Min(0f)] private float rotationSpeed = 720f;

        [Header("Jump")]
        [SerializeField, Min(0f)] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -20f;

        [Header("Ground")]
        [Tooltip("Layers that can support the player. Exclude Player and Enemy so characters never count as floor.")]
        [SerializeField] private LayerMask groundMask = Physics.DefaultRaycastLayers;

        private const float GroundStickSpeed = 2f;
        private CharacterController controller;
        private InputAction move;
        private InputAction sprint;
        private InputAction jump;
        private Vector3 planarVelocity;
        private float verticalSpeed;
        private bool inputEnabled = true;

        // Read-only movement state for animation, footstep noise and NPC tests.
        public bool IsGrounded { get; private set; }
        /// <summary>Horizontal velocity the controller actually achieved last frame, after collisions.</summary>
        public Vector3 PlanarVelocity { get; private set; }
        public float PlanarSpeed => PlanarVelocity.magnitude;
        /// <summary>True while sprint is held with movement input.</summary>
        public bool IsSprinting { get; private set; }
        public float WalkSpeed => walkSpeed;
        public float SprintSpeed => sprintSpeed;
        public LayerMask GroundMask => groundMask;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Automated test hooks (Tests/E2E). Compiled only in the Editor and development builds, so release
        // builds read the device actions alone.

        /// <summary>
        /// Movement input from an automated test driver. When set it replaces the Player/Move action; the motor,
        /// physics and input permission work exactly as for device input.
        /// </summary>
        public Vector2? ScriptedMove { get; set; }
        /// <summary>Sprint input from an automated test driver, added to the Player/Sprint action.</summary>
        public bool ScriptedSprint { get; set; }
        private bool scriptedJump;

        /// <summary>Presses jump once for an automated test driver; used the next time the player stands on ground.</summary>
        public void RequestScriptedJump() => scriptedJump = true;
#endif

        private void OnValidate()
        {
            gravity = Mathf.Min(gravity, -0.01f);
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            var actions = InputSystem.actions;
            move = actions?.FindAction("Player/Move");
            sprint = actions?.FindAction("Player/Sprint");
            jump = actions?.FindAction("Player/Jump");

            if (!controller || !cameraTarget || !visual || visual == transform ||
                visual == cameraTarget || cameraTarget.IsChildOf(visual) ||
                move == null || sprint == null || jump == null)
            {
                Debug.LogError("PlayerMotor requires a CharacterController, separate Visual and CameraTarget transforms and Player/Move, Sprint and Jump actions.", this);
                enabled = false;
            }
        }

        // The game state owns input permission. The project owns the shared actions.
        public void SetInputEnabled(bool value)
        {
            inputEnabled = value;
            if (!value)
                planarVelocity = Vector3.zero;
        }

        /// <summary>
        /// Moves the player instantly, for spawns, checkpoints and restarts. Clears all momentum so the
        /// controller does not carry a fall or run into the new position.
        /// </summary>
        public void Teleport(Vector3 position, float worldYaw)
        {
            if (!controller)
                controller = GetComponent<CharacterController>();
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.position = position;
            controller.enabled = wasEnabled;
            Physics.SyncTransforms();

            planarVelocity = Vector3.zero;
            verticalSpeed = 0f;
            PlanarVelocity = Vector3.zero;
            IsSprinting = false;
            if (visual)
                visual.rotation = Quaternion.Euler(0f, worldYaw, 0f);
            var playerCamera = GetComponent<PlayerCamera>();
            if (playerCamera)
                playerCamera.SetYaw(worldYaw);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // The pause request can arrive after Unity has calculated this frame's delta.
            if (Time.timeScale <= 0f || dt <= 0f || !controller || !controller.enabled || !cameraTarget || !visual)
                return;

            UpdatePlanarVelocity(dt);
            Vector3 velocity = planarVelocity;
            if (controller.isGrounded && verticalSpeed <= 0f)
            {
                bool supported = HasFootSupport(out Vector3 edgeNormal);
                // Let the controller finish stepping up while the foot centre is still behind the lip.
                bool climbing = controller.velocity.y > 0f && Vector3.Dot(planarVelocity, edgeNormal) < 0f;
                if (supported || climbing)
                {
                    bool jumpPressed = jump.enabled && jump.WasPressedThisFrame();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    jumpPressed |= scriptedJump;
                    scriptedJump = false;
#endif
                    verticalSpeed = supported && inputEnabled && jumpPressed
                        ? Mathf.Sqrt(-2f * gravity * jumpHeight)
                        : -GroundStickSpeed;
                }
                else
                {
                    // Discard the part of the previous fall that the collision blocked.
                    verticalSpeed = Mathf.Max(verticalSpeed, Mathf.Min(controller.velocity.y, -GroundStickSpeed));
                    // A downward Move alone can stay blocked by the rounded foot on a lip.
                    // Use only the horizontal part of the fall along the contact plane.
                    Vector3 slide = Vector3.ProjectOnPlane(Vector3.down, edgeNormal);
                    slide.y = 0f;
                    velocity += slide * Mathf.Min(-verticalSpeed, GroundStickSpeed);
                }
            }

            // Integrate at the average vertical speed so jump height is stable across frame rates.
            float verticalDistance = (verticalSpeed + 0.5f * gravity * dt) * dt;
            verticalSpeed += gravity * dt;
            CollisionFlags hits = controller.Move(velocity * dt + Vector3.up * verticalDistance);

            if ((hits & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
                verticalSpeed = 0f;

            IsGrounded = controller.isGrounded;
            Vector3 achieved = controller.velocity;
            achieved.y = 0f;
            PlanarVelocity = achieved;
        }

        private bool HasFootSupport(out Vector3 edgeNormal)
        {
            // Below includes contacts anywhere on the lower hemisphere. Check the centre
            // separately, allowing a skin-width margin for seams between walkable surfaces.
            float radius = controller.radius;
            float skin = controller.skinWidth;
            Vector3 foot = transform.TransformPoint(controller.center)
                - Vector3.up * (controller.height * 0.5f - radius);
            float minUp = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
            edgeNormal = Vector3.zero;
            if (Physics.SphereCast(foot, skin, Vector3.down, out RaycastHit support,
                    radius * 2f, groundMask, QueryTriggerInteraction.Ignore)
                && support.normal.y >= minUp && support.distance * support.normal.y <= radius + skin)
                return true;

            // Only probe the full capsule width when the centre lacks support.
            if (Physics.SphereCast(foot + Vector3.up * radius, radius + skin, Vector3.down,
                    out RaycastHit edge, radius + skin, groundMask, QueryTriggerInteraction.Ignore))
                edgeNormal = edge.normal;
            return false;
        }

        private void UpdatePlanarVelocity(float dt)
        {
            Vector2 raw = move.ReadValue<Vector2>();
            bool sprintHeld = sprint.IsPressed();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ScriptedMove.HasValue)
                raw = ScriptedMove.Value;
            sprintHeld |= ScriptedSprint;
#endif
            Vector2 input = inputEnabled ? Vector2.ClampMagnitude(raw, 1f) : Vector2.zero;
            Vector3 forward = Vector3.ProjectOnPlane(cameraTarget.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float speed = inputEnabled && sprintHeld ? sprintSpeed : walkSpeed;
            IsSprinting = inputEnabled && sprintHeld && input.sqrMagnitude > 0.01f;
            Vector3 desired = (right * input.x + forward * input.y) * speed;
            float rate = desired.sqrMagnitude < planarVelocity.sqrMagnitude ? deceleration : acceleration;
            planarVelocity = Vector3.MoveTowards(planarVelocity, desired, rate * dt);

            if (planarVelocity.sqrMagnitude > 0.0001f)
            {
                Quaternion facing = Quaternion.LookRotation(planarVelocity);
                visual.rotation = Quaternion.RotateTowards(visual.rotation, facing, rotationSpeed * dt);
            }
        }
    }
}
