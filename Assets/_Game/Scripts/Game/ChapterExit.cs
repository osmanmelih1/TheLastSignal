using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>
    /// The way out of a chapter: a real door and a trigger just behind it. On the last objective the next chapter is
    /// loaded beside this one, and the door opens when the player comes close and that chapter stands ready. Walking
    /// through reports the exit event. The hand-over itself is done by <see cref="ChapterStreamer"/>.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class ChapterExit : MonoBehaviour
    {
        [SerializeField] private string nextScene = "SilentHospital";
        [Tooltip("Optional objective event reported when the player walks through, for example reaching the entrance.")]
        [SerializeField] private string eventId;
        [SerializeField] private ObjectiveSystem objectives;
        [SerializeField] private GameSession session;
        [Tooltip("Keep off until the next chapter has its player, session and objectives.")]
        [SerializeField] private bool transitionEnabled;
        [Tooltip("This chapter's door in the shared doorway. It marks the doorway: floor centre and walking direction.")]
        [SerializeField] private PassageDoor door;
        [Tooltip("The next chapter starts loading in the background once the player is this close and on the last objective.")]
        [SerializeField, Min(0f)] private float preloadDistance = 40f;
        [Tooltip("The door opens at this distance.")]
        [SerializeField, Min(1f)] private float openDistance = 5f;
        [Tooltip("Camera arm in the doorway, short enough to pass under the lintel without a jump.")]
        [SerializeField, Min(0.5f)] private float doorwayArm = 2.2f;
        [Tooltip("The camera starts to draw in this far from the doorway.")]
        [SerializeField, Min(0f)] private float doorwayRange = 5f;
        [SerializeField] private Transform player;

        private bool loggedBlocked;
        private PlayerCamera playerCamera;
        private Health health;

        public bool TransitionEnabled => transitionEnabled;
        public string NextScene => nextScene;
        public PassageDoor Door => door;
        public Transform Player => player;
        internal float DoorwayArm => doorwayArm;
        private Transform Doorway => door ? door.transform : transform;
        /// <summary>Floor point in the middle of the doorway.</summary>
        public Vector3 PassageOrigin => Doorway.position;
        public Vector3 PassageForward => Doorway.forward;
        public float PassageYaw => Doorway.eulerAngles.y;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public string EventId => eventId;
#endif
        /// <summary>True after the chapter was completed here, whether or not the next scene was loaded.</summary>
        public bool Reached { get; private set; }
        /// <summary>Every objective is done and the living player walked through the doorway.</summary>
        internal bool CanLeave => Reached && session && session.IsPlaying && health && !health.IsDead;

        /// <summary>Metres past the door plane, along the walking direction.</summary>
        public float Depth(Vector3 point) => Vector3.Dot(point - PassageOrigin, PassageForward);

        private void Awake()
        {
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            GetComponent<Collider>().isTrigger = true;
            if (!player)
            {
                GameObject tagged = GameObject.FindWithTag("Player");
                if (tagged)
                    player = tagged.transform;
            }
            if (player)
            {
                playerCamera = player.GetComponent<PlayerCamera>();
                health = player.GetComponent<Health>();
            }
        }

        private void Update()
        {
            // While this chapter waits behind its door, the running session still belongs to the previous one.
            if (!transitionEnabled || !player || !session || !session.IsPlaying ||
                session.gameObject.scene != gameObject.scene)
                return;
            if (objectives && !objectives.IsComplete && objectives.CurrentIndex < objectives.StepCount - 1)
                return;
            float distance = Vector3.Distance(player.position, PassageOrigin);
            // Past the door the arm stays short until the door has closed behind the camera.
            if (playerCamera && distance < doorwayRange)
            {
                playerCamera.LimitArm(doorwayArm, ChapterStreamer.IsOpen(this) && Depth(player.position) > 0f
                    ? 0f : distance / Mathf.Max(0.01f, doorwayRange));
                playerCamera.FollowThrough(PassageOrigin, PassageForward);
            }
            if (ChapterStreamer.IsOpen(this))
                return;
            if (distance <= preloadDistance)
                ChapterStreamer.Preload(nextScene);
            if (distance <= openDistance)
                ChapterStreamer.Open(this);
        }

        private void OnTriggerEnter(Collider other) => TryExit(other);
        private void OnTriggerStay(Collider other) => TryExit(other);

        private void TryExit(Collider other)
        {
            if (Reached || !other.CompareTag("Player") || !session || !session.IsPlaying ||
                session.gameObject.scene != gameObject.scene)
                return;

            if (objectives && !string.IsNullOrEmpty(eventId))
                objectives.Report(eventId);
            if (objectives && !objectives.IsComplete)
                return;

            Reached = true;
            if (!transitionEnabled)
                LogBlockedOnce($"Chapter complete. Transition to {nextScene} is disabled until that chapter is integrated.");
            else if (!Application.CanStreamedLevelBeLoaded(nextScene))
                LogBlockedOnce($"Chapter complete, but {nextScene} is not in Build Settings.", true);
        }

        private void LogBlockedOnce(string message, bool error = false)
        {
            if (loggedBlocked)
                return;
            loggedBlocked = true;
            if (error) Debug.LogError(message, this);
            else Debug.Log(message, this);
        }
    }
}
