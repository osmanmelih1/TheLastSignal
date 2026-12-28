using System.Collections.Generic;
using TheLastSignal.Cinematics;
using TheLastSignal.Combat;
using TheLastSignal.Companion;
using TheLastSignal.Player;
using TheLastSignal.Story;
using TheLastSignal.UI;
using Unity.Cinemachine;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>
    /// The way up the ladder and the last cinematic in the cabin and in the air. The camera and the player are borrowed from
    /// the running game: no second camera, no second listener. Without a complete ladder a short climb stands in.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RescueShot : MonoBehaviour
    {
        [Header("Player root poses")]
        [SerializeField] private Transform mount = null;
        [SerializeField] private Transform cabin = null;
        [SerializeField, Range(0.1f, 0.5f)] private float mountFraction = 0.24f;
        [Header("World camera poses")]
        [SerializeField] private Transform closeShot = null;
        [SerializeField] private Transform wideShot = null;
        [SerializeField, Range(30f, 90f)] private float shotFov = 52f;
        [Header("The last talk in the cabin and the way off, once both sit")]
        [SerializeField] private CinematicReel ending = null;
        [Header("Optional in-place animation of the player's model")]
        [SerializeField] private string climbBool = "RescueClimb";
        [Tooltip("State on the first layer for a player who is put back on the roof. The state after a climb is the cabin.")]
        [SerializeField] private string standState = "Idle_Unarmed";
        [Header("Optional: both climb a real ladder instead of the short stand-in climb")]
        [SerializeField] private RescueLadder ladder = null;

        // The running player, camera and interface. They may have walked in from an earlier chapter.
        private Camera view;
        private SessionHud sessionHud;
        private SandboxHud gameplayHud;
        private Animator animator;
        private readonly PlayerHold hold = new();
        private CharacterController body;
        private CinemachineBrain brain;
        private PlayerMotor motor;
        private PlayerCamera playerView;
        private Camera heldView;
        private SessionHud heldHud;
        private Canvas gameplayCanvas;
        private Health survivor;
        private bool bodyHidden;
        private Vector3 initialPosition;
        private float initialYaw, initialFov;
        private Pose initialView;
        private bool ownsView, drivesClimb;
        private static readonly int StageParameter = Animator.StringToHash("RescueStage");
        private RescueLadder ride;
        private CompanionController passenger;
        private Pose passengerStart;
        private bool showsStage;
        private float rideSeconds, gather;
        private PlayerAnimationDriver driver;
        private RescueFlight craft;
        private Pose lastView;
        private float lastFov;
        private const float WalkPace = 1.6f, LongestWalk = 3f, CurtainSeconds = 0.3f;
        private StagedClips his, hers;
        private CinematicStage stage;
        private bool talking;
        private float skipLeft = -1f;

        /// <summary>Length of the climb that has begun: that of the real ladder, or the given one of the stand-in.</summary>
        internal float ClimbSeconds(float standIn) => ride ? rideSeconds : standIn;
        internal bool OnLadder => ride;
        internal RescueLadder Ladder => ladder;
        internal LadderStage PlayerStage { get; private set; }
        internal LadderStage PassengerStage { get; private set; }
        internal Camera View => view;
        /// <summary>The last cinematic, from boarding on. Null when the short climb or a missing companion leaves it out.</summary>
        internal CinematicStage Stage => stage;
        internal float EndingSeconds => stage != null ? ending.Seconds : 0f;
        internal float EndingSecond { get; private set; }
        /// <summary>The player has asked for the end and the picture is black.</summary>
        internal bool EndingSkipped => skipLeft == 0f;
        internal SandboxHud GameplayHud => gameplayHud;
        internal bool HasControl => ownsView && body && !body.enabled && brain && !brain.enabled &&
            survivor && !survivor.enabled && motor && motor.isActiveAndEnabled &&
            playerView && playerView.isActiveAndEnabled && playerView.CameraTarget &&
            heldView && heldView == view && heldHud && heldHud == sessionHud &&
            gameplayCanvas && !gameplayCanvas.enabled && gameplayHud && gameplayCanvas.gameObject == gameplayHud.gameObject;
        internal bool IsConfigured => isActiveAndEnabled && mount && cabin && closeShot && wideShot &&
            view && view.isActiveAndEnabled && sessionHud && sessionHud.isActiveAndEnabled &&
            gameplayHud && gameplayHud.isActiveAndEnabled && sessionHud.gameObject != gameplayHud.gameObject;

        internal void Bind(Health player)
        {
            view = Camera.main;
            sessionHud = FindFirstObjectByType<SessionHud>();
            gameplayHud = FindFirstObjectByType<SandboxHud>();
            animator = player.GetComponentInChildren<Animator>();
        }

        internal bool CanStart(Health player) =>
            !ownsView && IsConfigured && player && player.isActiveAndEnabled && !player.IsDead &&
            player.TryGetComponent(out body) && body.enabled &&
            player.TryGetComponent(out motor) && motor.isActiveAndEnabled &&
            player.TryGetComponent(out playerView) && playerView.isActiveAndEnabled && playerView.CameraTarget &&
            gameplayHud.TryGetComponent(out gameplayCanvas) && gameplayCanvas.isActiveAndEnabled &&
            view.TryGetComponent(out brain) && brain.isActiveAndEnabled;

        internal bool SafeParents(RescueFlight flight, Transform trigger)
        {
            bool Independent(Transform t) => !t.IsChildOf(trigger) && !flight.Carries(t);
            return Independent(transform) && Independent(view.transform) && Independent(sessionHud.transform) &&
                Independent(gameplayHud.transform) && !sessionHud.transform.IsChildOf(gameplayHud.transform);
        }

        internal void Begin(Health player, RescueFlight aircraft = null)
        {
            craft = aircraft;
            survivor = player;
            heldView = view;
            heldHud = sessionHud;
            initialPosition = player.transform.position;
            initialYaw = playerView.CameraTarget.eulerAngles.y;
            initialView = new Pose(view.transform.position, view.transform.rotation);
            initialFov = view.fieldOfView;
            bodyHidden = playerView.BodyHidden;
            ownsView = true;

            // Keep GameSession, Escape and the cursor owner alive through pause/resume.
            hold.Take(player, brain, gameplayCanvas);
            sessionHud.SetCinematic(true);
            motor.Teleport(initialPosition, mount.eulerAngles.y);
            if (!animator) animator = player.GetComponentInChildren<Animator>();
            driver = player.GetComponent<PlayerAnimationDriver>();
            if (driver) driver.Direct(0f);
            TakeLadder();
            if (animator && animator.isActiveAndEnabled && animator.runtimeAnimatorController)
            {
                foreach (var parameter in animator.parameters)
                {
                    if (parameter.type != AnimatorControllerParameterType.Bool || parameter.name != climbBool) continue;
                    drivesClimb = true;
                    animator.SetBool(climbBool, !ride); // on the real ladder when the hands reach it
                    break;
                }
            }
        }

        private void TakeLadder()
        {
            ride = null;
            passenger = null;
            PlayerStage = PassengerStage = LadderStage.None;
            if (!ladder || !ladder.isActiveAndEnabled) return;
            List<string> problems = ladder.Problems();
            if (problems.Count > 0)
            {
                Debug.LogWarning("The rescue ladder is not used, the short climb stands in: " + string.Join(", ", problems), ladder);
                return;
            }
            ride = ladder;
            CompanionController morgan = CompanionController.Instance;
            if (morgan && morgan.IsPlaced && morgan.gameObject.scene == gameObject.scene)
            {
                passenger = morgan;
                passengerStart = new Pose(morgan.transform.position, morgan.transform.rotation);
                passenger.SetCinematic(true);
            }
            // Both walk to their marks first, so nobody jumps in the picture.
            Pose mark = passenger ? ride.WaitPose : FirstHold;
            float way = Vector3.Distance(initialPosition, mark.position);
            if (passenger) way = Mathf.Max(way, Vector3.Distance(passengerStart.position, ride.Aboard(ride.Route.First(CinematicStage.Morgan)).position));
            gather = Mathf.Clamp(way / WalkPace, 0.3f, LongestWalk);
            rideSeconds = gather + ride.Seconds(passenger);
            Prepare();
            showsStage = false;
            if (animator && animator.runtimeAnimatorController)
                foreach (var parameter in animator.parameters)
                    showsStage |= parameter.nameHash == StageParameter && parameter.type == AnimatorControllerParameterType.Int;
        }

        private Pose FirstHold => ride.Aboard(ride.Route.First(CinematicStage.Tony));

        // Both sit when the last talk begins. Its sounds are loaded while they climb.
        private void Prepare()
        {
            stage = null;
            talking = false;
            skipLeft = -1f;
            EndingSecond = 0f;
            if (!passenger || !ending || !ending.IsComplete || !craft || !craft.Departs) return;
            ChapterScene chapter = ChapterScene.Of(gameObject.scene);
            stage = new CinematicStage(ending, craft.Aircraft, sessionHud.transform, chapter ? chapter.Stops : 0f, VoicePriority.Finale);
            stage.Look.Hold(0f);
        }

        private void Ride(float seconds)
        {
            float walk = Mathf.Clamp01(seconds / gather);
            seconds -= gather;
            if (passenger) Lead(seconds, walk);

            Pose wait = passenger ? ride.WaitPose : FirstHold;
            float own = seconds - ride.PlayerDelay(passenger);
            RescueRoute.Moment now = ride.Route.Sample(CinematicStage.Tony, own);
            Vector3 before = body.transform.position;
            LadderStage next = own < 0f ? LadderStage.Wait : now.Stage;
            if (own >= 0f)
            {
                motor.PoseForShot(ride.Aboard(now.Local));
                his ??= animator && animator.runtimeAnimatorController ? new StagedClips(animator) : null;
                his?.Show(0, now.Clip, now.Second, now.Loops, now.Blend);
            }
            else if (walk < 1f) motor.PoseForShot(Walk(new Pose(initialPosition, Quaternion.Euler(0f, initialYaw, 0f)), wait, walk));
            // He goes to the foot of the ladder while she sits down.
            else motor.PoseForShot(passenger ? Walk(wait, FirstHold, Mathf.Clamp01(1f + own / ride.StepUpSeconds)) : wait);
            if (driver) driver.Direct(own >= 0f || Time.deltaTime <= 0f ? 0f
                : Vector3.ProjectOnPlane(body.transform.position - before, Vector3.up).magnitude / Time.deltaTime);
            if (next != PlayerStage && showsStage && animator && animator.isInitialized) animator.SetInteger(StageParameter, (int)next);
            PlayerStage = next;
            stage?.Look.Hold(Mathf.Clamp01(1f - (rideSeconds - gather - seconds) / CurtainSeconds));
        }

        private void Lead(float seconds, float walk)
        {
            Pose start = ride.Aboard(ride.Route.First(CinematicStage.Morgan));
            if (seconds < 0f)
            {
                passenger.MoveForShot(Walk(passengerStart, start, walk), false);
                PassengerStage = LadderStage.Wait;
                return;
            }
            RescueRoute.Moment now = ride.Route.Sample(CinematicStage.Morgan, seconds);
            hers ??= passenger.Perform(true);
            passenger.MoveForShot(ride.Aboard(now.Local), false);
            hers?.Show(0, now.Clip, now.Second, now.Loops, now.Blend);
            PassengerStage = now.Stage;
        }

        /// <summary>The last cinematic: both in their seats, then the way off over the city, then black.</summary>
        private void Talk(float second)
        {
            if (!talking)
            {
                talking = true;
                stage.Cast(his ?? new StagedClips(animator), passenger);
                stage.Begin();
            }
            EndingSecond = second;
            motor.PoseForShot(stage.Root(CinematicStage.Tony, second));
            passenger.MoveForShot(stage.Root(CinematicStage.Morgan, second), false);
            if (driver) driver.Direct(0f);
            stage.Act(second);
            stage.Film(view, second);
            if (skipLeft < 0f) return;
            skipLeft = Mathf.Max(0f, skipLeft - Time.deltaTime);
            stage.Look.Hold(Mathf.Max(stage.Look.Black, 1f - skipLeft / CurtainSeconds));
        }

        /// <summary>From any frame of the last cinematic: sound and picture go out, the last screen follows.</summary>
        internal void SkipEnding()
        {
            if (!talking || skipLeft >= 0f) return;
            skipLeft = CurtainSeconds;
            stage.Score.FadeOut(CurtainSeconds);
        }

        private static Pose Walk(Pose from, Pose to, float t)
        {
            Vector3 way = Vector3.ProjectOnPlane(to.position - from.position, Vector3.up);
            Quaternion along = way.magnitude > 0.3f ? Quaternion.LookRotation(way) : to.rotation;
            return new Pose(Vector3.Lerp(from.position, to.position, t), t < 0.5f
                ? Quaternion.Slerp(from.rotation, along, t * 6f) : Quaternion.Slerp(along, to.rotation, (t - 0.7f) / 0.3f));
        }

        /// <summary>In the cabin of an aircraft that moves.</summary>
        private void StayAboard()
        {
            if (!ride)
            {
                body.transform.position = cabin.position;
                return;
            }
            motor.PoseForShot(ride.PlayerSeat);
            if (driver) driver.Direct(0f);
            if (passenger) passenger.MoveForShot(ride.CompanionSeat, false);
        }

        internal void Show(RescuePhase phase, float progress)
        {
            if (phase == RescuePhase.Climbing)
            {
                if (ride) Ride(progress * rideSeconds);
                else
                {
                    float align = Mathf.SmoothStep(0f, 1f, progress / mountFraction);
                    float climb = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(mountFraction, 1f, progress));
                    body.transform.position = Vector3.Lerp(Vector3.Lerp(initialPosition, mount.position, align),
                        cabin.position, climb);
                }
                if (ride && ride.View(progress * rideSeconds - gather, passenger, out Pose cut, out float fov))
                {
                    view.transform.SetPositionAndRotation(cut.position, cut.rotation);
                    view.fieldOfView = fov;
                }
                else
                {
                    // The picture settles in the same time, however long the climb is.
                    float blend = Mathf.SmoothStep(0f, 1f, ride ? progress * rideSeconds / 1.75f : progress * 2f);
                    // The horizon stays level, also when the two views look in opposite directions.
                    view.transform.SetPositionAndRotation(Vector3.Lerp(initialView.position, closeShot.position, blend),
                        blend >= 1f ? closeShot.rotation : Quaternion.LookRotation(
                            Vector3.Slerp(initialView.rotation * Vector3.forward, closeShot.rotation * Vector3.forward, blend)));
                    view.fieldOfView = Mathf.Lerp(initialFov, shotFov, blend);
                }
                lastView = new Pose(view.transform.position, view.transform.rotation);
                lastFov = view.fieldOfView;
                if (progress >= 1f) EndClimb();
            }
            else if (phase == RescuePhase.Pullback)
            {
                if (stage == null) StayAboard();
                if (craft && craft.Departs)
                {
                    if (stage != null) Talk(progress * ending.Seconds);
                    else Follow(progress);
                    return;
                }
                float t = Mathf.SmoothStep(0f, 1f, progress);
                view.fieldOfView = shotFov;
                view.transform.SetPositionAndRotation(Vector3.Lerp(closeShot.position, wideShot.position, t),
                    Quaternion.Slerp(closeShot.rotation, wideShot.rotation, t));
            }
        }

        /// <summary>The camera stays behind on the roof and looks after the aircraft until it is small over the city.</summary>
        private void Follow(float progress)
        {
            float t = Mathf.SmoothStep(0f, 1f, progress / 0.4f), look = Mathf.SmoothStep(0f, 1f, progress / 0.18f);
            Vector3 at = Vector3.Lerp(lastView.position, wideShot.position, t);
            Vector3 to = craft.Centre - at;
            Quaternion after = to.sqrMagnitude > 0.01f ? Quaternion.LookRotation(to) : wideShot.rotation;
            // Tilted down a little, so the roofs and the horizon stay in the picture.
            after = after * Quaternion.Euler(Mathf.Lerp(0f, 7f, t), 0f, 0f);
            view.transform.SetPositionAndRotation(at, Quaternion.Slerp(lastView.rotation, after, look));
            view.fieldOfView = Mathf.Lerp(lastFov, Mathf.Lerp(shotFov, 40f, Mathf.InverseLerp(0.4f, 1f, progress)), look);
        }

        private void EndClimb()
        {
            if (animator && animator.isInitialized) animator.speed = 1f;
            if (drivesClimb && animator && animator.isInitialized) animator.SetBool(climbBool, false);
            drivesClimb = false;
        }

        private void LeaveLadder(bool evacuated)
        {
            if (!evacuated)
            {
                if (showsStage && animator && animator.isInitialized) animator.SetInteger(StageParameter, 0);
                stage?.Dispose();
                if (passenger)
                {
                    passenger.Perform(false);
                    passenger.MoveForShot(passengerStart, false);
                    passenger.SetCinematic(false);
                }
            }
            else if (stage != null)
            {
                // The picture stays black behind the last screen, and the music runs out over it.
                stage.Dismiss(0f);
                stage.Look.KeepBlack();
                stage.Score.EndSpeech();
                stage.Score.Over = true;
            }
            stage = null;
            his = hers = null;
            talking = false;
            ride = null;
            passenger = null;
            PlayerStage = PassengerStage = LadderStage.None;
        }

        private void StandUp()
        {
            int state = Animator.StringToHash(standState);
            if (animator && animator.isActiveAndEnabled && animator.isInitialized && animator.runtimeAnimatorController &&
                survivor && !survivor.IsDead && animator.HasState(0, state))
                animator.CrossFadeInFixedTime(state, 0.2f, 0);
        }

        private void OnDisable()
        {
            if (gameObject.scene.isLoaded) Release();
        }

        internal void Release(bool evacuated = false)
        {
            if (!ownsView) return;
            ownsView = false;
            try
            {
                EndClimb();
                LeaveLadder(evacuated);
                if (driver) driver.Direct(evacuated ? 0f : null);
                driver = null;
                craft = null;
                if (!evacuated) StandUp();
                if (heldHud) heldHud.SetCinematic(false);
                if (heldView && !evacuated)
                {
                    heldView.transform.SetPositionAndRotation(initialView.position, initialView.rotation);
                    heldView.fieldOfView = initialFov;
                }
                if (!evacuated && survivor)
                {
                    if (body && motor) motor.Teleport(initialPosition, initialYaw);
                    else survivor.transform.position = initialPosition;
                    if (playerView) playerView.SetBodyHidden(bodyHidden);
                }
            }
            finally
            {
                // After the evacuation the last picture stays behind the end screen: the follow camera would jump back.
                hold.Give(evacuated ? brain : null);
                survivor = null;
                heldHud = null;
                heldView = null;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void UseLadder(RescueLadder standIn) => ladder = standIn;
#endif
    }
}
