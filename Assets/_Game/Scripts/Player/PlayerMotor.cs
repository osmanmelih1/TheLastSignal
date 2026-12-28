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

        [Header("Shot without aim")]
        [Tooltip("Seconds the body keeps facing the view after a shot from the hip. It only turns the model: the shot never waits, and movement and camera stay as they are. 0: the body stays with the feet.")]
        [SerializeField, Min(0f)] private float shotFacingSeconds = 1f;
        [SerializeField, Min(0f)] private float shotTurnSpeed = 1080f;
        [Tooltip("Seconds the pistol needs to come up to the view, and to go down again.")]
        [SerializeField, Min(0.01f)] private float shotRaiseSeconds = 0.1f, shotLowerSeconds = 0.35f;

        [Header("Crouch")]
        [SerializeField, Min(0.1f)] private float crouchSpeed = 1.65f;
        [SerializeField, Min(0.8f)] private float crouchHeight = 1.3f;

        [Header("Jump")]
        [SerializeField, Min(0f)] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -20f;

        [Header("Ground")]
        [Tooltip("Layers that can support the player. Exclude Player and Enemy so characters never count as floor.")]
        [SerializeField] private LayerMask groundMask = Physics.DefaultRaycastLayers;
        [Tooltip("Non-floor colliders the player must not rest on (Enemy heads, Ignore Raycast no-stand caps). " +
                 "Standing on one pushes the player off sideways, so NPC heads and equipment tops are no safe perch.")]
        [SerializeField] private LayerMask noStandMask = (1 << 2) | (1 << 7);
        [SerializeField, Min(0f)] private float pushOffSpeed = 4.5f;

        private const float GroundStickSpeed = 2f;
        private CharacterController controller;
        private Combat.AxeMelee axe;
        private Combat.Weapon weapon;
        private Inventory inventory;
        private PlayerStamina stamina;
        private PlayerCamera view;
        private float facesShotUntil;
        private InputAction move;
        private InputAction sprint;
        private InputAction jump, crouch;
        private float standingHeight;
        private Vector3 standingCenter, visualScale, visualPosition;
        /// <summary>The placeholder capsule, or null once a real model with an Animator stands below the Visual.</summary>
        internal MeshRenderer CapsuleRenderer { get; private set; }
        internal Transform Visual => visual;
        /// <summary>World box of the body as the controller has it, standing or crouching.</summary>
        internal Bounds BodyBounds => new(transform.TransformPoint(controller.center),
            new Vector3(controller.radius * 2f, controller.height, controller.radius * 2f));
        private readonly Collider[] headroom = new Collider[12];
        private Vector3 planarVelocity;
        private float verticalSpeed;
        private bool inputEnabled = true;
        private Vector3 coast, pushWay;
        private float pushing, openUntil, heldSince, heldLast = -1f, heldAt;
        private readonly System.Collections.Generic.List<Collider> letThrough = new();
        private float coastSeconds, coastLeft;

        // Read-only movement state for animation, footstep noise and NPC tests.
        public bool IsGrounded { get; private set; }
        /// <summary>Horizontal velocity the controller actually achieved last frame, after collisions.</summary>
        public Vector3 PlanarVelocity { get; private set; }
        public float PlanarSpeed => PlanarVelocity.magnitude;
        /// <summary>True while sprint is allowed, held with movement input and there is breath for it.</summary>
        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        /// <summary>
        /// 0..1: how far the pistol is raised to the view by a shot without aim. Models use it like PlayerCamera.AimWeight;
        /// the camera itself does not know it, so a shot from the hip changes neither distance, lens nor shoulder.
        /// </summary>
        public float ShotWeight { get; private set; }
        /// <summary>Degrees between the body and the heading of the view.</summary>
        internal float OffView => visual && view ? Mathf.Abs(Mathf.DeltaAngle(visual.eulerAngles.y, view.Yaw)) : 0f;
        internal float HeightReduction => IsCrouching ? standingHeight - controller.height : 0f;
        public float CrouchSpeed => crouchSpeed;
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
            axe = GetComponent<Combat.AxeMelee>();
            weapon = GetComponent<Combat.Weapon>();
            inventory = GetComponent<Inventory>();
            stamina = GetComponent<PlayerStamina>();
            view = GetComponent<PlayerCamera>();
            if (!controller || !cameraTarget || !visual || visual == transform ||
                visual == cameraTarget || cameraTarget.IsChildOf(visual))
            {
                Debug.LogError("PlayerMotor requires a CharacterController and separate Visual and CameraTarget transforms.", this);
                enabled = false;
                return;
            }

            standingHeight = controller.height;
            standingCenter = controller.center;
            visualScale = visual.localScale;
            visualPosition = visual.localPosition;
            // Only resize the current primitive. Future rigs own their pose through IsCrouching.
            if (visual.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh &&
                mesh.sharedMesh.name == "Capsule" && !visual.GetComponentInChildren<Animator>(true))
                CapsuleRenderer = visual.GetComponent<MeshRenderer>();
        }

        private void OnEnable()
        {
            if (weapon) weapon.OnFired += FaceShot;
            var actions = InputSystem.actions;
            move = actions?.FindAction("Player/Move");
            sprint = actions?.FindAction("Player/Sprint");
            jump = actions?.FindAction("Player/Jump");
            crouch = actions?.FindAction("Player/Crouch");
            if (move == null || sprint == null || jump == null || crouch == null)
            {
                Debug.LogError("PlayerMotor requires Player/Move, Sprint, Jump and Crouch actions.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (weapon) weapon.OnFired -= FaceShot;
            facesShotUntil = ShotWeight = 0f;
        }

        private void FaceShot() => facesShotUntil = Time.time + shotFacingSeconds;

        // The game state owns input permission. The project owns the shared actions.
        public void SetInputEnabled(bool value)
        {
            inputEnabled = value;
            if (!value)
            {
                planarVelocity = Vector3.zero;
                IsSprinting = false;
                coastLeft = 0f;
            }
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
            coastLeft = 0f;
            verticalSpeed = 0f;
            PlanarVelocity = Vector3.zero;
            IsSprinting = false;
            facesShotUntil = ShotWeight = 0f;
            if (visual)
                visual.rotation = Quaternion.Euler(0f, worldYaw, 0f);
            var playerCamera = GetComponent<PlayerCamera>();
            if (playerCamera)
                playerCamera.SetYaw(worldYaw);
        }

        /// <summary>
        /// A cutscene ends in the middle of a step: the body walks out at this pace and comes to rest by itself. The first
        /// input of the player ends it at once.
        /// </summary>
        internal void Coast(Vector3 velocity, float seconds)
        {
            coast = planarVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            coastSeconds = coastLeft = Mathf.Max(0.01f, seconds);
        }

        /// <summary>Only for a cutscene that has switched the controller off: feet and the way the model looks.</summary>
        internal void PoseForShot(Pose feet)
        {
            transform.position = feet.position;
            if (visual) visual.rotation = feet.rotation;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // The pause request can arrive after Unity has calculated this frame's delta.
            if (Time.timeScale <= 0f || dt <= 0f || !controller || !controller.enabled || !cameraTarget || !visual)
                return;

            if (inputEnabled && crouch.enabled && crouch.WasPressedThisFrame() &&
                (IsCrouching ? CanStand() : controller.isGrounded))
                SetCrouching(!IsCrouching);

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
                    verticalSpeed = supported && inputEnabled && !IsCrouching && jumpPressed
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
                    // Resting on a character or a no-stand cap: the contact is flat or rounded, so the slide above
                    // is close to zero. Push away from the collider centre until the player drops off it.
                    if (TryGetNoStandContact(out Vector3 away))
                    {
                        velocity = PushOff(away);
                        // Between two enemies and a wall no push helps. Who does not get down in half a second sinks past them.
                        if (Time.time - heldLast > 0.3f || transform.position.y < heldAt - 0.2f)
                        {
                            heldSince = Time.time;
                            heldAt = transform.position.y;
                        }
                        heldLast = Time.time;
                        if (Time.time - heldSince > 0.5f) LetThrough();
                    }
                    else
                        pushing = 0f;
                }
            }
            else if (!controller.isGrounded)
                pushing = 0f;

            // Integrate at the average vertical speed so jump height is stable across frame rates.
            float verticalDistance = (verticalSpeed + 0.5f * gravity * dt) * dt;
            verticalSpeed += gravity * dt;
            CollisionFlags hits = controller.Move(velocity * dt + Vector3.up * verticalDistance);

            if ((hits & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
                verticalSpeed = 0f;

            if (letThrough.Count > 0) CloseBehind();
            IsGrounded = controller.isGrounded;
            Vector3 achieved = controller.velocity;
            achieved.y = 0f;
            PlanarVelocity = achieved;
        }

        private bool CanStand()
        {
            // Only test the volume swept by the upper hemisphere. The lower one already
            // touches the ground and would reject standing on stairs and slopes.
            Vector3 top = transform.TransformPoint(standingCenter) +
                          Vector3.up * (standingHeight * 0.5f - controller.radius);
            int count = Physics.OverlapCapsuleNonAlloc(top - Vector3.up * HeightReduction, top,
                controller.radius, headroom, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count == headroom.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var other = headroom[i];
                if (!other.transform.IsChildOf(transform) &&
                    !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer) &&
                    !Physics.GetIgnoreCollision(controller, other))
                    return false;
            }
            return true;
        }

        private void SetCrouching(bool value)
        {
            float height = value ? Mathf.Clamp(crouchHeight, controller.radius * 2f, standingHeight) : standingHeight;
            Vector3 drop = Vector3.up * ((standingHeight - height) * 0.5f);
            controller.height = height;
            controller.center = standingCenter - drop;
            IsCrouching = value;
            if (value) planarVelocity = Vector3.ClampMagnitude(planarVelocity, crouchSpeed);
            if (!CapsuleRenderer) return;
            visual.localPosition = visualPosition - drop;
            visual.localScale = Vector3.Scale(visualScale, new Vector3(1f, height / standingHeight, 1f));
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

        private bool TryGetNoStandContact(out Vector3 away)
        {
            away = Vector3.zero;
            float radius = controller.radius;
            float skin = controller.skinWidth;
            Vector3 foot = transform.TransformPoint(controller.center)
                - Vector3.up * (controller.height * 0.5f - radius);
            if (!Physics.SphereCast(foot + Vector3.up * 0.1f, radius * 0.95f, Vector3.down, out RaycastHit hit,
                    0.2f + skin * 2f, noStandMask & ~groundMask, QueryTriggerInteraction.Ignore) ||
                hit.transform.IsChildOf(transform))
            {
                // Half way off the head the foot leans against a shoulder: too far to the side for the cast above, but still
                // enough for the controller to rest on. Whatever touches the round of the foot there counts as well.
                int count = Physics.OverlapSphereNonAlloc(foot, radius + skin * 2f, headroom, noStandMask & ~groundMask, QueryTriggerInteraction.Ignore);
                Collider beside = null;
                for (int i = 0; i < count && !beside; i++)
                    if (!headroom[i].transform.IsChildOf(transform) && !letThrough.Contains(headroom[i]))
                        beside = headroom[i];
                if (!beside)
                    return false;
                away = transform.position - beside.bounds.center;
            }
            else
                away = transform.position - hit.collider.bounds.center;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = visual ? -visual.forward : -transform.forward;
            away.y = 0f;
            away.Normalize();
            return true;
        }

        // Straight away from the middle of the head may be a wall, or a second head behind the first one. The player would
        // press against it for good. So the push takes the way that is free, stays on it while it is, and leaves the
        // player's own steps out: walking against the push must not hold the balance.
        private Vector3 PushOff(Vector3 away)
        {
            if (pushing <= 0f || !Leads(pushWay))
            {
                pushWay = away;
                for (int i = 1; i < 12 && !Leads(pushWay); i++)
                    pushWay = Quaternion.AngleAxis(30f * ((i + 1) / 2) * (i % 2 == 0 ? 1f : -1f), Vector3.up) * away;
                if (!Leads(pushWay)) pushWay = away;
            }
            pushing = 1f;
            return pushWay * pushOffSpeed;
        }

        private void LetThrough()
        {
            Vector3 middle = transform.TransformPoint(controller.center), half = Vector3.up * (controller.height * 0.5f - controller.radius);
            int count = Physics.OverlapCapsuleNonAlloc(middle - half, middle + half, controller.radius + controller.skinWidth * 3f, headroom, noStandMask & ~groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                // Only characters. The caps on cars and lorries stay solid.
                if (headroom[i].transform.IsChildOf(transform) || letThrough.Contains(headroom[i]) || !headroom[i].GetComponentInParent<UnityEngine.AI.NavMeshAgent>()) continue;
                Physics.IgnoreCollision(controller, headroom[i], true);
                letThrough.Add(headroom[i]);
            }
            openUntil = Time.time + 0.4f; // resting on top does not overlap yet, the fall has to begin first
        }

        // As soon as they are apart again, the enemy is solid for the player as before.
        private void CloseBehind()
        {
            if (Time.time < openUntil) return;
            for (int i = letThrough.Count - 1; i >= 0; i--)
            {
                Collider other = letThrough[i];
                if (other && other.enabled && other.gameObject.activeInHierarchy && Physics.ComputePenetration(controller, transform.position, transform.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out _))
                    continue;
                if (other) Physics.IgnoreCollision(controller, other, false);
                letThrough.RemoveAt(i);
            }
        }

        // One body width further there is room for the player, and nobody's head to land on again.
        private bool Leads(Vector3 way)
        {
            float radius = controller.radius;
            Vector3 middle = transform.TransformPoint(controller.center), half = Vector3.up * (controller.height * 0.5f - radius);
            Vector3 low = middle - half + Vector3.up * 0.15f, high = middle + half;
            if (Physics.CapsuleCast(low, high, radius * 0.9f, way, radius * 2.2f, groundMask, QueryTriggerInteraction.Ignore))
                return false;
            // Another enemy in the way, for instance between this one and a wall. The one stood on touches already and does not count.
            if (Physics.SphereCast(low - way * (radius * 0.3f), radius * 0.6f, way, out RaycastHit other, radius * 2.5f, noStandMask & ~groundMask, QueryTriggerInteraction.Ignore) &&
                !other.transform.IsChildOf(transform))
                return false;
            return !Physics.CheckSphere(low + way * (radius * 2.2f), radius * 0.6f, noStandMask & ~groundMask, QueryTriggerInteraction.Ignore);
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
            sprintHeld &= !IsCrouching;
            // Keys, gamepad and test driver all pass here, so nothing runs without breath.
            bool runs = inputEnabled && sprintHeld && input.sqrMagnitude > 0.01f;
            IsSprinting = stamina ? stamina.Step(runs, PlanarSpeed > 0.3f, dt) : runs;
            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 desired = (right * input.x + forward * input.y) * speed;
            if (coastLeft > 0f)
            {
                coastLeft = input.sqrMagnitude > 0.0001f ? 0f : coastLeft - dt;
                if (coastLeft > 0f) desired = coast * (coastLeft / coastSeconds);
            }
            float rate = desired.sqrMagnitude < planarVelocity.sqrMagnitude ? deceleration : acceleration;
            planarVelocity = Vector3.MoveTowards(planarVelocity, desired, rate * dt);

            // Turn the visual into the swing or the aimed view without steering movement or the camera. Only the heading
            // is used: the pitch of the view belongs to the upper body of a rigged model, never to the Visual.
            bool swinging = axe && axe.IsSwinging, aiming = view && view.IsAiming, shot = UpdateShotFacing(swinging, dt);
            Vector3 facingDirection = swinging ? Vector3.ProjectOnPlane(axe.Direction, Vector3.up)
                : aiming || shot ? forward : planarVelocity;
            if (facingDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion facing = Quaternion.LookRotation(facingDirection);
                // Quickly into the shot, softly back to the feet.
                float turnSpeed = shot ? Mathf.Max(rotationSpeed, shotTurnSpeed)
                    : ShotWeight > 0f && !swinging && !aiming ? rotationSpeed * 0.6f : rotationSpeed;
                visual.rotation = Quaternion.RotateTowards(visual.rotation, facing, turnSpeed * dt);
            }
        }

        // The shot goes to the crosshair at once, wherever the feet run. For a moment the body follows it. Whatever takes
        // the pistol away or shows something else than the heading ends that moment.
        private bool UpdateShotFacing(bool swinging, float dt)
        {
            if (!inputEnabled || swinging || !view || view.FreeLooking || !weapon || weapon.IsReloading ||
                !inventory || !inventory.PistolEquipped)
                facesShotUntil = 0f;
            bool shot = Time.time < facesShotUntil;
            // The arm comes up as the body comes round, so the back never twists towards something behind it.
            float raised = shot ? Mathf.InverseLerp(120f, 45f, OffView) : 0f;
            ShotWeight = Mathf.MoveTowards(ShotWeight, raised, dt / (raised > ShotWeight ? shotRaiseSeconds : shotLowerSeconds));
            return shot;
        }
    }
}
