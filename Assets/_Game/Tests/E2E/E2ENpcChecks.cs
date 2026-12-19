#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace TheLastSignal.Tests.E2E
{
    internal sealed class E2ENpcChecks : IDisposable
    {
        private readonly E2EReport report;
        private readonly Dictionary<NpcBrain, int> samples = new();
        private readonly HashSet<string> states = new();
        private readonly List<(HearingSensor sensor, SoundEvent sound, string label)> receipts = new();
        private readonly List<(NpcBrain npc, Vector3 point, float distance, float deadline)> reactions = new();
        private int generators, radios, cues;
        private readonly List<EnemyWaveSpawner> spawners = new();
        private readonly Dictionary<EnemyWaveSpawner, int> peakAlive = new();
        // Last observed state of the Awakening generator spawner; the scene is gone when Reset checks it.
        private (bool seen, bool started, int entries, int spawned, int skipped, int due, int children, int peak) alarmWave;
        private float nextScan;
        public string States => string.Join(",", states);
        public bool Waiting => receipts.Count > 0 || reactions.Count > 0;

        public E2ENpcChecks(E2EReport report)
        {
            this.report = report;
            SoundBus.Subscribe(Alarm);
        }

        public void CheckResidents(string scene)
        {
            bool runner = false, listener = false;
            foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
            {
                if (!npc.isActiveAndEnabled || npc.IsDead || !npc.didStart ||
                    !npc.TryGetComponent(out NavMeshAgent agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                {
                    report.Fail("resident on NavMesh", npc.name);
                    continue;
                }
                runner |= npc is RunnerBrain;
                listener |= npc is ListenerBrain;
            }
            report.Check(runner == (scene != "SilentHospital") && listener == (scene != "ForgottenCity"),
                "living residents on NavMesh", $"{scene}: Runner={runner}, Listener={listener}");
        }

        private void Alarm(SoundEvent sound)
        {
            if (sound.Kind != SoundKind.Alarm) return;
            if (!sound.Source)
            {
                report.Fail("alarm source", "missing");
                return;
            }
            bool generator = false;
            if (sound.Source.TryGetComponent(out EnemyWaveSpawner spawner))
            {
                cues++;
                if (!spawner.RallyPoint || Vector3.Distance(sound.Position, spawner.RallyPoint.position) > 0.01f)
                    report.Fail("wave alarm", "missing or mismatched rally point");
            }
            else if (sound.Source.TryGetComponent(out ObjectiveSwitch device))
            {
                if (device.EventId == "ls_radio")
                {
                    // ObjectiveSwitch publishes before Activated creates the first NPC.
                    radios++;
                    report.Info("Radio emission before spawning. Hearing NOT APPLICABLE here, checked on each wave cue.");
                    return;
                }
                if (device.EventId != "aw_generator") return;
                generators++;
                generator = true;
            }
            else return;

            int count = 0;
            bool runner = false, listener = false;
            foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
            {
                if (npc.IsDead) continue;
                if (!npc.isActiveAndEnabled || !npc.TryGetComponent(out HearingSensor sensor) || !sensor.isActiveAndEnabled)
                {
                    report.Fail("active alarm receiver", npc.name);
                    continue;
                }
                if (!sensor.CanHear(sound)) continue;
                count++;
                runner |= npc is RunnerBrain;
                listener |= npc is ListenerBrain;
                receipts.Add((sensor, sound, $"{npc.name} <- {sound.Source.name}"));
                if (generator)
                    reactions.Add((npc, sound.Position, Vector3.Distance(npc.transform.position, sound.Position), Time.time + 8));
            }
            report.Check(count > 0 && (!generator || runner && listener), "living receivers in range",
                $"{sound.Source.name}: {count}, Runner={runner}, Listener={listener}");
        }

        public void Observe()
        {
            // SoundBus delivery is synchronous. Check after all subscribers have run, regardless of their order.
            foreach (var (sensor, expected, label) in receipts)
            {
                SoundEvent heard = sensor ? sensor.LastAlarm : default;
                report.Check(sensor && heard.Kind == SoundKind.Alarm && ReferenceEquals(heard.Source, expected.Source) &&
                             heard.Time == expected.Time && heard.Position == expected.Position && heard.Radius == expected.Radius,
                    "alarm heard", label);
            }
            receipts.Clear();
            for (int i = reactions.Count - 1; i >= 0; --i)
            {
                var (npc, point, start, deadline) = reactions[i];
                bool alive = npc && npc.isActiveAndEnabled && !npc.IsDead;
                float distance = alive ? Vector3.Distance(npc.transform.position, point) : float.PositiveInfinity;
                bool reacted = alive && npc.State == NpcState.Investigate &&
                               Vector3.Distance(npc.InvestigatePoint, point) < 0.1f && distance < start - 2;
                if (!reacted && alive && Time.time < deadline) continue;
                report.Check(reacted, "alarm draws NPC", alive
                    ? $"{npc.name} {start:F1} -> {distance:F1} m, {npc.State}" : "receiver lost before reaction");
                reactions.RemoveAt(i);
            }

            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 0.1f;
                spawners.Clear();
                spawners.AddRange(Object.FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None));
                foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                    if (samples.TryAdd(npc, 0))
                    {
                        tracked.Add(npc);
                        states.Add(npc.State.ToString());
                        npc.StateChanged += StateChanged;
                    }
            }
            foreach (var spawner in spawners)
            {
                if (!spawner) continue;
                // Count independently of the spawner's own bookkeeping.
                var children = spawner.GetComponentsInChildren<NpcBrain>(true);
                int alive = 0;
                foreach (var npc in children)
                    if (!npc.IsDead) alive++;
                peakAlive.TryGetValue(spawner, out int peak);
                peakAlive[spawner] = peak = Mathf.Max(peak, alive);
                if (spawner.Trigger && spawner.Trigger.EventId == "aw_generator")
                    alarmWave = (true, spawner.HasStarted, spawner.EntryCount, spawner.SpawnedCount, spawner.SkippedCount,
                        spawner.DueCount, children.Length, peak);
            }
            // Start enables the agent. A dead or never-started NPC cannot supply a sample.
            foreach (var npc in tracked)
            {
                if (!npc || npc.IsDead || !npc.didStart || samples[npc] < 0) continue;
                if (!npc.isActiveAndEnabled || !npc.TryGetComponent(out NavMeshAgent agent) ||
                    !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                {
                    report.Fail("living NPC on NavMesh", npc.name);
                    samples[npc] = -1;
                }
                else samples[npc]++;
            }
        }

        private readonly List<NpcBrain> tracked = new();
        private void StateChanged(NpcState previous, NpcState next) => states.Add(next.ToString());

        public void CheckGenerator() => report.Check(generators == 1 && !Waiting, "generator alarm complete",
            $"events={generators}, pending={receipts.Count + reactions.Count}");

        public void CheckWave(EnemyWaveSpawner spawner, bool complete)
        {
            var npcs = spawner.GetComponentsInChildren<NpcBrain>(true);
            report.Check(radios == 1 && cues > 0 && cues == spawner.SpawnedCount && !Waiting,
                "radio and wave alarms", $"radio={radios}, cues={cues}, spawned={spawner.SpawnedCount}");
            report.Check(npcs.Length > 0 && npcs.Length == spawner.SpawnedCount &&
                         (!complete || spawner.IsFinished && npcs.Length == spawner.EntryCount),
                "wave NPC count", $"observed={npcs.Length}, spawned={spawner.SpawnedCount}, entries={spawner.EntryCount}");
            peakAlive.TryGetValue(spawner, out int peak);
            report.Check(spawner.MaxAlive > 0 && peak > 0 && peak <= spawner.MaxAlive, "wave alive cap",
                $"peak alive {peak}, cap {spawner.MaxAlive}");
            foreach (var npc in npcs)
            {
                samples.TryGetValue(npc, out int frames);
                report.Check(frames > 0, "spawned NPC on NavMesh", $"{npc.name} live frames={frames}");
            }
        }

        public void Reset()
        {
            if (Waiting) report.Fail("unfinished alarm observations", $"hearing={receipts.Count}, movement={reactions.Count}");
            if (alarmWave.seen)
            {
                var w = alarmWave;
                // Every entry whose delay passed must have spawned (no losses); at least the first must have.
                report.Check(w.started && w.entries == 2 && w.skipped == 0 && w.spawned >= 1 && w.spawned == w.due &&
                             w.children == w.spawned, "generator alarm spawns",
                    $"started={w.started}, entries={w.entries}, due={w.due}, spawned={w.spawned}, skipped={w.skipped}, " +
                    $"objects={w.children}, peak alive={w.peak}");
            }
            alarmWave = default;
            spawners.Clear();
            peakAlive.Clear();
            foreach (var npc in tracked)
            {
                npc.StateChanged -= StateChanged;
                if (samples[npc] == 0) report.Fail("live NavMesh sample", "NPC disappeared or died before observation");
            }
            samples.Clear();
            tracked.Clear();
            states.Clear();
            receipts.Clear();
            reactions.Clear();
            generators = radios = cues = 0;
            nextScan = 0;
        }

        public void Dispose()
        {
            SoundBus.Unsubscribe(Alarm);
            Reset();
        }
    }
}
#endif
