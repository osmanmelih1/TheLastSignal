using System;
using System.Collections.Generic;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Spawns a fixed list of NPCs once, when an <see cref="ObjectiveSwitch"/> activates or the final defense begins. Each
    /// entry spawns after its delay in scaled time, so pause freezes the wave, and nothing spawns after the game
    /// is won or lost. A spawn point must lie on the NavMesh with a complete path to the rally point, otherwise
    /// the entry is skipped. After each spawn a sound cue at the rally point draws the NPCs toward the player.
    /// With <c>maxAlive</c> above zero, a due entry waits while that many spawned NPCs are alive and spawns, in
    /// list order, as soon as one dies, so the cap delays entries but never drops them.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyWaveSpawner : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public NpcBrain Prefab;
            public Transform SpawnPoint;
            [Min(0f)] public float Delay;
            [Tooltip("Optional patrol for this entry. Leave empty to use the spawner route.")]
            public PatrolRoute Route;
            [Tooltip("Optional door this entry comes through. It opens when the NPC arrives.")]
            public PassageDoor Door;
        }

        [SerializeField] private ObjectiveSwitch trigger;
        [Tooltip("The final defense: leave Trigger empty. The rescue finale starts this wave with the survival step.")]
        [SerializeField] private bool signalDefense;
        private ObjectiveSystem defenseOwner;
        [SerializeField] private GameSession session;
        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        [Tooltip("Default patrol route for entries without an override.")]
        [SerializeField] private PatrolRoute route;
        [Tooltip("Point on the NavMesh the NPCs are drawn to, usually the survival area.")]
        [SerializeField] private Transform rallyPoint;
        [SerializeField, Min(0f)] private float cueRadius = 40f;
        [SerializeField] private SoundKind cueKind = SoundKind.Alarm;
        [SerializeField, Min(0.1f)] private float maxSpawnSnapDistance = 1.5f;
        [Tooltip("Nobody appears closer to the player than this. An entry whose own place is too close comes in through the " +
                 "farthest other place of this wave. 0 always uses its own place.")]
        [SerializeField, Min(0f)] private float spawnClearance;
        [Tooltip("Most spawned NPCs alive at once. Due entries wait for a free slot. 0 means no limit.")]
        [SerializeField, Min(0)] private int maxAlive;
        [Tooltip("Optional. While spawned NPCs live, the alarm is re-sounded at this target's position every " +
                 "pursuitInterval seconds, so reinforcements track the player instead of idling at the rally point.")]
        [SerializeField] private Transform pursuitTarget;
        [SerializeField, Min(0f)] private float pursuitInterval;
        [Tooltip("Seconds after the alarm before the first pursuit cue. The first cue stays at the rally point.")]
        [SerializeField, Min(0f)] private float pursuitDelay = 12f;
        private float pursuitTimer;
        private int lastCueFrame = -1;

        private bool started;
        private float elapsed;
        private bool[] spawned = Array.Empty<bool>();
        private NavMeshPath path;
        private readonly List<NpcBrain> live = new();
        private static readonly Predicate<NpcBrain> Gone = npc => !npc || npc.IsDead;

        public int SpawnedCount { get; private set; }
        public int SkippedCount { get; private set; }
        public bool HasStarted => started;
        /// <summary>True when this wave waits for the survival step of <paramref name="owner"/>.</summary>
        internal bool IsDefenseOf(ObjectiveSystem owner) => isActiveAndEnabled && signalDefense && owner && defenseOwner == owner;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int EntryCount => entries.Length;
        public Transform RallyPoint => rallyPoint;
        public int MaxAlive => maxAlive;
        public float SpawnClearance => spawnClearance;
        public Transform PursuitTarget => pursuitInterval > 0f ? pursuitTarget : null;
        public float Elapsed => elapsed;
        public ObjectiveSwitch Trigger => trigger;
        /// <summary>Entries whose delay has elapsed, spawned or not.</summary>
        public int DueCount
        {
            get
            {
                int due = 0;
                if (started)
                    foreach (Entry entry in entries)
                        if (elapsed >= entry.Delay) due++;
                return due;
            }
        }
#endif
        public int AliveCount
        {
            get
            {
                live.RemoveAll(Gone);
                int count = 0;
                foreach (NpcBrain npc in live)
                    if (npc.isActiveAndEnabled)
                        count++;
                return count;
            }
        }
        public bool IsFinished => started && SpawnedCount + SkippedCount >= entries.Length;

        private void Awake()
        {
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            // The player of a chapter entered on foot is the one that walked in, not the scene's own.
            if (!pursuitTarget && pursuitInterval > 0f)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player) pursuitTarget = player.transform;
            }
            path = new NavMeshPath();
            spawned = new bool[entries.Length];
            if (signalDefense == (bool)trigger || !rallyPoint)
            {
                Debug.LogError("EnemyWaveSpawner requires a rally point and either a trigger switch or Signal Defense.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (trigger)
                trigger.Activated += Begin;
            if (!defenseOwner)
                return;
            defenseOwner.StepStarted += HandleStep;
            Begin(); // the step may have begun while this wave was off
        }

        private void OnDisable()
        {
            if (trigger)
                trigger.Activated -= Begin;
            if (defenseOwner)
                defenseOwner.StepStarted -= HandleStep;
        }

        /// <summary>
        /// Gives the final defense its running objectives. In a chapter entered on foot this wave still sleeps at that
        /// moment and starts to listen when it wakes.
        /// </summary>
        internal bool BindDefense(ObjectiveSystem owner, GameSession chapter)
        {
            if (!signalDefense || trigger || !rallyPoint || !enabled || started || !owner || !chapter)
                return false;
            if (isActiveAndEnabled && defenseOwner) defenseOwner.StepStarted -= HandleStep;
            defenseOwner = owner;
            session = chapter;
            if (isActiveAndEnabled) defenseOwner.StepStarted += HandleStep;
            return true;
        }

        private void HandleStep(int index) => Begin();

        /// <summary>Starts the wave. Ignored after the first call, so repeated activations spawn nothing more.</summary>
        public void Begin()
        {
            if (started || !enabled)
                return;
            if (signalDefense && !(isActiveAndEnabled && defenseOwner && defenseOwner.AllowsDefense(this)))
                return;
            started = true;
            elapsed = 0f;
            SpawnDue();
        }

        private void Update()
        {
            if (!started || (session && !session.IsPlaying))
                return;
            if (!IsFinished)
            {
                elapsed += Time.deltaTime;
                SpawnDue();
            }
            Pursue();
        }

        // Alarm reinforcements hear a fresh cue at the target's current position, so they converge on the
        // player wherever the player went after the alarm. Only NPCs within cueRadius of the target react.
        private void Pursue()
        {
            pursuitTimer += Time.deltaTime;
            if (!pursuitTarget || pursuitInterval <= 0f || pursuitTimer < pursuitDelay + pursuitInterval || AliveCount == 0 ||
                lastCueFrame == Time.frameCount)
                return; // a spawn cue already sounded this frame
            if (pursuitTimer < pursuitInterval)
                return;
            pursuitTimer = pursuitDelay;
            SoundBus.Publish(pursuitTarget.position, cueRadius, cueKind, gameObject);
        }

        private void SpawnDue()
        {
            if (!isActiveAndEnabled || (session && !session.IsPlaying))
                return;
            for (int i = 0; i < entries.Length; i++)
            {
                if (spawned[i] || elapsed < entries[i].Delay)
                    continue;
                // Keep list order: a held entry also holds every later one.
                if ((maxAlive > 0 && AliveCount >= maxAlive) || (session && !session.HasEnemySlot))
                    return;
                spawned[i] = true;
                Spawn(entries[i], i);
            }
        }

        private void Spawn(Entry entry, int index)
        {
            if (!entry.Prefab || !entry.Prefab.enabled || !entry.Prefab.gameObject.activeSelf ||
                !entry.Prefab.Config || !entry.Prefab.TryGetComponent(out NavMeshAgent agent))
            {
                Skip(index, "missing or inactive NPC prefab, config or agent");
                return;
            }
            if (!entry.SpawnPoint || !rallyPoint)
            {
                Skip(index, "missing spawn or rally point");
                return;
            }
            Entry way = AwayFromPlayer(entry);

            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!NavMesh.SamplePosition(way.SpawnPoint.position, out NavMeshHit hit, maxSpawnSnapDistance, filter) ||
                !NavMesh.CalculatePath(hit.position, rallyPoint.position, filter, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                Skip(index, $"{way.SpawnPoint.name} has no valid NavMesh spawn or complete path to the rally point");
                return;
            }

            NpcBrain npc = Instantiate(entry.Prefab, hit.position, way.SpawnPoint.rotation, transform);
            PatrolRoute patrol = entry.Route ? entry.Route : route;
            if (patrol)
                npc.AssignPatrolRoute(patrol);
            npc.IsReinforcement = true;
            // The prefabs carry the sandbox debug label; production waves hide it.
            if (npc.TryGetComponent(out NpcDebugLabel label))
                label.enabled = false;
            if (way.Door)
                way.Door.Open();
            live.Add(npc);
            SpawnedCount++;
            // The new NPC's hearing is subscribed already; its first Update reacts to the cue.
            lastCueFrame = Time.frameCount;
            SoundBus.Publish(rallyPoint.position, cueRadius, cueKind, gameObject);
        }

        // The entry itself, or the one of this wave whose place is farthest from a player who stands at its door.
        private Entry AwayFromPlayer(Entry entry)
        {
            Health player = session ? session.PlayerHealth : null;
            if (spawnClearance <= 0f || !player) return entry;
            float best = Distance(entry);
            if (best >= spawnClearance) return entry;
            foreach (Entry other in entries)
                if (other.SpawnPoint && Distance(other) > best)
                {
                    best = Distance(other);
                    entry = other;
                }
            return entry;

            float Distance(Entry of) => Vector3.Distance(of.SpawnPoint.position, player.transform.position);
        }

        private void Skip(int index, string reason)
        {
            SkippedCount++;
            Debug.LogWarning($"{name} skipped entries[{index}]: {reason}.", this);
        }
    }
}
