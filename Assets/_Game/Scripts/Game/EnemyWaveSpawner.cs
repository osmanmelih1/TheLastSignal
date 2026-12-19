using System;
using System.Collections.Generic;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Spawns a fixed list of NPCs once, when an <see cref="ObjectiveSwitch"/> (such as the radio) activates. Each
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
        }

        [SerializeField] private ObjectiveSwitch trigger;
        [SerializeField] private GameSession session;
        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        [Tooltip("Patrol route given to every spawned NPC.")]
        [SerializeField] private PatrolRoute route;
        [Tooltip("Point on the NavMesh the NPCs are drawn to, usually the survival area.")]
        [SerializeField] private Transform rallyPoint;
        [SerializeField, Min(0f)] private float cueRadius = 40f;
        [SerializeField] private SoundKind cueKind = SoundKind.Alarm;
        [SerializeField, Min(0.1f)] private float maxSpawnSnapDistance = 1.5f;
        [Tooltip("Most spawned NPCs alive at once. Due entries wait for a free slot. 0 means no limit.")]
        [SerializeField, Min(0)] private int maxAlive;

        private bool started;
        private float elapsed;
        private bool[] spawned = Array.Empty<bool>();
        private NavMeshPath path;
        private readonly List<NpcBrain> live = new();
        private static readonly Predicate<NpcBrain> Gone = npc => !npc || npc.IsDead;

        public int SpawnedCount { get; private set; }
        public int SkippedCount { get; private set; }
        public bool HasStarted => started;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int EntryCount => entries.Length;
        public Transform RallyPoint => rallyPoint;
        public int MaxAlive => maxAlive;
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
                return live.Count;
            }
        }
        public bool IsFinished => started && SpawnedCount + SkippedCount >= entries.Length;

        private void Awake()
        {
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            path = new NavMeshPath();
            spawned = new bool[entries.Length];
            if (!trigger || !rallyPoint)
            {
                Debug.LogError("EnemyWaveSpawner requires a trigger switch and a rally point.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (trigger)
                trigger.Activated += Begin;
        }

        private void OnDisable()
        {
            if (trigger)
                trigger.Activated -= Begin;
        }

        /// <summary>Starts the wave. Ignored after the first call, so repeated activations spawn nothing more.</summary>
        public void Begin()
        {
            if (started || !enabled)
                return;
            started = true;
            elapsed = 0f;
            SpawnDue();
        }

        private void Update()
        {
            if (!started || IsFinished || (session && !session.IsPlaying))
                return;
            elapsed += Time.deltaTime;
            SpawnDue();
        }

        private void SpawnDue()
        {
            if (session && session.IsOver)
                return;
            for (int i = 0; i < entries.Length; i++)
            {
                if (spawned[i] || elapsed < entries[i].Delay)
                    continue;
                // Keep list order: a held entry also holds every later one.
                if (maxAlive > 0 && AliveCount >= maxAlive)
                    return;
                spawned[i] = true;
                Spawn(entries[i]);
            }
        }

        private void Spawn(Entry entry)
        {
            if (!entry.Prefab || !entry.SpawnPoint ||
                !NavMesh.SamplePosition(entry.SpawnPoint.position, out NavMeshHit hit, maxSpawnSnapDistance, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(hit.position, rallyPoint.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                SkippedCount++;
                Debug.LogWarning($"EnemyWaveSpawner skipped an entry at {(entry.SpawnPoint ? entry.SpawnPoint.name : "no spawn point")}: no NavMesh path to the rally point.", this);
                return;
            }

            NpcBrain npc = Instantiate(entry.Prefab, hit.position, entry.SpawnPoint.rotation, transform);
            if (route)
                npc.AssignPatrolRoute(route);
            // The prefabs carry the sandbox debug label; production waves hide it.
            if (npc.TryGetComponent(out NpcDebugLabel label))
                label.enabled = false;
            live.Add(npc);
            SpawnedCount++;
            // The new NPC's hearing is subscribed already; its first Update reacts to the cue.
            SoundBus.Publish(rallyPoint.position, cueRadius, cueKind, gameObject);
        }
    }
}
