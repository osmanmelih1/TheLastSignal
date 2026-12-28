using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Trigger volume that reports an objective event when the player enters it, such as reaching a tutorial
    /// point. Only completes the objective while that event is the current step; entering early does nothing.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class ObjectiveZone : MonoBehaviour
    {
        [SerializeField] private string eventId;
        [SerializeField] private ObjectiveSystem objectives;

        public string EventId => eventId;

        private void Awake()
        {
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other) => TryReport(other);

        // Covers a player that is already inside when the step becomes current.
        private void OnTriggerStay(Collider other) => TryReport(other);

        private void TryReport(Collider other)
        {
            if (objectives && !string.IsNullOrEmpty(eventId) && other.CompareTag("Player"))
                objectives.Report(eventId);
        }
    }
}
