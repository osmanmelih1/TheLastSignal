using TheLastSignal.Combat;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Player
{
    /// <summary>Why the view stands still while the game goes on.</summary>
    public enum ViewHold
    {
        None,
        /// <summary>The cursor stays captured; pointer movement goes to the equipment wheel.</summary>
        Captured,
        /// <summary>The cursor is free for a panel on the screen.</summary>
        Pointer
    }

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

        [Header("Exploration")]
        [SerializeField, Min(1f)] private float hipDistance = 3.5f;
        [SerializeField, Range(30f, 90f)] private float hipFov = 55f;
        [SerializeField, Range(0f, 8f)] private float sprintFovBoost = 2f;
        [SerializeField, Range(0f, 20f), Tooltip("Extra view angle while a wall behind the player holds the camera close.")]
        private float closeWallFovBoost = 14f;
        [SerializeField, Tooltip("Optional replacement for distance, lens, shoulder and height while exploring. Empty: the values above and the shoulder of the scene's camera.")]
        private CameraProfile profile;

        [Header("Shoulder aim")]
        [SerializeField, Min(0.05f)] private float aimSeconds = 0.25f;
        [SerializeField, Range(0.5f, 1f), Tooltip("Aiming lens as a part of the lens that the scene's Cinemachine camera was authored with.")]
        private float aimFovRatio = 0.9f;
        [SerializeField, Min(0.5f)] private float aimDistance = 1.85f;
        [SerializeField, Range(0.3f, 1f), Tooltip("Pointer and stick speed while aiming. Separate from the lens, so framing never changes precision.")]
        private float aimLookScale = 0.8f;
        [SerializeField, Range(0f, 3f)] private float kickDegrees = 1.55f;

        private PlayerMotor motor;
        // The parts of the body this camera has hidden. Lists are reused; nothing is searched while the state holds.
        private readonly System.Collections.Generic.List<Renderer> hiddenParts = new(), foundParts = new();
        // Arms and carried weapons of a real model reach out of the controller's volume. The larger value while hidden
        // keeps the body from flickering at the limit.
        private const float LimbReach = 0.15f, LimbRelease = 0.25f;
        private float standingEye, eyeVelocity;
        private readonly System.Collections.Generic.List<Bounds> visualObstacles = new();
        private float obstructionOffset;
        private InputAction look, aim, freeLook, attack, throwBottle;
        private Weapon weapon;
        private Inventory inventory;
        private CinemachineCamera rig;
        private CinemachineThirdPersonFollow follow;
        private Vector3 hipShoulder;
        private float shoulderSide, sideRequest = float.NaN;
        private float ExploreDistance => profile ? profile.Distance : hipDistance;
        private float ExploreFov => profile ? profile.FieldOfView : hipFov;
        private float ExploreSide => profile ? profile.Shoulder : hipShoulder.x;
        private float aimFov, sprintBlend, closeWallBlend;
        private float aimTime, recoveryVelocity;

        // Arm limit set by chapter doorways. A request lasts one frame, so the arm eases back out by itself.
        private const float ArmInSpeed = 7f, ArmOutSpeed = 3f, SideSpeed = 1.6f;
        // Beside a wall the shoulder comes in early and fast, or the arm would touch the wall for a moment.
        private const float SideInSpeed = 4f, ShoulderSkin = 0.03f, ShoulderAhead = 0.25f, ShortArm = 1.5f;
        private const float LookDownFrom = 15f, LookDownTo = 35f;
        private bool besideWall;
        // A wall starts to widen the lens once it takes a quarter of the arm, and has widened it fully at half the arm.
        private const float WallFrom = 0.745f, WallTo = 0.49f;
        private float armLimit = float.PositiveInfinity;
        private float armRequest = float.PositiveInfinity;

        private float yaw;
        private float pitch;
        private bool inputEnabled = true;
        private bool cursorReleased;
        private ViewHold hold;

        public float AimWeight { get; private set; }
        public float Recoil { get; private set; }
        public Transform CameraTarget => cameraTarget;
        /// <summary>
        /// When true, Escape releases the cursor. A GameSession turns this off because it owns Escape for pause.
        /// </summary>
        public bool EscapeReleasesCursor { get; set; } = true;
        public bool GameplayInputReady { get; private set; }
        /// <summary>True while the pistol or the bottle in the hand is aimed. PlayerMotor turns the body to the view.</summary>
        public bool IsAiming { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>What holds the camera arm in this frame. Only written while a test asks for it.</summary>
        internal static string ArmNote { get; private set; }
        internal static bool ArmNoteWanted { get; set; }
#endif
        /// <summary>True while the body is left out of the picture because the camera stands in it.</summary>
        internal bool BodyHidden { get; private set; }

        // Free look turns only the pivot the camera follows. CameraTarget keeps the heading, so walking, aiming and the
        // items in the hand stay as they are.
        private const float FreeLookReturn = 0.09f, FreeLookEnd = 0.25f;
        private Transform lookPivot;
        private Vector2 lookOffset, lookOffsetSpeed;
        private bool freeLookSpent;
        /// <summary>True while the camera looks elsewhere than the player's heading, until it is back.</summary>
        public bool FreeLooking => lookOffset != Vector2.zero;
        /// <summary>Degrees between the camera and the heading: x sideways, y down.</summary>
        internal Vector2 LookOffset => lookOffset;

        private bool aimHeld;
        /// <summary>True while the player aims the bottle in the hand. The Animator's Aim stays the pistol's alone.</summary>
        public bool BottleAim => aimHeld && GameplayInputReady && BottleInHand;
        private bool BottleInHand => inventory && inventory.Equipped == WeaponSlot.Bottle && inventory.Bottles > 0;

        private void OnValidate()
        {
            maxPitch = Mathf.Max(minPitch, maxPitch);
        }

        private void Awake()
        {
            weapon = GetComponent<Weapon>();
            inventory = GetComponent<Inventory>();
            if (!cameraTarget || cameraTarget == transform)
            {
                Debug.LogError("PlayerCamera requires a separate CameraTarget.", this);
                enabled = false;
                return;
            }

            motor = GetComponent<PlayerMotor>();
            standingEye = cameraTarget.localPosition.y;
            Vector3 angles = cameraTarget.eulerAngles;
            yaw = angles.y;
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), minPitch, maxPitch);
        }

        private void Start()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // "-tlsCamera A" starts a development build with an alternative framing, to compare it by hand.
            string[] args = System.Environment.GetCommandLineArgs();
            int asked = System.Array.IndexOf(args, "-tlsCamera");
            if (asked >= 0 && asked + 1 < args.Length) profile = LoadProfile(args[asked + 1]);
#endif
            foreach (var candidate in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
            {
                if (candidate.Follow != cameraTarget || !candidate.TryGetComponent(out follow)) continue;
                rig = candidate;
                lookPivot = new GameObject("FreeLookPivot").transform;
                lookPivot.SetParent(cameraTarget, false);
                rig.Follow = lookPivot;
                hipShoulder = follow.ShoulderOffset;
                shoulderSide = ExploreSide;
                // Keep the authored shoulder lens independent of exploration framing.
                aimFov = rig.Lens.FieldOfView * aimFovRatio;
                RefreshVisualObstacles();
                ApplyView();
                break;
            }
            if (weapon && (!rig || aim == null))
                Debug.LogWarning("Shoulder aim requires Player/Aim and a third-person camera following CameraTarget.", this);
        }

        // The modular shells also use decorative boxes (soffits, roofs, signs)
        // without colliders. Keep these static bounds local to the camera: adding
        // physics bodies would also change navigation, shots and character motion.
        // Called again whenever a chapter appears or disappears around the player.
        public void RefreshVisualObstacles()
        {
            visualObstacles.Clear();
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            // Only the shells are searched: a chapter with its scenery has far more than a hundred thousand renderers.
            shells.Clear();
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                    if (root.activeInHierarchy && root.name == "Expansion")
                        shells.AddRange(root.GetComponentsInChildren<MeshRenderer>());
            }
            foreach (var renderer in shells)
            {
                if (!renderer.enabled && System.Array.IndexOf(CoveredRoofs, renderer.name) < 0 ||
                    renderer.TryGetComponent<Collider>(out _) ||
                    !renderer.TryGetComponent(out MeshFilter mesh) || mesh.sharedMesh != cube ||
                    renderer.GetComponentInParent<Interaction.PassageDoor>()) // it moves, and its leaf has a collider
                    continue;
                visualObstacles.Add(renderer.bounds);
            }
            shells.Clear();
        }

        // These roofs are drawn by models without colliders now. The boxes they replace are not drawn any more, but they
        // still mark where the roof is, so the camera stays below it.
        private static readonly string[] CoveredRoofs = { "Sawtooth canopy", "Shop canopy", "Workshop roof" };
        private readonly System.Collections.Generic.List<MeshRenderer> shells = new();

        private void LateUpdate()
        {
            if (!motor || !cameraTarget || Time.deltaTime <= 0f) return;
            Vector3 eye = cameraTarget.localPosition;
            float target = standingEye - motor.HeightReduction;
            eye.y = Mathf.SmoothDamp(eye.y, target, ref eyeVelocity, 0.09f);
            // A low opening can arrive before the downward transition finishes.
            if (eye.y > target + 0.001f && follow && Physics.SphereCast(
                    transform.TransformPoint(new Vector3(eye.x, target, eye.z)), follow.AvoidObstacles.CameraRadius,
                    Vector3.up, out var hit, eye.y - target, follow.AvoidObstacles.CollisionFilter,
                    QueryTriggerInteraction.Ignore))
                eye.y = target + Mathf.Max(0f, hit.distance - 0.01f);
            cameraTarget.localPosition = eye;
        }

        private void GuardView(CinemachineBrain brain)
        {
            if (!rig || !follow || !cameraTarget || !brain.IsLiveChild(rig) || !brain.OutputCamera)
            {
                SetBodyHidden(false); // another camera shows the player
                return;
            }
            Camera view = brain.OutputCamera;
            Vector3 pivot = cameraTarget.position;
            Vector3 offset = view.transform.position - pivot;
            float length = offset.magnitude;
            // Enclose all four corners of the near plane, including on wide displays.
            float near = view.nearClipPlane;
            float halfHeight = near * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * 0.5f);
            float radius = Mathf.Max(follow.AvoidObstacles.CameraRadius,
                new Vector3(halfHeight * view.aspect, halfHeight, near).magnitude + 0.01f);

            // Cinemachine sweeps pivot -> shoulder -> camera. The final straight
            // segment can still cut a corner, especially when switching to aim.
            float limit = length;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string wall = "none";
#endif
            if (Vector3.Dot(offset, view.transform.forward) > 0f) limit = 0f;
            if (limit > 0.001f)
            {
                var ray = new Ray(pivot, offset);
                if (Physics.SphereCast(ray, radius, out var hit, limit,
                        follow.AvoidObstacles.CollisionFilter, QueryTriggerInteraction.Ignore))
                {
                    limit = hit.distance;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (ArmNoteWanted) wall = $"{hit.collider.name} {hit.point:F2} n {hit.normal:F1}";
#endif
                }

                foreach (var obstacle in visualObstacles)
                {
                    Bounds padded = obstacle;
                    padded.Expand(radius * 2f);
                    if (padded.IntersectRay(ray, out float distance) && distance < limit)
                    {
                        limit = distance;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        if (ArmNoteWanted) wall = $"drawn box at {obstacle.center:F1} size {obstacle.size:F1}";
#endif
                    }
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ArmNoteWanted) ArmNote = $"arm asked {follow.CameraDistance:F1}, sweep {length:F2} ({Vector3.Dot(offset, view.transform.right):F2} aside) by {(follow.CurrentObstacle ? $"{follow.CurrentObstacle.name} {follow.CurrentObstacle.bounds.center:F1} {follow.CurrentObstacle.bounds.size:F1}" : "none")}, line {limit:F2} by {wall}, eased {obstructionOffset:F2}";
#endif

            // Pull in immediately, ease out without carrying excess correction
            // past the pivot when the arm shortens.
            float required = limit < length ? length - limit + 0.01f : 0f;
            obstructionOffset = Mathf.Min(length, Mathf.Max(required, obstructionOffset - 12f * Time.deltaTime));
            if (obstructionOffset > 0f)
                view.transform.position = pivot + offset.normalized * (length - obstructionOffset);

            // Measure the resolved arm, never the requested one. Freeze this estimate
            // during aim so the shorter shoulder arm cannot trigger a second zoom.
            if (AimWeight == 0f && Time.deltaTime > 0f)
            {
                float depth = Vector3.Dot(pivot - view.transform.position, view.transform.forward);
                float tightness = Mathf.InverseLerp(ExploreDistance * WallFrom, ExploreDistance * WallTo, depth);
                closeWallBlend = Mathf.MoveTowards(closeWallBlend, tightness, Time.deltaTime / 0.35f);
            }

            // When backed into a corner the near plane can be inside the body.
            if (!motor) return;
            Bounds volume = motor.CapsuleRenderer ? motor.CapsuleRenderer.bounds : motor.BodyBounds;
            float reach = motor.CapsuleRenderer ? radius : radius + (BodyHidden ? LimbRelease : LimbReach);
            SetBodyHidden(volume.SqrDistance(view.transform.position) <= reach * reach);
        }

        /// <summary>
        /// Takes every mesh below the Visual out of the picture, or brings exactly those back. Only drawing changes:
        /// objects, colliders and components stay on, and a part that something else hides stays under its control.
        /// </summary>
        internal void SetBodyHidden(bool value)
        {
            if (BodyHidden == value) return;
            BodyHidden = value;
            if (!value)
            {
                foreach (Renderer part in hiddenParts)
                    if (part) part.forceRenderingOff = false;
                hiddenParts.Clear();
                return;
            }
            if (!motor || !motor.Visual) return;
            motor.Visual.GetComponentsInChildren(true, foundParts);
            foreach (Renderer part in foundParts)
            {
                if (part.forceRenderingOff || part is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                part.forceRenderingOff = true;
                hiddenParts.Add(part);
            }
            foundParts.Clear();
        }

        private void Kick()
        {
            // Offset the view after the shot ray. Mouse pitch remains independent throughout recovery.
            Recoil = Mathf.Min(2.2f, Recoil + kickDegrees * Mathf.Lerp(1f, 0.78f, AimWeight));
            recoveryVelocity = 0f;
            ApplyView();
        }

        private void ApplyView()
        {
            if (cameraTarget)
                cameraTarget.rotation = Quaternion.Euler(Mathf.Max(minPitch, pitch - Recoil), yaw, 0f);
            if (lookPivot)
                lookPivot.rotation = FreeLooking
                    ? Quaternion.Euler(Mathf.Clamp(pitch - Recoil + lookOffset.y, minPitch, maxPitch), yaw + lookOffset.x, 0f)
                    : cameraTarget.rotation;
            if (!rig || !follow) return;
            // The existing Cinemachine arm still resolves both shoulder and camera collisions.
            Vector3 shoulderOffset = hipShoulder;
            // At a drawer right in front of the player the crosshair line has to pass close to the eye: with a wider shoulder
            // the steepest look no longer reaches it. So looking down brings a profile back to the scene's own shoulder.
            float down = profile ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LookDownFrom, LookDownTo, pitch)) : 0f;
            float own = Mathf.Max(AimWeight, Authored), side = shoulderSide;
            if (Mathf.Abs(side) > hipShoulder.x) side = Mathf.Lerp(side, Mathf.Sign(side) * hipShoulder.x, down);
            shoulderOffset.x = Mathf.Lerp(side, hipShoulder.x, own);
            if (profile) shoulderOffset.y += profile.Height * (1f - Mathf.Max(own, down));
            follow.ShoulderOffset = shoulderOffset + new Vector3(0.16f, -0.10f, 0f) * AimWeight;
            follow.CameraDistance = Mathf.Min(armLimit, Mathf.Lerp(ExploreDistance + Farther, aimDistance, AimWeight));
            float wideFov = Mathf.Lerp(ExploreFov, hipFov, Authored) + Mathf.Max(sprintFovBoost * Mathf.SmoothStep(0f, 1f, sprintBlend),
                closeWallFovBoost * Mathf.SmoothStep(0f, 1f, closeWallBlend));
            rig.Lens.FieldOfView = Mathf.Lerp(wideFov, aimFov, AimWeight) + Recoil * 0.35f;
        }

        public void SetInputEnabled(bool value)
        {
            // Resuming gameplay takes ownership of the cursor after an Escape release.
            if (value && !inputEnabled)
                cursorReleased = false;

            inputEnabled = value;
            if (isActiveAndEnabled)
                SetCursorLocked(CanLook && !cursorReleased && hold != ViewHold.Pointer);
        }

        /// <summary>
        /// Stops the view and all gameplay presses while a wheel or panel reads the pointer. The owner must release it
        /// with <see cref="ViewHold.None"/>; the frame that recaptures a free cursor never turns the view.
        /// </summary>
        public void SetHold(ViewHold value)
        {
            hold = value;
            if (value != ViewHold.None) GameplayInputReady = IsAiming = false;
            if (isActiveAndEnabled)
                SetCursorLocked(CanLook && !cursorReleased && hold != ViewHold.Pointer);
        }

        /// <summary>True while the player may steer: playing, not paused, window in focus.</summary>
        public bool HasControl => isActiveAndEnabled && CanLook;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Sets the view direction, for automated test drivers (Tests/E2E) that aim like a mouse would.</summary>
        public void SetLook(float worldYaw, float worldPitch)
        {
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, worldPitch), minPitch, maxPitch);
            SetYaw(worldYaw);
        }

        /// <summary>The framing the game is played with, so that a test can put it back. Null: the values of this component.</summary>
        internal CameraProfile Profile => profile;

        internal static CameraProfile LoadProfile(string profileName) => Resources.Load<CameraProfile>("CameraProfiles/" + profileName);

        /// <summary>Changes the exploration framing at once, so that a test can take the same picture with several. Null: the values of this component.</summary>
        internal void UseProfile(CameraProfile value)
        {
            profile = value;
            shoulderSide = ExploreSide;
            armLimit = armRequest = float.PositiveInfinity;
            ApplyView();
        }
#endif

        public float Yaw => yaw;
        public float Pitch => pitch;

        /// <summary>
        /// Shortens the camera arm toward <paramref name="arm"/> metres; <paramref name="slack"/> 1 leaves it at full
        /// length, 0 applies the limit. Call every frame while it should hold.
        /// </summary>
        public void LimitArm(float arm, float slack) =>
            armRequest = Mathf.Min(armRequest, Mathf.Lerp(arm, ExploreDistance, slack));

        /// <summary>
        /// Eases the camera from the shoulder to the middle line of a doorway, so it follows through the opening instead
        /// of catching on the frame. Only while looking along the way through. Call every frame while it should hold.
        /// </summary>
        public void FollowThrough(Vector3 middle, Vector3 along)
        {
            if (!cameraTarget) return;
            Vector3 ahead = Vector3.ProjectOnPlane((lookPivot ? lookPivot : cameraTarget).forward, Vector3.up).normalized;
            float facing = Mathf.InverseLerp(0.75f, 0.95f, Mathf.Abs(Vector3.Dot(ahead, along)));
            float line = Vector3.Dot(middle - cameraTarget.position, Vector3.Cross(Vector3.up, ahead));
            float reach = Mathf.Abs(ExploreSide);
            sideRequest = Mathf.Lerp(ExploreSide, Mathf.Clamp(line, -reach, reach), facing);
        }

        // Runs before the input checks: the arm must also ease while the pointer is free or the window lost focus.
        private void UpdateArmLimit()
        {
            if (fartherLeft > 0f)
            {
                fartherLeft -= Time.deltaTime;
                ApplyView();
            }
            float side = ShoulderRoom(float.IsNaN(sideRequest) ? ExploreSide : sideRequest);
            sideRequest = float.NaN;
            bool shifted = follow && !Mathf.Approximately(side, shoulderSide);
            // Only a wall brings it in fast. A doorway asks for the middle as well, and that stays a slow, soft movement.
            if (shifted) shoulderSide = Mathf.MoveTowards(shoulderSide, side,
                (besideWall && Mathf.Abs(side) < Mathf.Abs(shoulderSide) ? SideInSpeed : SideSpeed) * Time.deltaTime);
            float wanted = Mathf.Min(armRequest, ExploreDistance);
            armRequest = float.PositiveInfinity;
            float current = Mathf.Min(armLimit, ExploreDistance);
            if (Mathf.Approximately(current, wanted))
            {
                if (shifted) ApplyView();
                return;
            }
            armLimit = Mathf.MoveTowards(current, wanted, (wanted < current ? ArmInSpeed : ArmOutSpeed) * Time.deltaTime);
            ApplyView();
        }

        /// <summary>
        /// How far out the shoulder may be, so that the arm fits beside a wall. Cinemachine holds the shoulder back at a wall,
        /// but still aims the arm at the place inside that wall: the arm then ends after a few centimetres and the camera drops
        /// from 3.5 m into the player's neck. With a shoulder that fits, the arm runs along the wall instead. Wherever the arm
        /// keeps a fair length, the approved shoulder stays as it is.
        /// </summary>
        private float ShoulderRoom(float side)
        {
            if (!follow || !lookPivot || !motor || Mathf.Approximately(side, 0f))
            {
                besideWall = false;
                return side;
            }
            LayerMask walls = follow.AvoidObstacles.CollisionFilter;
            float radius = follow.AvoidObstacles.CameraRadius, wide = radius * 1.05f, reach = Mathf.Abs(side), length = follow.CameraDistance;
            Vector3 aside = lookPivot.right * Mathf.Sign(side), back = -lookPivot.forward;
            Vector3 root = lookPivot.position, rise = Vector3.up * follow.ShoulderOffset.y + lookPivot.up * follow.VerticalArmLength;
            Vector3 middle = root + rise;
            float free = Free(middle, back, length);
            // The next steps count as well: the shoulder has to be in before the arm meets the wall.
            Vector3 way = motor.PlanarVelocity * ShoulderAhead;
            float far = way.magnitude;
            Vector3 ahead = far > 0.02f ? way * (Free(middle, way / far, far) / far) : Vector3.zero;
            float arm = Mathf.Min(Arm(root), Arm(root + ahead));
            // Once in, it stays in until the wall no longer shortens the arm. So the picture does not jump at the end of a wall.
            besideWall = arm < (besideWall ? free * 0.9f : Mathf.Min(ShortArm, free * 0.6f));
            return besideWall ? Mathf.Sign(side) * Mathf.Min(Room(middle + back * free), Room(middle + ahead)) : side;

            float Free(Vector3 from, Vector3 direction, float most) => Mathf.Max(0f, (Physics.SphereCast(from, wide, direction, out RaycastHit hit,
                most, walls, QueryTriggerInteraction.Ignore) ? hit.distance : most) - ShoulderSkin);

            // The two sweeps of CinemachineThirdPersonFollow with the full shoulder.
            float Arm(Vector3 from)
            {
                Vector3 hand = from + rise + aside * reach, reachOut = hand - from;
                float most = reachOut.magnitude;
                Vector3 held = Physics.SphereCast(from, wide, reachOut / most, out RaycastHit hit, most, walls, QueryTriggerInteraction.Ignore)
                    ? from + reachOut / most * hit.distance : hand;
                Vector3 along = hand + back * length - held;
                most = along.magnitude;
                return Physics.SphereCast(held, radius, along / most, out hit, most, walls, QueryTriggerInteraction.Ignore) ? hit.distance : most;
            }

            float Room(Vector3 end) => Physics.CapsuleCast(middle, end, wide, aside, out RaycastHit hit, reach + ShoulderSkin, walls,
                QueryTriggerInteraction.Ignore) ? Mathf.Clamp(hit.distance - ShoulderSkin, 0f, reach) : reach;
        }

        /// <summary>Points the camera along a world yaw, for spawns and teleports.</summary>
        public void SetYaw(float worldYaw)
        {
            yaw = Mathf.Repeat(worldYaw, 360f);
            lookOffset = lookOffsetSpeed = Vector2.zero;
            ApplyView();
        }

        /// <summary>Heading and pitch at once, for a cutscene that ends in the player's own view.</summary>
        internal void SetView(float worldYaw, float worldPitch)
        {
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, worldPitch), minPitch, maxPitch);
            SetYaw(worldYaw);
        }

        private float farther, fartherSeconds, fartherLeft;
        // How much of the framing is still that of the last picture of a cutscene: 1 at its end, 0 when the player's own is reached.
        private float Authored => fartherLeft > 0f ? Mathf.SmoothStep(0f, 1f, fartherLeft / fartherSeconds) : 0f;
        private float Farther => farther * Authored;

        /// <summary>
        /// Begins on a longer arm than the player's own and comes in to it over these seconds. No cut, no pull. Cutscenes are laid
        /// out for the lens and the shoulder without a profile, so these come in to the profile on the same way.
        /// </summary>
        internal void ComeFrom(float distance, float seconds)
        {
            farther = Mathf.Max(0f, distance - ExploreDistance);
            fartherSeconds = fartherLeft = Mathf.Max(0.01f, seconds);
        }

        /// <summary>The next picture is taken in place: no easing from wherever the camera was before.</summary>
        internal void Settle()
        {
            obstructionOffset = closeWallBlend = sprintBlend = 0f;
            shoulderSide = ExploreSide;
            armLimit = armRequest = float.PositiveInfinity;
            if (rig) rig.PreviousStateIsValid = false;
            ApplyView();
        }

        private bool CanLook => inputEnabled && Time.timeScale > 0f && HasFocus;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Set only while an automated run (Tests/E2E) drives virtual devices, so that it can work in a window behind
        /// others. A player's game always stops reading input when its window loses the focus.
        /// </summary>
        internal static bool IgnoreWindowFocus { get; set; }
        private static bool HasFocus => Application.isFocused || IgnoreWindowFocus;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFocusRule() => IgnoreWindowFocus = false;
#else
        private static bool HasFocus => Application.isFocused;
#endif

        private void OnEnable()
        {
            aim = InputSystem.actions?.FindAction("Player/Aim");
            look = InputSystem.actions?.FindAction("Player/Look");
            freeLook = InputSystem.actions?.FindAction("Player/FreeLook"); // optional
            attack = InputSystem.actions?.FindAction("Player/Attack");
            throwBottle = InputSystem.actions?.FindAction("Player/Throw");
            if (look == null)
            {
                Debug.LogError("PlayerCamera requires the Player/Look action.", this);
                enabled = false;
                return;
            }
            // Start does not repeat after a Play Mode script reload.
            if (rig && visualObstacles.Count == 0) RefreshVisualObstacles();
            CinemachineCore.CameraUpdatedEvent.AddListener(GuardView);
            if (weapon) weapon.OnFired += Kick;
            SetCursorLocked(CanLook && !cursorReleased);
        }

        private void OnDisable()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(GuardView);
            SetBodyHidden(false);
            obstructionOffset = 0f;
            if (weapon) weapon.OnFired -= Kick;
            closeWallBlend = sprintBlend = aimTime = AimWeight = Recoil = recoveryVelocity = 0f;
            aimHeld = false;
            lookOffset = lookOffsetSpeed = Vector2.zero;
            ApplyView();
            GameplayInputReady = IsAiming = false;
            SetCursorLocked(false);
        }

        private void Update()
        {
            GameplayInputReady = IsAiming = false;
            if (!cameraTarget)
            {
                enabled = false;
                return;
            }

            UpdateArmLimit();
            if (!CanLook)
            {
                SetCursorLocked(false);
                return;
            }

            if (hold != ViewHold.None)
            {
                SetCursorLocked(hold == ViewHold.Captured);
                EaseView(false);
                ReturnLook();
                ApplyView();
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
            aimHeld = aim != null && aim.IsPressed();
            bool pistolReady = weapon && weapon.isActiveAndEnabled && !weapon.IsReloading && inventory && inventory.PistolEquipped;
            IsAiming = aimHeld && (pistolReady || BottleInHand);
            EaseView(rig && IsAiming);

            Vector2 input = look.ReadValue<Vector2>();
            // Pointer delta is already accumulated for this frame. A stick supplies a rate.
            float scale = look.activeControl?.device is Pointer
                ? mouseSensitivity * Game.GameSettings.MouseSensitivity
                : stickSensitivity * Time.deltaTime;
            scale *= Mathf.Lerp(1f, aimLookScale, AimWeight);
            if (FreeLookHeld())
            {
                lookOffsetSpeed = Vector2.zero;
                lookOffset.x = Mathf.DeltaAngle(0f, lookOffset.x + input.x * scale);
                lookOffset.y = Mathf.Clamp(pitch + lookOffset.y - input.y * scale, minPitch, maxPitch) - pitch;
                ApplyView();
                return;
            }
            ReturnLook();
            yaw = Mathf.Repeat(yaw + input.x * scale, 360f);
            // In Unity positive X rotation points down, so upward input reduces pitch.
            pitch = Mathf.Clamp(pitch - input.y * scale, minPitch, maxPitch);
            ApplyView();
        }

        // Aiming, or an attack with something in the hand, needs the crosshair on the heading: it ends the free look until
        // the key is pressed again.
        private bool FreeLookHeld()
        {
            if (freeLook == null || !freeLook.IsPressed())
                return freeLookSpent = false;
            bool attacks = attack != null && attack.WasPressedThisFrame() || throwBottle != null && throwBottle.WasPressedThisFrame();
            if (aimHeld || attacks) freeLookSpent = true;
            return !freeLookSpent && lookPivot;
        }

        private void ReturnLook()
        {
            if (!FreeLooking) return;
            lookOffset = Vector2.SmoothDamp(lookOffset, Vector2.zero, ref lookOffsetSpeed, FreeLookReturn);
            if (lookOffset.magnitude < FreeLookEnd) lookOffset = lookOffsetSpeed = Vector2.zero;
        }

        private void EaseView(bool shoulder)
        {
            aimTime = Mathf.MoveTowards(aimTime, shoulder ? 1f : 0f, Time.deltaTime / aimSeconds);
            AimWeight = Mathf.SmoothStep(0f, 1f, aimTime);
            sprintBlend = Mathf.MoveTowards(sprintBlend, motor && motor.IsSprinting ? 1f : 0f, Time.deltaTime / 0.3f);
            Recoil = Mathf.SmoothDamp(Recoil, 0f, ref recoveryVelocity, 0.11f);
            if (Recoil < 0.001f) Recoil = recoveryVelocity = 0f;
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
