using TheLastSignal.Config;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Scene-local bridge between the final objectives, the radio terminal, the last defense, the aircraft and the
    /// controlled shot. It stands in the chapter's scene and not on the session: a chapter entered on foot keeps the
    /// player, camera and session that walked in, so <see cref="ObjectiveSystem"/> connects them when the chapter begins.
    /// </summary>
    [DefaultExecutionOrder(-20), DisallowMultipleComponent]
    public sealed class RescueFinale : MonoBehaviour
    {
        [SerializeField] private SignalTerminal terminal = null;
        [SerializeField] private EnemyWaveSpawner defenseWave = null;
        [SerializeField] private RescueFlight flight = null;
        [SerializeField] private RescuePoint point = null;
        [SerializeField] private RescueShot shot = null;
        [Header("Scaled seconds")]
        [SerializeField, Min(0.1f)] private float approachSeconds = 6f;
        [SerializeField, Min(0.1f)] private float deploymentSeconds = 2f;
        [SerializeField, Min(0.1f)] private float climbSeconds = 3.5f;
        [SerializeField, Min(0.1f)] private float pullbackSeconds = 3f;
        [Tooltip("Instead of the pullback, when the aircraft has a way to fly off.")]
        [SerializeField, Min(0.1f)] private float departureSeconds = 11f;

        private readonly RescueTimeline timeline = new();
        private ObjectiveSystem objectives;
        private GameSession session;
        private RescueShot activeShot;
        private RescueFlight preparedFlight;
        private RescuePoint openPoint;
        private bool reportedFailure;
        private bool finishing;

        public RescuePhase Phase => timeline.Phase;
        public float Progress => timeline.Progress;
        public RescuePoint Point => point;
        internal RescueShot Shot => shot;
        internal SignalTerminal Terminal => terminal;
        internal EnemyWaveSpawner DefenseWave => defenseWave;
        internal bool DefenseReady => defenseWave && defenseWave.IsDefenseOf(objectives) && !defenseWave.HasStarted;

        private bool Alive => session && !session.IsOver && !session.IsRestarting && !SceneFlow.IsTransitioning &&
            session.PlayerHealth && !session.PlayerHealth.IsDead;
        private bool Playing => Alive && session.isActiveAndEnabled && session.IsPlaying && Time.timeScale > 0f;
        private bool FinalStep => objectives && objectives.isActiveAndEnabled &&
            objectives.CurrentIndex == objectives.StepCount - 1 &&
            objectives.Current is { Kind: ObjectiveSequence.Kind.Evacuate };
        private bool InShot => Phase is RescuePhase.Climbing or RescuePhase.Pullback;
        internal bool CanBoard => isActiveAndEnabled && Phase == RescuePhase.Ready && Playing && FinalStep &&
            openPoint && openPoint == point && point.IsOpenFor(this) && point.IsConfigured &&
            flight && flight == preparedFlight && flight.InFlight && flight.LadderVisible &&
            shot && shot.CanStart(session.PlayerHealth);

        // Neither Close nor Prepare may deactivate a controller, the player, the HUD or the other rig.
        private bool Configured => flight && flight.IsConfigured && shot && shot.IsConfigured &&
            point && point.IsConfigured && defenseWave && session && session.PlayerHealth &&
            !transform.IsChildOf(point.transform) && !flight.transform.IsChildOf(point.transform) &&
            !flight.UnderTrigger(point.transform) &&
            !session.PlayerHealth.transform.IsChildOf(point.transform) && !flight.Carries(transform) &&
            !flight.Carries(point.transform) && !flight.Carries(session.PlayerHealth.transform) &&
            shot.SafeParents(flight, point.transform);

        /// <summary>
        /// Binds this scene's rescue to the running objectives, session and player. Called once, when the chapter begins:
        /// on a direct start or restart, or on the frame the player walks in. False when anything is missing.
        /// </summary>
        internal bool Connect(ObjectiveSystem owner, GameSession chapter, Inventory player)
        {
            if (!isActiveAndEnabled || !owner || !chapter || !chapter.PlayerHealth || !player || !shot || !terminal || !defenseWave)
                return false;
            Listen(false);
            objectives = owner;
            session = chapter;
            Listen(true);
            shot.Bind(chapter.PlayerHealth);
            if (!Configured || !defenseWave.BindDefense(owner, chapter) || !terminal.Bind(owner, chapter, player))
                return false;
            Prepare();
            return true;
        }

        private void Listen(bool on)
        {
            if (objectives) objectives.StepStarted -= HandleStep;
            if (session) session.StateChanged -= HandleState;
            if (!on) return;
            objectives.StepStarted += HandleStep;
            session.StateChanged += HandleState;
        }

        private void Prepare()
        {
            preparedFlight = flight;
            flight.Prepare();
            point.Close();
        }

        private void OnEnable()
        {
            if (objectives && session) Listen(true);
        }

        private void OnDisable()
        {
            Listen(false);
            // A chapter that is left before the transmission is switched off as a whole. Nothing is running then.
            if (gameObject.scene.isLoaded && Phase is not (RescuePhase.Waiting or RescuePhase.Complete or RescuePhase.Cancelled))
                StopAttempt(!Alive);
        }

        private void HandleState(GameState previous, GameState next)
        {
            if (next == GameState.Lost || (next == GameState.Won && !finishing))
                StopAttempt(true);
        }

        private void HandleStep(int index)
        {
            if (Phase == RescuePhase.Waiting && FinalStep && Playing) TryApproach();
        }

        private void TryApproach()
        {
            // The defense objective has ended even if the camera or aircraft is temporarily unavailable.
            if (defenseWave && defenseWave.enabled) defenseWave.enabled = false;
            if (!Configured || !shot.CanStart(session.PlayerHealth))
            {
                ReportFailure();
                return;
            }
            if (preparedFlight != flight) Prepare();
            if (!timeline.Begin()) return;
            flight.Arrive();
        }

        private void OpenLadder()
        {
            openPoint = point;
            point.Open(this, session.PlayerHealth.transform, shot.View, shot.GameplayHud);
            reportedFailure = false;
        }

        private void CloseLadder()
        {
            if (openPoint) openPoint.Close();
            openPoint = null;
        }

        internal bool TryBoard(RescuePoint source)
        {
            if (!source || source != point || !CanBoard || !Configured || !timeline.Board()) return false;
            CloseLadder();
            activeShot = shot;
            shot.Begin(session.PlayerHealth, flight);
            if (!InShot || !activeShot || !activeShot.HasControl)
            {
                if (InShot) StopAttempt(!Alive);
                return false;
            }
            flight.Board();
            return true;
        }

        /// <summary>Cancel only the climb/camera shot. The player must interact again to evacuate.</summary>
        public bool CancelBoarding()
        {
            if (!isActiveAndEnabled || !Alive || !FinalStep || !timeline.ReturnToLadder()) return false;
            ReleaseShot(false);
            if (Configured && flight == preparedFlight && flight.InFlight && flight.LadderVisible &&
                shot.CanStart(session.PlayerHealth))
            {
                flight.RestoreHover();
                OpenLadder();
            }
            else StopAttempt(!Alive);
            return true;
        }

        private void Update()
        {
            if (!objectives || !session || Phase is RescuePhase.Complete or RescuePhase.Cancelled) return;
            // SceneFlow can still be fading in during the first update of the new chapter.
            if (Phase == RescuePhase.Waiting && !FinalStep) return;
            if (!Alive)
            {
                StopAttempt(true);
                return;
            }
            if (Phase == RescuePhase.Waiting)
            {
                // Also covers a missed StepStarted event while disabled, or a repaired binding.
                if (Playing && FinalStep) TryApproach();
                return;
            }

            if (!AttemptValid())
            {
                StopAttempt(false);
                ReportFailure();
                return;
            }
            if (!Playing) return;
            if (InShot && Keyboard.current?.backspaceKey.wasPressedThisFrame == true)
            {
                CancelBoarding();
                return;
            }
            if (Phase == RescuePhase.Pullback && Keyboard.current?.xKey.wasPressedThisFrame == true) activeShot.SkipEnding();

            RescuePhase previous = Phase;
            float ending = previous == RescuePhase.Pullback ? activeShot.EndingSeconds : 0f;
            float duration = previous switch
            {
                RescuePhase.Approach => approachSeconds,
                RescuePhase.Deploying => deploymentSeconds,
                RescuePhase.Climbing => activeShot.ClimbSeconds(climbSeconds),
                _ => ending > 0f ? ending : flight.Departs ? departureSeconds : pullbackSeconds
            };
            timeline.Tick(Time.deltaTime, duration);
            float sample = Phase == previous ? Progress : 1f;
            // The last talk begins in the hover. The way off keeps its own length and ends with the picture.
            flight.Show(previous, ending > departureSeconds ? Mathf.InverseLerp(1f - departureSeconds / ending, 1f, sample) : sample, Time.deltaTime);
            shot.Show(previous, sample);
            if (previous == RescuePhase.Climbing && Phase == RescuePhase.Pullback && activeShot.Stage != null) flight.StowLadder(true);
            if (ending > 0f && activeShot.EndingSkipped) timeline.Conclude();
            if (Phase == previous) return;
            if (Phase == RescuePhase.Ready) OpenLadder();
            if (Phase == RescuePhase.Complete) Finish();
        }

        private bool AttemptValid()
        {
            if (!session.isActiveAndEnabled || !FinalStep || !Configured || preparedFlight != flight || !flight.InFlight)
                return false;
            if (InShot)
                return flight.LadderVisible && activeShot && activeShot == shot && activeShot.HasControl;
            if (Phase == RescuePhase.Ready && (!flight.LadderVisible || openPoint != point || !point.IsOpenFor(this)))
                return false;
            return shot.CanStart(session.PlayerHealth);
        }

        private void Finish()
        {
            // Complete is required by ObjectiveSystem, but sampling the last frame alone cannot grant victory.
            finishing = true;
            try
            {
                if (Playing && FinalStep && activeShot && activeShot.HasControl)
                    objectives.FinishEvacuation(this);
            }
            finally
            {
                finishing = false;
                if (session && session.State == GameState.Won && objectives && objectives.IsComplete)
                {
                    ReleaseShot(true);
                    if (preparedFlight) preparedFlight.StopFlight(true);
                }
                else
                {
                    StopAttempt(!Alive);
                    if (Alive) ReportFailure();
                }
            }
        }

        private void ReleaseShot(bool evacuated)
        {
            var held = activeShot;
            activeShot = null;
            if (held) held.Release(evacuated);
        }

        private void StopAttempt(bool terminal)
        {
            if (terminal) timeline.Cancel();
            else timeline.Interrupt();
            ReleaseShot(false);
            CloseLadder();
            if (preparedFlight) preparedFlight.StopFlight(false);
        }

        private void ReportFailure()
        {
            if (reportedFailure) return;
            reportedFailure = true;
            Debug.LogError("Rescue interrupted. Check the final objective, wave, player, camera, HUD and aircraft. " +
                "A valid evacuation will retry when the bindings are available.", this);
        }
    }
}
