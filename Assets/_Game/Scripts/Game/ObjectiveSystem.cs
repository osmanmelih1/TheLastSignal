using System;
using TheLastSignal.Config;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Runs an <see cref="ObjectiveSequence"/> in order. Only the current step can complete; each step completes
    /// once. Completing the last step wins the <see cref="GameSession"/> unless <c>winOnComplete</c> is off, as in
    /// intermediate chapters that end at a <see cref="ChapterExit"/>. Survive timers run only while playing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObjectiveSystem : MonoBehaviour
    {
        [SerializeField] private ObjectiveSequence sequence;
        [SerializeField] private GameSession session;
        [Tooltip("Leave empty to use the Inventory on the object tagged Player.")]
        [SerializeField] private Inventory inventory;
        [Tooltip("Off for intermediate chapters: completing the sequence must not end the game.")]
        [SerializeField] private bool winOnComplete = true;

        public int CurrentIndex { get; private set; }
        public bool IsComplete => sequence && CurrentIndex >= sequence.Count;
        public float TimeRemaining { get; private set; }
        public int StepCount => sequence ? sequence.Count : 0;

        public ObjectiveSequence.Step? Current =>
            sequence && CurrentIndex < sequence.Count ? sequence[CurrentIndex] : null;

        /// <summary>Raised when a step becomes current. Also raised for the first step on Start.</summary>
        public event Action<int> StepStarted;
        public event Action<int> StepCompleted;
        public event Action AllCompleted;

        private void Awake()
        {
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            if (!inventory)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                    inventory = player.GetComponent<Inventory>();
            }

            if (!sequence || !session || !inventory)
            {
                Debug.LogError("ObjectiveSystem requires an ObjectiveSequence, a GameSession and the player's Inventory.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (inventory)
                inventory.OnChanged += HandleInventoryChanged;
        }

        private void OnDisable()
        {
            if (inventory)
                inventory.OnChanged -= HandleInventoryChanged;
        }

        private void Start() => BeginStep(0);

        private void Update()
        {
            if (!session.IsPlaying || Current is not { Kind: ObjectiveSequence.Kind.Survive })
                return;

            TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);
            if (TimeRemaining <= 0f)
                CompleteCurrent();
        }

        /// <summary>
        /// False when <paramref name="id"/> belongs to a later step, so interactables can refuse out-of-order use.
        /// Ids not used by the sequence are always available.
        /// </summary>
        public bool IsAvailable(string id)
        {
            if (!sequence || string.IsNullOrEmpty(id))
                return true;
            for (int i = CurrentIndex + 1; i < sequence.Count; i++)
                if (sequence[i].Id == id)
                    return false;
            return true;
        }

        /// <summary>Reports that an event happened. Completes the current step when it is that event.</summary>
        public bool Report(string id)
        {
            if (!enabled || session.IsOver || Current is not { Kind: ObjectiveSequence.Kind.Event } step || step.Id != id)
                return false;
            CompleteCurrent();
            return true;
        }

        private void HandleInventoryChanged()
        {
            if (Current is { Kind: ObjectiveSequence.Kind.CollectItem } step && inventory.HasItem(step.Id) &&
                !session.IsOver)
                CompleteCurrent();
        }

        private void CompleteCurrent()
        {
            int finished = CurrentIndex;
            StepCompleted?.Invoke(finished);
            BeginStep(finished + 1);
        }

        private void BeginStep(int index)
        {
            CurrentIndex = index;
            if (IsComplete)
            {
                TimeRemaining = 0f;
                AllCompleted?.Invoke();
                if (winOnComplete)
                    session.Win();
                return;
            }

            ObjectiveSequence.Step step = sequence[index];
            TimeRemaining = step.Kind == ObjectiveSequence.Kind.Survive ? step.Duration : 0f;
            StepStarted?.Invoke(index);

            // An item collected before its step became current still counts.
            if (step.Kind == ObjectiveSequence.Kind.CollectItem && inventory.HasItem(step.Id))
                CompleteCurrent();
        }
    }
}
