using System;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// One-shot interactable such as a generator or radio. Can require a quest item, another switch and the
    /// objective order. Reports its event id to the <see cref="ObjectiveSystem"/> and may emit a gameplay sound.
    /// With a <see cref="WirePuzzle"/> beside it, the interaction opens that panel until its cables are connected.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class ObjectiveSwitch : MonoBehaviour, IInteractable
    {
        [SerializeField] private string prompt = "Activate";
        [SerializeField] private string activatedPrompt = string.Empty;
        [Tooltip("Objective event id reported on activation.")]
        [SerializeField] private string eventId;
        [Tooltip("Optional quest item the player must hold.")]
        [SerializeField] private string requiredItemId;
        [Tooltip("Optional progress flag kept in chapter snapshots after activation.")]
        [SerializeField] private string progressItemId;
        [SerializeField] private string missingItemPrompt = "Requires an item";
        [Tooltip("Optional switch that must be active first.")]
        [SerializeField] private ObjectiveSwitch prerequisite;
        [SerializeField] private string missingPrerequisitePrompt = "No power";
        [SerializeField] private ObjectiveSystem objectives;
        [Header("Noise on activation")]
        [SerializeField, Min(0f)] private float soundRadius;
        [SerializeField] private SoundKind soundKind = SoundKind.Alarm;
        [Tooltip("Optional renderer tinted when active.")]
        [SerializeField] private Renderer indicator;
        [SerializeField] private Color activeColor = new(0.2f, 0.9f, 0.3f);

        private Inventory viewer;
        private WirePuzzle puzzle;

        private bool activated;
        private string stateKey;

        /// <summary>
        /// Also true in a chapter that was loaded again after it was used here. Listeners such as
        /// <see cref="SwitchActivationToggle"/> read it when they wake, possibly before this object does, so it is looked
        /// up on demand. Nothing is raised for it: the alarm and the wave belong to the first activation.
        /// </summary>
        public bool IsActivated
        {
            get
            {
                if (stateKey == null && Application.isPlaying)
                {
                    stateKey = string.IsNullOrEmpty(eventId) ? WorldState.KeyOf(this)
                        : WorldState.KeyOfEvent(gameObject.scene.name, eventId);
                    if (WorldState.IsSet(stateKey))
                    {
                        activated = true;
                        ShowActive();
                    }
                }
                return activated;
            }
        }
        public string EventId => eventId;
        public event Action Activated;
        /// <summary>Raised after <see cref="Activated"/> for every switch, for things that stand in another chapter.</summary>
        public static event Action<ObjectiveSwitch> AnyActivated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => AnyActivated = null;

        private void Awake()
        {
            puzzle = GetComponent<WirePuzzle>();
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            GameObject player = GameObject.FindWithTag("Player");
            if (player)
                viewer = player.GetComponent<Inventory>();
        }

        public string Prompt
        {
            get
            {
                if (IsActivated)
                    return activatedPrompt;
                if (prerequisite && !prerequisite.IsActivated)
                    return missingPrerequisitePrompt;
                if (objectives && !objectives.IsAvailable(eventId))
                    return "Not yet";
                if (!string.IsNullOrEmpty(requiredItemId) && viewer && !viewer.HasQuestItem(requiredItemId))
                    return missingItemPrompt;
                return puzzle && !puzzle.IsSolved ? puzzle.Prompt : prompt;
            }
        }

        public bool CanActivate(Inventory inventory) =>
            !IsActivated && isActiveAndEnabled && inventory &&
            (!prerequisite || prerequisite.IsActivated) &&
            (!objectives || objectives.IsAvailable(eventId)) &&
            (string.IsNullOrEmpty(requiredItemId) || inventory.HasQuestItem(requiredItemId));

        public bool TryInteract(Inventory inventory)
        {
            if (!CanActivate(inventory))
                return false;
            if (puzzle && !puzzle.IsSolved)
                return puzzle.TryOpen(inventory);

            activated = true;
            WorldState.Set(stateKey, true);
            if (!string.IsNullOrWhiteSpace(progressItemId))
                inventory.TryAddQuestItem(progressItemId);
            ShowActive();
            if (soundRadius > 0f)
                SoundBus.Publish(transform.position, soundRadius, soundKind, gameObject);
            Activated?.Invoke();
            AnyActivated?.Invoke(this);
            if (objectives && !string.IsNullOrEmpty(eventId))
                objectives.Report(eventId);
            return true;
        }

        private void ShowActive()
        {
            if (!indicator)
                return;
            var block = new MaterialPropertyBlock();
            indicator.GetPropertyBlock(block);
            block.SetColor("_BaseColor", activeColor);
            indicator.SetPropertyBlock(block);
        }
    }
}
