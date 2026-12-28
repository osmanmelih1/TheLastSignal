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
        private int generators, radios, cues, pursuitCues;
        private readonly List<Vector3> alarmOrigins = new();
        private readonly List<EnemyWaveSpawner> spawners = new();
        private readonly Dictionary<EnemyWaveSpawner, int> peakAlive = new();
        // Last observed state of the Awakening generator spawner; the scene is gone when Reset checks it.
        private (bool seen, bool started, int entries, int spawned, int skipped, int due, int children, int peak) alarmWave;
        private bool expectGenerator;
        private float nextScan;
        private int peakThreats;
        private bool sawFirstChase;
        public string States => string.Join(",", states) + $" (peak chase/attack={peakThreats})";
        public bool Waiting => receipts.Count > 0 || reactions.Count > 0;

        public E2ENpcChecks(E2EReport report)
        {
            this.report = report;
            SoundBus.Subscribe(Alarm);
        }

        public void CheckResidents(string scene, bool armed = false)
        {
            bool runner = false, listener = false;
            // EnterChapter checks residents only for the chapter under test. LateUpdate
            // may also see the launch scene while a direct scenario is loading.
            expectGenerator = scene == "Awakening";
            int runners = 0, dead = 0;
            foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
            {
                // The road, yard and market Runners can already be dead when the pistol is taken.
                if (armed && npc.IsDead)
                {
                    dead++;
                    continue;
                }
                if (!npc.isActiveAndEnabled || npc.IsDead || !npc.didStart ||
                    !npc.TryGetComponent(out NavMeshAgent agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                {
                    report.Fail("resident on NavMesh", npc.name);
                    continue;
                }
                runner |= npc is RunnerBrain;
                if (npc is RunnerBrain) runners++;
                listener |= npc is ListenerBrain;
            }
            if (scene == "ForgottenCity")
                // Nine patrol from the start. The tenth comes through the market once the pistol is taken.
                report.Check(runners + dead == (armed ? 10 : 9), "city patrols on NavMesh",
                    $"armed={armed}, active Runners={runners}, already dead={dead}");
            report.Check(runner == (scene != "SilentHospital") && listener == (scene != "ForgottenCity"),
                "living residents on NavMesh", $"{scene}: Runner={runner}, Listener={listener}");
        }

        private bool removed;

        /// <summary>For measurements that create, move and remove enemies by command. Nothing is followed meanwhile.</summary>
        public bool Quiet { get; set; }

        /// <summary>
        /// The player killed enemies near the generator before working on its cables. The dead cannot answer the alarm, so
        /// only the living are checked then. The Awakening scenarios without the mouse panel keep everyone alive and strict.
        /// </summary>
        public bool ReceiversKilled { get; set; }

        /// <summary>The scenario moves the enemies about like furniture, so where they stand says nothing about them until the next scene.</summary>
        public void HoldEnemies(string why)
        {
            removed = true;
            report.Info($"enemies held by the test, NPC checks NOT APPLICABLE until the next scene: {why}");
        }

        /// <summary>
        /// Switches every enemy of the scene off, for scenarios about something else, and says so in the report. Nothing
        /// is checked about enemies until the next scene load; their behaviour is covered by the route scenarios.
        /// </summary>
        public void RemoveEnemies(string why)
        {
            removed = true;
            report.Info($"enemies switched off, NPC checks NOT APPLICABLE until the next scene: {why}");
            foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
        }

        /// <summary>
        /// A dead enemy is out of the game and its own body is on the floor; no living enemy's body may be. The rules are the
        /// same for every look. How the body gets down differs: NpcBrain tips the Visual over, unless the model's own death
        /// clip does it. Then the Visual has to stay upright, or the lying pose would be turned a second time.
        /// </summary>
        public void CheckBodyLiesDown(NpcBrain dead)
        {
            static float Tilt(NpcBrain npc) => npc.Visual ? Vector3.Angle(npc.Visual.up, Vector3.up) : -1f;
            bool own = dead.Visual && dead.Visual.IsChildOf(dead.transform);
            Bounds shape = default;
            int drawn = 0;
            if (own)
                foreach (Renderer part in dead.Visual.GetComponentsInChildren<Renderer>())
                {
                    if (!part.enabled) continue; // a capsule that a real model has replaced
                    if (drawn++ == 0) shape = part.bounds;
                    else shape.Encapsulate(part.bounds);
                }
            int solid = 0;
            foreach (Collider part in dead.GetComponentsInChildren<Collider>())
                if (part.enabled) solid++;
            bool walks = dead.TryGetComponent(out NavMeshAgent agent) && agent.enabled;
            report.Check(dead.IsDead && !walks && solid == 0, "the dead neither walk nor block",
                $"{dead.name}: dead={dead.IsDead}, agent={walks}, colliders on={solid}");

            if (dead.TryGetComponent(out AgentAnimationDriver driver) && driver.DrivesDeathPose)
            {
                Animator pose = dead.Visual ? dead.Visual.GetComponentInChildren<Animator>() : null;
                AnimatorStateInfo state = pose ? pose.GetCurrentAnimatorStateInfo(0) : default;
                report.Check(own && drawn > 0 && pose && pose.GetBool("Dead") && !pose.applyRootMotion && Tilt(dead) < 5f,
                    "the death clip has the body, its Visual is not tipped over as well",
                    $"{dead.name}: visible parts={drawn}, tilt={Tilt(dead):F0}");
                // The middle of a standing body is near 0.9 m, of a lying one near 0.3 m.
                float middle = shape.center.y - dead.transform.position.y;
                if (pose && !pose.IsInTransition(0) && state.normalizedTime >= 0.95f)
                    report.Check(middle < 0.6f, "dead body lies down", $"{dead.name}: animated, middle of the body at {middle:F2} m");
                else
                    report.Info($"NOT JUDGED: {dead.name} is still falling in its death clip ({state.normalizedTime:P0}), body at {middle:F2} m");
            }
            else
                report.Check(own && drawn > 0 && Tilt(dead) > 75f, "dead body lies down",
                    $"{dead.name}: own body={own}, visible parts={drawn}, tilt={Tilt(dead):F0}, height={shape.size.y:F2} m");
            foreach (var npc in Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                if (!npc.IsDead && npc.isActiveAndEnabled && Tilt(npc) > 30f)
                    report.Fail("living body stands", $"{npc.name} tilt={Tilt(npc):F0}");
        }

        private void Alarm(SoundEvent sound)
        {
            if (sound.Kind != SoundKind.Alarm || removed || Quiet) return;
            if (!sound.Source)
            {
                report.Fail("alarm source", "missing");
                return;
            }
            bool generator = false, pursuit = false;
            if (sound.Source.TryGetComponent(out EnemyWaveSpawner spawner))
            {
                // A wave cue sounds at the rally point; a later pursuit cue sounds exactly at the pursuit target.
                bool atRally = spawner.RallyPoint && Vector3.Distance(sound.Position, spawner.RallyPoint.position) <= 0.01f;
                bool atPursuit = spawner.PursuitTarget &&
                                 Vector3.Distance(sound.Position, spawner.PursuitTarget.position) <= 0.01f;
                if (!atRally && !atPursuit)
                    report.Fail("wave alarm", "missing or mismatched rally point");
                pursuit = atPursuit;
                if (!atPursuit)
                {
                    cues++;
                    if (spawner.Trigger && spawner.Trigger.EventId == "aw_generator" && !alarmOrigins.Contains(sound.Position))
                        alarmOrigins.Add(sound.Position);
                }
                else if (++pursuitCues == 1)
                    report.Info($"first pursuit cue at the player {sound.Position}, radius {sound.Radius:F0} m");
            }
            else if (sound.Source.TryGetComponent(out SignalTerminal _))
            {
                // The terminal publishes before the survival step creates the first NPC.
                radios++;
                report.Info("Radio emission before spawning. Hearing NOT APPLICABLE here, checked on each wave cue.");
                return;
            }
            else if (sound.Source.TryGetComponent(out ObjectiveSwitch device))
            {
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
                if (generator && KeepsChasing(npc, sound))
                    report.Info($"alarm reaction NOT APPLICABLE: {npc.name} already {npc.State}, sees player={npc.CanSeeTarget}");
                else if (generator && Vector3.Distance(npc.transform.position, sound.Position) < 3f)
                    // The check below asks for 2 m of approach, which an NPC standing beside the generator cannot show.
                    report.Info($"alarm reaction NOT APPLICABLE: {npc.name} is already beside the generator");
                else if (generator)
                {
                    measured++;
                    reactions.Add((npc, sound.Position, Vector3.Distance(npc.transform.position, sound.Position), Time.time + 8));
                }
            }
            if (ReceiversKilled && (count == 0 || generator))
            {
                report.Info($"receivers of {sound.Source.name} were killed before the cable panel: {count} left in range, {reactions.Count} to measure. " +
                            "NOT APPLICABLE here, measured in awakening-direct and aw-single");
                return;
            }
            report.Check((count > 0 || pursuit) && (!generator || runner && listener), "living receivers in range",
                $"{sound.Source.name}: {count}, Runner={runner}, Listener={listener}");
            // Skipping chasers must never leave the alarm without a measured reaction.
            if (generator)
                report.Check(reactions.Count > 0, "alarm reaction measured", $"{reactions.Count} of {count} receivers");
        }

        // An alarm redirects a chase only for a Listener that lost sight of the player and is not already beside the
        // sound (ListenerBrain.Think). Every other chaser keeps its prey by design, so it can never enter Investigate.
        private static bool KeepsChasing(NpcBrain npc, SoundEvent sound)
        {
            if (npc.State == NpcState.Attack)
                return true;
            if (npc.State != NpcState.Chase)
                return false;
            float confirm = npc.Config is TheLastSignal.Config.ListenerConfig listener ? listener.ConfirmRadius : 0f;
            return npc.CanSeeTarget || npc is RunnerBrain || Vector3.Distance(npc.transform.position, sound.Position) <= confirm;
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
                // The generator cue and the wave cue at its rally point belong to the same alarm; a wave cue that
                // redirects the NPC to the rally point still counts as drawn by the alarm, measured from the same start.
                bool towardAlarm = Vector3.Distance(npc.InvestigatePoint, point) < 0.1f;
                foreach (var origin in alarmOrigins)
                    towardAlarm |= Vector3.Distance(npc.InvestigatePoint, origin) < 0.1f;
                bool reacted = alive && npc.State == NpcState.Investigate && towardAlarm && distance < start - 2;
                if (!reacted && alive && (npc.State is NpcState.Chase or NpcState.Attack) && npc.CanSeeTarget)
                {
                    // It has seen the player who stands at the generator. Prey goes before noise by design (KeepsChasing),
                    // so nothing can be measured on this one any more. CheckGenerator still asks for one that was drawn.
                    report.Info($"alarm reaction NOT APPLICABLE: {npc.name} {start:F1} -> {distance:F1} m saw the player, {npc.State}");
                    reactions.RemoveAt(i);
                    continue;
                }
                if (!reacted && alive && Time.time < deadline) continue;
                if (reacted) drawn++;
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
                    // The chapter behind a closing door is on its way out; its NPCs are no longer under test.
                    if (npc.gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene() && samples.TryAdd(npc, 0))
                    {
                        tracked.Add(npc);
                        states.Add(npc.State.ToString());
                        npc.StateChanged += StateChanged;
                    }
                // No enemy may carry a health bar in a chapter, whether it stood there or came with a wave.
                foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (canvas.renderMode == RenderMode.WorldSpace && canvas.name.StartsWith("HealthBar_"))
                        bars.Add(canvas.name);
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
            int threats = 0;
            // Start enables the agent. A dead or never-started NPC cannot supply a sample.
            foreach (var npc in tracked)
            {
                if (removed || !npc || npc.IsDead || !npc.didStart || samples[npc] < 0) continue;
                // A chapter the player has left is switched off as a whole; its NPCs are checked again when it wakes.
                if (Game.ChapterScene.Find(npc.gameObject.scene.name) is { IsAwake: false }) continue;
                if (npc.State is NpcState.Chase or NpcState.Attack)
                {
                    threats++;
                    if (!sawFirstChase && npc.name == "Runner_Courtyard" && npc.Target)
                    {
                        sawFirstChase = true;
                        float distance = Vector3.Distance(npc.transform.position, npc.Target.transform.position);
                        report.Info($"Loading hall Runner first pursuit at {distance:F1} m");
                    }
                }
                if (!npc.isActiveAndEnabled || !npc.TryGetComponent(out NavMeshAgent agent) ||
                    !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                {
                    report.Fail("living NPC on NavMesh", npc.name);
                    samples[npc] = -1;
                }
                else samples[npc]++;
            }
            peakThreats = Mathf.Max(peakThreats, threats);
        }

        private readonly HashSet<string> bars = new();
        private readonly List<NpcBrain> tracked = new();
        private void StateChanged(NpcState previous, NpcState next) => states.Add(next.ToString());

        private int measured, drawn;

        public void CheckGenerator()
        {
            report.Check(generators == 1 && !Waiting, "generator alarm complete",
                $"events={generators}, pending={receipts.Count + reactions.Count}");
            if (measured > 0) report.Check(drawn > 0, "the alarm drew at least one NPC", $"{drawn} of {measured}");
        }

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
            // An alarm can sound in the very frame in which the chapter is handed over. It is heard at once, so it can be
            // checked now instead of being lost.
            if (Waiting) Observe();
            if (Waiting) report.Fail("unfinished alarm observations", $"hearing={receipts.Count}, movement={reactions.Count}");
            if (expectGenerator)
            {
                var w = alarmWave;
                // Every entry whose delay passed must have spawned (no losses); at least the first must have.
                report.Check(w.seen && w.started && w.entries == 2 && w.skipped == 0 && w.spawned >= 1 && w.spawned == w.due &&
                             w.children == w.spawned, "generator alarm spawns",
                    $"started={w.started}, entries={w.entries}, due={w.due}, spawned={w.spawned}, skipped={w.skipped}, " +
                    $"objects={w.children}, peak alive={w.peak}");
            }
            if (tracked.Count > 0)
                report.Check(bars.Count == 0, "no health bar over any enemy", $"{tracked.Count} enemies watched {string.Join(", ", bars)}");
            bars.Clear();
            expectGenerator = false;
            alarmWave = default;
            spawners.Clear();
            peakAlive.Clear();
            foreach (var npc in tracked)
            {
                npc.StateChanged -= StateChanged;
                if (!removed && samples[npc] == 0) report.Fail("live NavMesh sample", "NPC disappeared or died before observation");
            }
            samples.Clear();
            tracked.Clear();
            states.Clear();
            peakThreats = 0;
            sawFirstChase = false;
            receipts.Clear();
            reactions.Clear();
            generators = radios = cues = pursuitCues = 0;
            removed = ReceiversKilled = false;
            alarmOrigins.Clear();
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
