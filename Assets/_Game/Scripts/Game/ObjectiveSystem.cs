using System;
using TheLastSignal.Config;
using TheLastSignal.Interaction;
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
        [Tooltip("Only for a chapter that ends with Transmit, Survive, Evacuate. It stands in the scene, not on this object.")]
        [SerializeField] private RescueFinale finale;

        private bool transmitted, completing;

        public int CurrentIndex { get; private set; }
        public bool IsComplete => sequence && CurrentIndex >= sequence.Count;
        public float TimeRemaining { get; private set; }
        public int StepCount => sequence ? sequence.Count : 0;
        /// <summary>True when this chapter is won by being picked up and not by a timer.</summary>
        public bool HasEvacuation => IsKind(StepCount - 1, ObjectiveSequence.Kind.Evacuate);
        /// <summary>The rescue of this chapter, or null.</summary>
        internal RescueFinale Finale => finale;

        /// <summary>
        /// True once a survival step of this chapter has begun. From then on the place must be held: the way back into
        /// earlier chapters is shut, so the timer cannot be waited out elsewhere.
        /// </summary>
        public bool HoldsGround
        {
            get
            {
                for (int i = 0; sequence && i <= CurrentIndex && i < sequence.Count; i++)
                    if (sequence[i].Kind == ObjectiveSequence.Kind.Survive)
                        return true;
                return false;
            }
        }

        public ObjectiveSequence.Step? Current =>
            sequence && CurrentIndex < sequence.Count ? sequence[CurrentIndex] : null;

        /// <summary>Raised when a step becomes current. Also raised for the first step on Start.</summary>
        public event Action<int> StepStarted;
        public event Action<int> StepCompleted;
        public event Action AllCompleted;

        /// <summary>Something the player has found out for the current step, such as a channel on a sign. Ends with the step.</summary>
        public string Note { get; private set; } = "";
        public event Action NoteChanged;

        internal void SetNote(string note)
        {
            note ??= "";
            if (note == Note) return;
            Note = note;
            NoteChanged?.Invoke();
        }

        internal readonly struct ChapterSettings
        {
            public readonly ObjectiveSequence Sequence;
            public readonly bool WinOnComplete;

            public readonly RescueFinale Finale;

            public ChapterSettings(ObjectiveSequence sequence, bool winOnComplete, RescueFinale finale)
            {
                Sequence = sequence;
                WinOnComplete = winOnComplete;
                Finale = finale;
            }
        }

        internal ChapterSettings Settings => new(sequence, winOnComplete, finale);

        /// <summary>Starts the objectives of the chapter the player has just walked into.</summary>
        internal void EnterChapter(ChapterSettings chapter)
        {
            sequence = chapter.Sequence;
            winOnComplete = chapter.WinOnComplete;
            finale = chapter.Finale;
            Begin();
        }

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

        private void Start() => Begin();

        private void Begin()
        {
            transmitted = false;
            if (ConnectFinale())
                BeginStep(0);
        }

        private bool IsKind(int index, ObjectiveSequence.Kind kind) =>
            index >= 0 && index < StepCount && sequence[index].Kind == kind;

        // A rescue that is only partly set up is refused before the radio can be used. It never falls back to a victory by
        // timer. The finale belongs to the scene, while player, camera and these objectives may have walked in from an
        // earlier chapter, so both sides are connected here and not in the Inspector.
        private bool ConnectFinale()
        {
            int transmissions = 0;
            for (int i = 0; i < StepCount; i++)
                if (IsKind(i, ObjectiveSequence.Kind.Transmit)) transmissions++;
            if (!finale && !HasEvacuation && transmissions == 0)
                return true;

            bool ordered = winOnComplete && transmissions == 1 && HasEvacuation &&
                IsKind(StepCount - 3, ObjectiveSequence.Kind.Transmit) && IsKind(StepCount - 2, ObjectiveSequence.Kind.Survive) &&
                sequence[StepCount - 2].Duration > 0f && !float.IsInfinity(sequence[StepCount - 2].Duration);
            if (ordered && finale && session.gameObject == gameObject && finale.Connect(this, session, inventory))
                return true;
            Debug.LogError("A rescue needs Win On Complete, the last steps Transmit, Survive, Evacuate and a complete " +
                "RescueFinale with terminal, defense wave, aircraft, camera shot and boarding point.", this);
            enabled = false;
            return false;
        }

        internal bool CanTransmit(SignalTerminal source) =>
            isActiveAndEnabled && !completing && !transmitted && source && finale && finale.Terminal == source &&
            CurrentIndex == StepCount - 3 && Current is { Kind: ObjectiveSequence.Kind.Transmit } &&
            session && session.isActiveAndEnabled && !session.IsOver && !session.IsRestarting && !SceneFlow.IsTransitioning &&
            session.PlayerHealth && !session.PlayerHealth.IsDead && finale.DefenseReady;

        internal bool AcceptReply(SignalTerminal source)
        {
            if (!CanTransmit(source) || !session.IsPlaying || Time.timeScale <= 0f || !source.ReplyComplete)
                return false;
            transmitted = true;
            CompleteCurrent();
            return true;
        }

        internal bool AllowsDefense(EnemyWaveSpawner wave) =>
            isActiveAndEnabled && transmitted && finale && finale.DefenseWave == wave && session && !session.IsOver &&
            !session.IsRestarting && !SceneFlow.IsTransitioning && Current is { Kind: ObjectiveSequence.Kind.Survive };

        // Ordinary switches and zones can never complete a rescue by reporting its id.
        internal void FinishEvacuation(RescueFinale source)
        {
            if (completing || !isActiveAndEnabled || !session.IsPlaying || session.IsRestarting || SceneFlow.IsTransitioning ||
                !session.PlayerHealth || session.PlayerHealth.IsDead || !source || source != finale ||
                source.Phase != RescuePhase.Complete || Current is not { Kind: ObjectiveSequence.Kind.Evacuate })
                return;
            CompleteCurrent();
        }

        private void Update()
        {
            if (!session.IsPlaying || session.IsRestarting || SceneFlow.IsTransitioning || Current is not { Kind: ObjectiveSequence.Kind.Survive })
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
            if (completing || !enabled || session.IsOver || Current is not { Kind: ObjectiveSequence.Kind.Event } step || step.Id != id)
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
            if (completing)
                return;
            int finished = CurrentIndex;
            completing = true;
            try { StepCompleted?.Invoke(finished); }
            finally { completing = false; }
            BeginStep(finished + 1);
        }

        private void BeginStep(int index)
        {
            CurrentIndex = index;
            Note = "";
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
