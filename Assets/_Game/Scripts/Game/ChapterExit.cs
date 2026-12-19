using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Trigger at the end of a chapter. Reports its event when the player enters, and once every objective is
    /// complete stores the player state in <see cref="ChapterCarryOver"/> and loads the next chapter. The load
    /// stays off until the next chapter is integrated and listed in Build Settings.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class ChapterExit : MonoBehaviour
    {
        [SerializeField] private string nextScene = "SilentHospital";
        [Tooltip("Optional objective event reported when the player enters, for example reaching the entrance.")]
        [SerializeField] private string eventId;
        [SerializeField] private ObjectiveSystem objectives;
        [SerializeField] private GameSession session;
        [Tooltip("Keep off until the next chapter has its player, session and objectives.")]
        [SerializeField] private bool transitionEnabled;

        private bool loading;
        private bool loggedBlocked;

        public bool TransitionEnabled => transitionEnabled;
        public string NextScene => nextScene;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public string EventId => eventId;
#endif
        /// <summary>True after the chapter was completed here, whether or not the next scene was loaded.</summary>
        public bool Reached { get; private set; }

        private void Awake()
        {
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other) => TryExit(other);
        private void OnTriggerStay(Collider other) => TryExit(other);

        private void TryExit(Collider other)
        {
            if (loading || !other.CompareTag("Player") || !session || !session.IsPlaying)
                return;

            if (objectives && !string.IsNullOrEmpty(eventId))
                objectives.Report(eventId);
            if (objectives && !objectives.IsComplete)
                return;

            Reached = true;
            if (!transitionEnabled)
            {
                LogBlockedOnce($"Chapter complete. Transition to {nextScene} is disabled until that chapter is integrated.");
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(nextScene))
            {
                LogBlockedOnce($"Chapter complete, but {nextScene} is not in Build Settings.", true);
                return;
            }

            Health health = other.GetComponentInParent<Health>();
            ChapterCarryOver.Store(nextScene, PlayerSnapshot.Capture(health, health ? health.GetComponent<Inventory>() : null));
            loading = true;
            SceneManager.LoadScene(nextScene);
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
