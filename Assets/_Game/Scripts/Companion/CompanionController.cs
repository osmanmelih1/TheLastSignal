using TheLastSignal.AI;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.Story;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Companion
{
    /// <summary>One opt-in, independent root for the current single-load session.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(200)]
    public sealed class CompanionController : MonoBehaviour
    {
        private const string ResourceKey = "TLS/Companion";
        // Starts the same build without her: for a presentation, or to compare frame times. No prefab does the same for good.
        private const string OffSwitch = "-tlsNoCompanion";
        [Tooltip("The only visual child. Keep the root at foot level.")]
        [SerializeField] private Transform visual = null;
        [Tooltip("Only for a foot-pivot primitive with no Animator.")]
        [SerializeField] private bool scalePlaceholder = false;
        [Tooltip("Optional capsule under the visual, off by default. It stands in when the model cannot be animated.")]
        [SerializeField] private GameObject standIn = null;
        [SerializeField, Min(0.15f)] private float cameraClearance = 0.48f;
        [SerializeField] private CompanionTravel travel = new();

        private CompanionAnimator adapter;
        private GameSession session;
        private ObjectiveSystem objectives;
        private PlayerMotor player;
        private Transform mark, look;
        private bool placed, needsMark, climbing, leftBehind;
        private float behindFor;
        private ChapterScene doorsOf;
        private PassageDoor back, on, near;
        // A picture that shows the whole room could keep her away for good.
        private const float UnseenPatience = 8f;
        private Renderer[] parts;
        private bool[] hiddenByUs;
        private bool hidden;
        private Vector3 visualScale;
        private float visualHeight;

        public static CompanionController Instance { get; private set; }
        public CompanionState State => travel.State;
        public bool IsPlaced => placed;
        public bool AtMark => placed && travel.AtMark;
        public bool IsCrouching => player && player.IsCrouching;
        /// <summary>Metres per second she really makes, for the sound of her steps.</summary>
        internal float Pace => travel.Pace;
        /// <summary>The lens is inside her body, so she is not drawn for this moment. In every other place she always is.</summary>
        internal bool InLens => hidden;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string FollowNote => travel.Note;
#endif
        /// <summary>The delivered model is shown, not the capsule.</summary>
        public bool ShowsModel { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            Instance = null;
            SceneManager.sceneLoaded -= Load;
            SceneManager.sceneLoaded += Load;
        }

        private static void Load(Scene scene, LoadSceneMode mode)
        {
            if (!CompanionPolicy.CanSpawn(mode == LoadSceneMode.Single, ChapterScene.Of(scene), Instance)) return;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), OffSwitch) >= 0) return;
            GameObject prefab = Resources.Load<GameObject>(ResourceKey);
            if (!prefab) return; // No asset is a deliberate opt-out, including in a build.
            if (!SafePrefab(prefab))
            {
                Debug.LogWarning("Companion skipped. Check the root, visual and component restrictions.", prefab);
                return;
            }
            GameSession owner = FindFirstObjectByType<GameSession>();
            if (!owner || owner.gameObject.scene != scene || !owner.PlayerHealth ||
                !owner.PlayerHealth.TryGetComponent(out PlayerMotor motor)) return;

            var companion = Instantiate(prefab).GetComponent<CompanionController>();
            companion.session = owner;
            companion.player = motor;
            companion.objectives = owner.GetComponent<ObjectiveSystem>();
            companion.travel.Bind(companion.transform, motor);
            companion.travel.Halt(CompanionState.Transition);
        }

        private static bool SafePrefab(GameObject prefab)
        {
            if (!prefab.activeSelf || !prefab.TryGetComponent(out CompanionController root) ||
                !root.enabled || !root.visual || root.visual.parent != root.transform || root.transform.childCount != 1 ||
                prefab.GetComponent<Renderer>() || prefab.GetComponent<Animator>() ||
                !root.visual.GetComponentInChildren<Renderer>(true)) return false;
            foreach (Transform part in prefab.GetComponentsInChildren<Transform>(true))
                if (part.CompareTag("Player")) return false;
            foreach (MonoBehaviour script in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                if (!script || script.gameObject != prefab ||
                    !(script is CompanionController || script is CompanionAnimator)) return false;
            int models = prefab.GetComponentsInChildren<Animator>(true).Length;
            return (models == 0 || models == 1 && !root.scalePlaceholder &&
                       prefab.TryGetComponent(out CompanionAnimator driver) && driver.enabled) &&
                   !prefab.GetComponentInChildren<Collider>(true) && !prefab.GetComponentInChildren<Rigidbody>(true) &&
                   !prefab.GetComponentInChildren<NavMeshAgent>(true) && !prefab.GetComponentInChildren<NavMeshObstacle>(true) &&
                   !prefab.GetComponentInChildren<AudioSource>(true) && !prefab.GetComponentInChildren<AudioListener>(true) &&
                   !prefab.GetComponentInChildren<Camera>(true) && !prefab.GetComponentInChildren<Light>(true);
        }

        private void Awake()
        {
            if (Instance && Instance != this)
            {
                gameObject.SetActive(false);
                return;
            }
            Instance = this;
            adapter = GetComponent<CompanionAnimator>();
            if (!visual || visual.parent != transform) return;
            Animator model = visual.GetComponentInChildren<Animator>(true);
            ShowsModel = model && model.gameObject.activeSelf && model.avatar && model.avatar.isValid && model.runtimeAnimatorController;
            if (standIn)
            {
                standIn.SetActive(!ShowsModel);
                scalePlaceholder |= !ShowsModel;
                if (model) model.gameObject.SetActive(ShowsModel);
            }
            parts = visual.GetComponentsInChildren<Renderer>(true);
            hiddenByUs = new bool[parts.Length];
            visualScale = visual.localScale;
            visualHeight = visual.localPosition.y;
            visual.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            if (!session || !player || !session.isActiveAndEnabled || session.IsRestarting ||
                !session.IsPlaying || SceneFlow.IsTransitioning || Time.timeScale <= 0f || Time.deltaTime <= 0f) return;

            ChapterScene chapter = ChapterScene.Find(ChapterStreamer.Current);
            ChapterAction action = CompanionPolicy.RouteChapter(chapter && chapter.IsAwake && chapter.IsStaged,
                chapter && chapter.gameObject.scene == gameObject.scene, ChapterStreamer.IsStreaming, placed);
            if (placed) travel.ReadSteps();
            if (action == ChapterAction.Cross || travel.Crossing && action is ChapterAction.Tick or ChapterAction.ChangeScene)
            {
                if (GoThrough(chapter, action != ChapterAction.Cross)) return;
                action = placed ? ChapterAction.Tick : ChapterAction.Place;
            }
            if (action == ChapterAction.ChangeScene)
            {
                // A revisit moves Current but not the player rig or the restart checkpoint.
                LeaveBehind();
                SceneManager.MoveGameObjectToScene(gameObject, chapter.gameObject.scene);
                return;
            }

            if (action == ChapterAction.Hold)
            {
                if (State != CompanionState.Transition) travel.Halt(CompanionState.Transition);
                if (placed) Present(false);
                return;
            }
            RescueFinale finale = objectives ? objectives.Finale : null;
            bool shot = finale && finale.gameObject.scene == gameObject.scene &&
                        finale.Phase is RescuePhase.Climbing or RescuePhase.Pullback or RescuePhase.Complete;
            if (action == ChapterAction.Place)
            {
                // Behind a closed door she comes in unseen, at the door if possible. At a start the curtain is still down.
                behindFor += Time.deltaTime;
                bool unseen = leftBehind && behindFor < UnseenPatience;
                Vector3? doorstep = null;
                if (leftBehind && Doorway(chapter, out Vector3 door, out Vector3 into)) doorstep = door + into * 0.55f;
                if (shot || !travel.Place(false, unseen, doorstep)) return;
                placed = true;
                leftBehind = false;
                visual.gameObject.SetActive(true);
            }
            if (needsMark && !Usable(mark)) ResumeFollow();
            travel.Tick(mark, look, shot);
            Present(climbing && travel.Policy.Cinematic);
        }

        /// <summary>The way through a doorway. False when it is over: she follows as usual, or has to be placed.</summary>
        private bool GoThrough(ChapterScene chapter, bool shut)
        {
            if (travel.Policy.Waiting) ResumeFollow();
            if (chapter.gameObject.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(gameObject, chapter.gameObject.scene);
            float inside = Doorway(chapter, out Vector3 door, out Vector3 into) ? Vector3.Dot(transform.position - door, into) : 1f;
            if (shut)
            {
                // In the picture she never vanishes: she stays in the doorway until the player looks away or she is inside.
                if (!travel.HasCrossed(inside) && travel.GivesUp(true))
                {
                    LeaveBehind();
                    return false;
                }
                // Outside the closed door there can be a NavMesh as well, and it runs under the door.
                if (inside > 0f && travel.TryLand()) return false;
            }
            else if (travel.Crossing && travel.GivesUp(inside <= 0f && near && near.IsClosed))
            {
                // As before: away until the door has closed. Then she comes in at the doorstep.
                LeaveBehind();
                return true;
            }
            travel.Cross(inside);
            Present(false);
            return true;
        }

        /// <summary>The door of this chapter that the player is at, and the way into the chapter.</summary>
        private bool Doorway(ChapterScene chapter, out Vector3 door, out Vector3 into)
        {
            door = into = default;
            near = null;
            if (doorsOf != chapter)
            {
                // Looking for an exit costs time in a chapter that has none.
                doorsOf = chapter;
                back = chapter.Entrance;
                on = chapter.Exit ? chapter.Exit.Door : null;
            }
            if (!back && !on) return false;
            Vector3 at = player.transform.position;
            bool entrance = back && (!on || (back.transform.position - at).sqrMagnitude <= (on.transform.position - at).sqrMagnitude);
            near = entrance ? back : on;
            Transform way = near.transform;
            door = way.position;
            into = entrance ? way.forward : -way.forward;
            return true;
        }

        private void LeaveBehind()
        {
            ResumeFollow();
            visual.gameObject.SetActive(false);
            placed = false;
            leftBehind = true;
            behindFor = 0f;
            travel.ForgetSteps();
            travel.Halt(CompanionState.Transition);
        }

        // Metres between the lens and the middle line of her body. The larger one ends it, so that nothing flickers.
        private const float LensIn = 0.28f, LensOut = 0.36f;

        private void Present(bool climb)
        {
            travel.Animate(adapter, climb);
            Expression();
            // Feet on the steps, not on the ramp the NavMesh makes of them. On a ladder and in a cabin the director's pose counts.
            Vector3 stand = visual.localPosition;
            stand.y = Mathf.Lerp(stand.y, visualHeight + (travel.Policy.Cinematic ? 0f : travel.Ground), 1f - Mathf.Exp(-14f * Time.deltaTime));
            visual.localPosition = stand;
            if (scalePlaceholder)
            {
                Vector3 target = visualScale;
                if (IsCrouching) target.y *= 0.65f;
                visual.localScale = Vector3.MoveTowards(visual.localScale, target, 3f * Time.deltaTime);
            }

            // Leave the player's camera, aim and visibility flags untouched. She is always drawn: a person who vanishes under
            // the crosshair or while the camera turns looks like a fault. Standing in the line of the view only makes her
            // step aside. The one exception is a lens inside her own body, where there is nothing but the inside of a coat.
            Camera lens = Camera.main;
            bool inside = false;
            travel.InTheLine = false;
            if (lens && !travel.Policy.Cinematic)
            {
                Vector3 toBody = transform.position + Vector3.up * (IsCrouching ? 0.7f : 1f) - lens.transform.position;
                Vector3 forward = lens.transform.forward;
                float depth = Vector3.Dot(toBody, forward), halfHeight = IsCrouching ? 0.45f : 0.7f;
                Vector3 offAxis = toBody - forward * Mathf.Max(0f, depth);
                offAxis.y -= Mathf.Clamp(offAxis.y, -halfHeight, halfHeight);
                travel.InTheLine = depth < Vector3.Distance(lens.transform.position, player.transform.position) + 0.5f &&
                                 offAxis.sqrMagnitude < cameraClearance * cameraClearance;
                toBody.y -= Mathf.Clamp(toBody.y, -halfHeight, halfHeight);
                inside = toBody.magnitude < (hidden ? LensOut : LensIn);
            }
            if (hidden == inside) return;
            hidden = inside;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!parts[i]) continue;
                if (hidden) hiddenByUs[i] = !parts[i].forceRenderingOff;
                if (hiddenByUs[i]) parts[i].forceRenderingOff = hidden;
            }
        }

        private bool Usable(Transform target) => target && target.gameObject.activeInHierarchy &&
            target.gameObject.scene == gameObject.scene;

        private bool CanDirect => placed && session && session.IsPlaying && !session.IsRestarting &&
            !SceneFlow.IsTransitioning && !ChapterStreamer.IsStreaming && ChapterStreamer.Current == gameObject.scene.name;

        /// <summary>Null position means stop here. Speech begins only at the mark.</summary>
        public bool WaitAt(Transform position = null, Transform face = null, bool talk = false)
        {
            if (!CanDirect || position && !Usable(position)) return false;
            mark = position;
            needsMark = position;
            look = face ? face : player.transform;
            travel.Policy.Wait(talk);
            travel.Halt(CompanionState.Wait);
            return true;
        }

        public void SetCinematic(bool suspend, bool ladderClimb = false)
        {
            if (!session) return;
            climbing = suspend && ladderClimb;
            if (!suspend && adapter) adapter.OnRungs(false, 0f, 0f);
            travel.Policy.Suspend(suspend);
            travel.Halt(suspend ? CompanionState.Cinematic : CompanionState.Idle);
        }

        /// <summary>Her clips in the hands of a director, or null without a model. Only while she is held for a cinematic.</summary>
        internal Cinematics.StagedClips Perform(bool on, float blend = 0.25f) => adapter && ShowsModel ? adapter.Perform(on, blend) : null;

        /// <summary>A node of her model by its name, also one that is switched off.</summary>
        internal Transform Part(string node)
        {
            foreach (Transform part in visual.GetComponentsInChildren<Transform>(true))
                if (part.name == node) return part;
            return null;
        }

        /// <summary>Only at a director-approved cut. Never moves the player or completes an objective.</summary>
        public bool TryPlaceForShot(Transform position, Transform face = null)
        {
            if (!CanDirect || !travel.Policy.Cinematic || !travel.PlaceAt(position)) return false;
            Vector3 forward = face ? face.position - transform.position : position.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(forward);
            return true;
        }

        /// <summary>Only while a director has taken her with <see cref="SetCinematic"/>: feet pose, off the ground as well.</summary>
        /// <param name="rungs">On the ladder: rungs climbed so far, which is the place in the climbing loop.</param>
        internal bool MoveForShot(Pose feet, bool ladderClimb, float rungs = 0f, float rungsPerSecond = 0f)
        {
            if (!travel.Policy.Cinematic) return false;
            climbing = ladderClimb;
            float dt = Time.deltaTime;
            travel.ShotPace = ladderClimb || dt <= 0f ? 0f : Vector3.ProjectOnPlane(feet.position - transform.position, Vector3.up).magnitude / dt;
            transform.SetPositionAndRotation(feet.position, feet.rotation);
            if (adapter) adapter.OnRungs(ladderClimb, rungs, rungsPerSecond);
            return true;
        }

        /// <summary>A line of hers is on the screen or the player speaks to her. Only the body and the face follow it.</summary>
        private void Expression()
        {
            if (!adapter || !ShowsModel) return;
            string speaker = OpeningDialogue.SpeakerNow ?? FinaleDialogue.SpeakerNow;
            adapter.Lips(speaker == "Morgan" && DialogueOutput.HasVoice ? OpeningDialogue.LineNow ?? FinaleDialogue.LineNow : null);
            adapter.Express(State, speaker == "Morgan", speaker != null, NearDanger(), travel.Pace);
        }

        private float dangerCheck;
        private bool danger;

        private bool NearDanger()
        {
            if ((dangerCheck -= Time.deltaTime) > 0f) return danger;
            dangerCheck = 0.4f;
            danger = false;
            foreach (NpcBrain npc in NpcBrain.Active)
                danger |= npc && npc.State is NpcState.Chase or NpcState.Attack && (npc.transform.position - transform.position).sqrMagnitude < 144f;
            return danger;
        }

        public void ResumeFollow()
        {
            mark = look = null;
            needsMark = climbing = false;
            travel.Policy.Resume();
            if (session) travel.Halt(CompanionState.Idle);
        }
    }
}
