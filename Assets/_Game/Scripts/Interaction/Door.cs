using System;
using System.Collections;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// A door panel that opens once. Can require a quest item, a powered <see cref="ObjectiveSwitch"/> and the
    /// objective order. The collider moves with the panel, so what looks closed is closed: the way is free exactly as
    /// far as the panel has moved. A carving <see cref="NavMeshObstacle"/> blocks NPC paths until the door has opened.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class Door : MonoBehaviour, IInteractable
    {
        [SerializeField] private string prompt = "Open door";
        [SerializeField] private string lockedPrompt = "Locked";
        [Tooltip("Objective event id reported when the door opens.")]
        [SerializeField] private string eventId;
        [Tooltip("Optional quest item the player must hold.")]
        [SerializeField] private string requiredItemId;
        [Tooltip("Optional switch, such as a generator, that must be active first.")]
        [SerializeField] private ObjectiveSwitch requiredSwitch;
        [SerializeField] private ObjectiveSystem objectives;
        [SerializeField] private Vector3 openOffset = new(0f, 2.6f, 0f);
        [SerializeField, Min(0.05f)] private float openDuration = 0.8f;

        private Vector3 closedAt;
        private bool sliding;
        private string stateKey;
        private NavMeshObstacle obstacle;
        private Inventory viewer;

        public bool IsOpen { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public string EventId => eventId;
#endif
        public event Action Opened;

        private void Awake()
        {
            obstacle = GetComponent<NavMeshObstacle>();
            closedAt = transform.position;
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            GameObject player = GameObject.FindWithTag("Player");
            if (player)
                viewer = player.GetComponent<Inventory>();
        }

        // A chapter loaded again shows the door the player already opened, without sound, animation or a second report.
        private void Start()
        {
            stateKey = WorldState.KeyOf(this);
            if (IsOpen || !WorldState.IsSet(stateKey))
                return;
            IsOpen = true;
            Rest();
        }

        // The chapter can be switched off while the panel still moves.
        private void OnDisable()
        {
            if (sliding)
                Rest();
        }

        private void Rest()
        {
            sliding = false;
            transform.position = closedAt + openOffset;
            if (obstacle)
                obstacle.enabled = false;
        }

        public string Prompt => IsOpen ? string.Empty : IsUnlocked(viewer) ? prompt : lockedPrompt;

        private bool IsUnlocked(Inventory inventory) =>
            (!requiredSwitch || requiredSwitch.IsActivated) &&
            (!objectives || objectives.IsAvailable(eventId)) &&
            (string.IsNullOrEmpty(requiredItemId) || (inventory && inventory.HasQuestItem(requiredItemId)));

        public bool TryInteract(Inventory inventory)
        {
            if (IsOpen || !isActiveAndEnabled || !inventory || !IsUnlocked(inventory))
                return false;

            IsOpen = true;
            WorldState.Set(stateKey ?? WorldState.KeyOf(this), true);
            StartCoroutine(Slide());
            Opened?.Invoke();
            if (objectives && !string.IsNullOrEmpty(eventId))
                objectives.Report(eventId);
            return true;
        }

        private IEnumerator Slide()
        {
            sliding = true;
            Vector3 end = closedAt + openOffset;
            for (float t = 0f; t < openDuration; t += Time.deltaTime)
            {
                transform.position = Vector3.Lerp(closedAt, end, t / openDuration);
                yield return null;
            }
            Rest();
        }
    }
}
