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

        public bool IsActivated { get; private set; }
        public string EventId => eventId;
        public event Action Activated;

        private void Awake()
        {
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
                return prompt;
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

            IsActivated = true;
            if (indicator)
            {
                var block = new MaterialPropertyBlock();
                indicator.GetPropertyBlock(block);
                block.SetColor("_BaseColor", activeColor);
                indicator.SetPropertyBlock(block);
            }
            if (soundRadius > 0f)
                SoundBus.Publish(transform.position, soundRadius, soundKind, gameObject);
            Activated?.Invoke();
            if (objectives && !string.IsNullOrEmpty(eventId))
                objectives.Report(eventId);
            return true;
        }
    }
}
