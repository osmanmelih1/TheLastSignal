using TheLastSignal.Combat;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.Story;
using TheLastSignal.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// The 25 seconds between "New Game" and the first step. It plays once for a new game, not after a restart from later on
    /// and not when a chapter is opened directly. At the end nothing is cut: the player's camera already stands where the
    /// last picture was taken, Tony walks on and the light and the music run out during play.
    /// Runs last, so that its camera wins over the player's while both are awake.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(300)]
    public sealed class OpeningCinematic : MonoBehaviour
    {
        internal enum Part { Off, Waiting, Playing, Afterglow }

        [SerializeField] private CinematicReel reel = null;
        [Tooltip("Optional pages in English for the open notebook.")]
        [SerializeField] private GameObject englishPages = null;
        [Tooltip("The player's camera wakes this long before the end and settles in the place of the last picture.")]
        [SerializeField, Range(0.05f, 0.3f)] private float cameraAhead = 0.28f;

        [Tooltip("Length of the camera arm the last picture was laid out for. The player's own is shorter and is reached softly afterwards.")]
        [SerializeField, Range(2f, 6f)] private float lastArm = 4f;

        private const float LongestWait = 8f, WalkPace = 1.2f, WalkOut = 0.45f, SkipSound = 0.3f, SkipLight = 1f, Tidy = 0.6f, ArmSeconds = 3f, NearClip = 0.05f;
        // Where the last picture leaves the player: the way the camera looks.
        private const float LastYaw = 28f, LastPitch = 7f;

        /// <summary>A new game has begun and its opening has neither ended nor been skipped.</summary>
        internal static bool Wanted { get; set; }
        internal static OpeningCinematic Instance { get; private set; }

        internal Part Now { get; private set; }
        internal float Second { get; private set; }
        internal CinematicStage Stage { get; private set; }
        internal bool WasSkipped { get; private set; }
        /// <summary>How far the player's own camera stood from the last picture: metres, degrees, degrees of the lens.</summary>
        internal Vector3 HandoverError { get; private set; }

        private readonly PlayerHold hold = new();
        private GameSession session;
        private SessionHud hud;
        private Health player;
        private PlayerMotor motor;
        private PlayerCamera view;
        private PlayerAnimationDriver driver;
        private Camera lens;
        private CinemachineBrain brain;
        private CompanionController morgan;
        private Transform grip, open, closed;
        private GameObject pages;
        private Pose coastFrom;
        private float waited, coast, tidy, near, strength = 1f;
        private bool cameraAwake;
        private int layers;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            Wanted = false;
            Instance = null;
        }

        private void Start()
        {
            Instance = this;
            if (!Wanted) return;
            session = GetComponent<GameSession>();
            player = session ? session.PlayerHealth : null;
            hud = FindFirstObjectByType<SessionHud>();
            var gameplay = FindFirstObjectByType<SandboxHud>();
            lens = Camera.main;
            if (!reel || !reel.IsComplete || !player || !hud || !lens || !lens.TryGetComponent(out brain) ||
                !player.TryGetComponent(out motor) || !player.TryGetComponent(out view) || !player.TryGetComponent(out driver))
            {
                Debug.LogError("The opening cannot play: its reel, the player, the camera or the interface is missing.", this);
                Wanted = false;
                return;
            }
            near = lens.nearClipPlane;
            layers = motor.GroundMask;
            hold.Take(player, brain, gameplay ? gameplay.GetComponent<Canvas>() : null);
            hud.SetCinematic(true);
            driver.Direct(0f);
            ChapterScene chapter = ChapterScene.Of(gameObject.scene);
            Stage = new CinematicStage(reel, null, hud.transform, chapter ? chapter.Stops : 0f, VoicePriority.Opening);
            Stage.Look.Hold(1f);
            Now = Part.Waiting;
        }

        private void Update()
        {
            if (Now == Part.Off) return;
            if (!session || session.IsRestarting) return;
            if (!session.IsPlaying || Time.deltaTime <= 0f)
            {
                if (Now != Part.Afterglow) Stage.Score.Hide();
                return;
            }
            if (Now == Part.Waiting) Wait();
            else if (Now == Part.Playing) Play();
            else Glow();
        }

        // The curtain is down until both stand there and every sound can start at once.
        private void Wait()
        {
            Stage.Look.Hold(1f);
            waited += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            morgan = CompanionController.Instance;
            bool here = morgan && morgan.IsPlaced && morgan.ShowsModel;
            if (SceneFlow.IsTransitioning || (!here || !Stage.Score.Ready) && waited < LongestWait) return;
            Animator model = player.GetComponentInChildren<Animator>();
            if (!here || !model || !Stage.Begin())
            {
                Debug.LogWarning($"The opening is left out: companion {here}, model {(bool)model}.", this);
                Leave(true);
                return;
            }
            morgan.SetCinematic(true);
            Stage.Cast(new StagedClips(model), morgan);
            grip = morgan.Part("NotebookGrip");
            open = morgan.Part("TLS_Duru_NotebookOpen");
            closed = morgan.Part("TLS_Duru_NotebookClosed");
            if (englishPages && open && open.GetComponentInChildren<MeshFilter>(true) is { } sheet)
            {
                pages = Instantiate(englishPages, sheet.transform, false);
                pages.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            lens.nearClipPlane = Mathf.Min(near, NearClip);
            ScreenFader.Fade(0f, 0.01f); // the black belongs to the table from here on
            Now = Part.Playing;
            Show(0f);
        }

        private void Play()
        {
            if (Keyboard.current?.xKey.wasPressedThisFrame == true)
            {
                Skip();
                return;
            }
            float second = Second + Mathf.Min(Time.deltaTime, 0.1f);
            if (second < reel.Seconds)
            {
                Show(second);
                return;
            }
            Second = second;
            HandOver(true);
        }

        private void Show(float second)
        {
            Second = second;
            motor.PoseForShot(OnGround(Stage.Root(CinematicStage.Tony, second)));
            morgan.MoveForShot(OnGround(Stage.Root(CinematicStage.Morgan, second)), false);
            // The walk is in the parameters already when the clip ends.
            driver.Direct(second > reel.Seconds - 0.5f ? WalkPace : 0f);
            Stage.Act(second);
            if (!cameraAwake && second >= reel.Seconds - cameraAhead) WakeCamera();
            if (cameraAwake) Settle();
        }

        private void WakeCamera()
        {
            cameraAwake = true;
            lens.nearClipPlane = near;
            view.SetView(LastYaw, LastPitch);
            hold.Return(brain);
        }

        // In the place of the last picture, not trailing behind him.
        private void Settle()
        {
            view.ComeFrom(lastArm, ArmSeconds);
            view.Settle();
        }

        private void LateUpdate()
        {
            if (Now == Part.Playing)
            {
                Pose own = new(lens.transform.position, lens.transform.rotation);
                float fov = lens.fieldOfView;
                Stage.Film(lens, Second);
                if (cameraAwake) HandoverError = new Vector3(Vector3.Distance(own.position, lens.transform.position),
                    Quaternion.Angle(own.rotation, lens.transform.rotation), Mathf.Abs(fov - lens.fieldOfView));
            }
            if (Now != Part.Afterglow || tidy <= 0f || !morgan) return;
            tidy -= Time.deltaTime;
            if (grip) grip.SetLocalPositionAndRotation(CinematicStage.GripPlace, CinematicStage.GripTurn);
            if (open) open.gameObject.SetActive(false);
            if (closed) closed.gameObject.SetActive(false);
        }

        /// <summary>The table knows the ground of another scene. Here both stand on this one.</summary>
        private Pose OnGround(Pose pose)
        {
            if (Physics.Raycast(pose.position + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 4f, layers, QueryTriggerInteraction.Ignore))
                pose.position.y = hit.point.y;
            return pose;
        }

        /// <summary>From any frame on: both at their last places, control at once, sound and light out softly.</summary>
        internal void Skip()
        {
            if (Now != Part.Playing) return;
            WasSkipped = true;
            Second = reel.Seconds;
            HandOver(false);
        }

        private void HandOver(bool walking)
        {
            float end = reel.Seconds - 0.001f, past = walking ? (Second - reel.Seconds) * WalkPace : 0f;
            Pose his = Stage.Root(CinematicStage.Tony, end), hers = Stage.Root(CinematicStage.Morgan, end);
            his.position += his.forward * past;
            hers.position += hers.forward * past;
            motor.PoseForShot(OnGround(his));
            coastFrom = hers;
            morgan.MoveForShot(OnGround(hers), false);
            Physics.SyncTransforms();
            if (!cameraAwake) WakeCamera();
            Settle();
            var tony = new StagedClips(player.GetComponentInChildren<Animator>());
            tony.Leave(0, walking ? "Move_Unarmed" : "Idle_Unarmed", walking ? 0.25f : 0f);
            Stage.Dismiss(walking ? 0.25f : 0f);
            driver.Direct(null);
            Leave(false);
            if (walking) motor.Coast(his.forward * WalkPace, WalkOut);
            coast = walking ? WalkOut : 0f;
            tidy = Tidy;
            if (coast <= 0f) morgan.SetCinematic(false);
            if (!walking) Stage.Score.FadeOut(SkipSound);
            Stage.Score.EndSpeech();
            Stage.Score.Over = true; // the music and the forest run out by themselves
            Now = Part.Afterglow;
        }

        private void Leave(bool silent)
        {
            Wanted = false;
            hold.Give();
            driver.Direct(null);
            hud.SetCinematic(false);
            if (pages) Destroy(pages);
            pages = null;
            if (!silent) return;
            Stage.Dispose();
            Stage = null;
            Now = Part.Off;
        }

        // The player already plays. The grade and the fill of the sky go on their way out, the music and the forest end.
        private void Glow()
        {
            Second += Time.deltaTime;
            if (coast > 0f)
            {
                float before = Eased(coast);
                coast = Mathf.Max(0f, coast - Time.deltaTime);
                coastFrom.position += coastFrom.forward * (before - Eased(coast));
                morgan.MoveForShot(OnGround(coastFrom), false);
                if (coast <= 0f) morgan.SetCinematic(false);
            }
            if (WasSkipped)
            {
                strength = Mathf.MoveTowards(strength, 0f, Time.deltaTime / SkipLight);
                Stage.Look.Hold(Mathf.MoveTowards(Stage.Look.Black, 0f, Time.deltaTime / SkipSound));
                Stage.Look.Show(reel.Seconds, default, false, strength);
            }
            else if (Stage.Score) Stage.Score.Tick(Second);
            if (!WasSkipped) Stage.Look.Show(Second, default, false);
            bool dark = WasSkipped ? strength <= 0f : Stage.Look.Weight <= 0f;
            if (!dark || coast > 0f || tidy > 0f || Stage.Score && !WasSkipped) return;
            Stage.Dispose();
            Stage = null;
            Now = Part.Off;
        }

        // Metres still to go when this many seconds of the walk-out are left.
        private static float Eased(float left) => WalkPace * left * left / (2f * WalkOut);

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Stage?.Dispose();
        }
    }
}
