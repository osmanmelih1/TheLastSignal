#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// GAMEPLAY-QUALITY-OVERNIGHT-05: numbers instead of impressions. The same scenarios run on the game before and after
    /// a change: "npc" (what Runner and Listener do), "defense" (how hard the rooftop fight is for a player who misses)
    /// and "perf" (real frame times). Measurements are INFO lines; only rules that must always hold are checks.
    /// </summary>
    public sealed partial class E2ERunner
    {
        // ================================================================ the rooftop fight in numbers

        /// <summary>Follows the defense wave of the running chapter, whoever plays it, and reports it once at its end.</summary>
        private sealed class WaveMeter
        {
            private const float Bucket = 15f;
            private readonly E2EReport report;
            private readonly E2EPlayerBot bot;
            private EnemyWaveSpawner wave;
            private ObjectiveSystem objectives;
            private bool measuring;
            private float nextFind, seconds, empty, threatened, aliveSum, threatSum;
            private int peakAlive, peakThreat, hurt, lastHealth, ammoAtStart, kitsAtStart, bottlesAtStart, shotsAtStart, hitsAtStart, ammoFound, lastAmmo;
            private readonly List<(float time, float alive, float threat, int hurt)> rows = new();
            private readonly Dictionary<NpcBrain, (Vector3 at, float since)> still = new();
            private float longestStill;
            private string stillWho = "none";
            private float nearestSpawn;
            private int seen;

            public WaveMeter(E2EReport report, E2EPlayerBot bot)
            {
                this.report = report;
                this.bot = bot;
            }

            public void Reset()
            {
                wave = null;
                measuring = false;
                nextFind = 0f;
            }

            private void Begin()
            {
                measuring = true;
                seconds = empty = threatened = aliveSum = threatSum = longestStill = 0f;
                peakAlive = peakThreat = hurt = seen = ammoFound = 0;
                nearestSpawn = float.PositiveInfinity;
                stillWho = "none";
                lastHealth = bot.Health.Current;
                lastAmmo = ammoAtStart = bot.Inventory.Ammo;
                kitsAtStart = bot.Inventory.HealthKits;
                bottlesAtStart = bot.Inventory.Bottles;
                shotsAtStart = bot.Shots;
                hitsAtStart = bot.Hits;
                rows.Clear();
                still.Clear();
            }

            public void Observe()
            {
                if (!wave)
                {
                    if (Time.unscaledTime < nextFind) return;
                    nextFind = Time.unscaledTime + 0.25f;
                    wave = FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None).FirstOrDefault(w => !w.Trigger);
                    objectives = FindFirstObjectByType<ObjectiveSystem>();
                    measuring = false;
                    if (!wave) return;
                }
                if (!bot.Player || !bot.Health) return;
                if (!measuring)
                {
                    if (!wave.HasStarted || !wave.enabled || seconds > 0f && rows.Count > 0 && wave.Elapsed >= seconds) return;
                    Begin();
                }
                if (Time.deltaTime <= 0f) return;
                bool defending = wave.enabled && objectives && objectives.Current is { Kind: Config.ObjectiveSequence.Kind.Survive };
                if (!defending || bot.Health.IsDead)
                {
                    Finish();
                    return;
                }

                float dt = Time.deltaTime;
                seconds += dt;
                int alive = 0, threat = 0;
                foreach (NpcBrain npc in wave.GetComponentsInChildren<NpcBrain>(true))
                {
                    if (npc.IsDead) continue;
                    alive++;
                    if (npc.State is NpcState.Chase or NpcState.Attack) threat++;
                    if (!still.TryGetValue(npc, out var mark))
                    {
                        seen++;
                        nearestSpawn = Mathf.Min(nearestSpawn, Vector3.Distance(npc.transform.position, bot.Position));
                    }
                    // Standing without a reason: on the way somewhere, not at the target and not in a planned stop.
                    bool travelling = npc.State is NpcState.Chase or NpcState.Investigate &&
                        E2EPlayerBot.Flat(npc.transform.position - bot.Position) > 3.6f;
                    if (!travelling || (npc.transform.position - mark.at).sqrMagnitude > 0.04f)
                        still[npc] = (npc.transform.position, seconds);
                    else if (seconds - mark.since > longestStill)
                    {
                        longestStill = seconds - mark.since;
                        stillWho = $"{npc.name} {npc.State} at {npc.transform.position:F1}, {E2EPlayerBot.Flat(npc.transform.position - bot.Position):F1} m away";
                    }
                }
                aliveSum += alive * dt;
                threatSum += threat * dt;
                if (alive == 0) empty += dt;
                if (threat > 0) threatened += dt;
                peakAlive = Mathf.Max(peakAlive, alive);
                peakThreat = Mathf.Max(peakThreat, threat);
                int lost = Mathf.Max(0, lastHealth - bot.Health.Current);
                lastHealth = bot.Health.Current;
                hurt += lost;
                ammoFound += Mathf.Max(0, bot.Inventory.Ammo - lastAmmo);
                lastAmmo = bot.Inventory.Ammo;
                int row = (int)((seconds - dt) / Bucket);
                while (rows.Count <= row) rows.Add((0f, 0f, 0f, 0));
                var r = rows[row];
                rows[row] = (r.time + dt, r.alive + alive * dt, r.threat + threat * dt, r.hurt + lost);
            }

            private void Finish()
            {
                measuring = false;
                if (seconds <= 0f) return;
                int dead = wave.GetComponentsInChildren<NpcBrain>(true).Count(n => n.IsDead);
                report.Info($"WAVE METER {seconds:F1} s: entries {wave.EntryCount}, cap {wave.MaxAlive}, spawned {wave.SpawnedCount}, killed {dead}, " +
                    $"alive average {aliveSum / seconds:F2} peak {peakAlive}, chasing average {threatSum / seconds:F2} peak {peakThreat}, " +
                    $"no enemy {100f * empty / seconds:F0}% of the time, under threat {100f * threatened / seconds:F0}%, damage taken {hurt}, " +
                    $"shots {bot.Shots - shotsAtStart} hits {bot.Hits - hitsAtStart}, ammo {ammoAtStart}+{ammoFound}->{bot.Inventory.Ammo}, " +
                    $"kits {kitsAtStart}->{bot.Inventory.HealthKits}, bottles {bottlesAtStart}->{bot.Inventory.Bottles}, player {(bot.Health.IsDead ? "DEAD" : "alive hp " + bot.Health.Current)}, " +
                    $"nearest spawn {nearestSpawn:F1} m");
                report.Info("WAVE TIMELINE " + string.Join(" | ", rows.Select((r, i) =>
                    $"{i * Bucket:F0}s alive {r.alive / Mathf.Max(0.01f, r.time):F1} chasing {r.threat / Mathf.Max(0.01f, r.time):F1} hurt {r.hurt}")));
                report.Info($"WAVE STANDSTILL longest {longestStill:F1} s, {stillWho}");
            }
        }

        private WaveMeter waveMeter;
        /// <summary>Set while frame times are measured, so the observers of the other checks cost nothing.</summary>
        private bool quietObservers;

        // ================================================================ scenario "defense"

        /// <summary>
        /// The finale without any help, played by a bot that reacts late and misses. The bot of the other scenarios never
        /// misses, so its ammunition and health say little about a person.
        /// </summary>
        private IEnumerator DefenseScenario()
        {
            var outcome = new List<string>();
            var players = new[]
            {
                ("careful", 0.25f, 0.3f, 0.35f, 5), ("careful", 0.25f, 0.3f, 0.35f, 6), ("careful", 0.25f, 0.3f, 0.35f, 7),
                ("average", 0.4f, 0.45f, 0.45f, 5), ("average", 0.4f, 0.45f, 0.45f, 6), ("average", 0.4f, 0.45f, 0.45f, 7),
                ("weak", 0.55f, 0.7f, 0.6f, 5)
            };
            // Only for comparing two settings: "-tlsDefenseSeeds 11-16" plays the average player that often and judges nothing.
            string[] args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-tlsDefenseSeeds");
            bool compareOnly = at >= 0 && at + 1 < args.Length;
            if (compareOnly)
            {
                int[] range = args[at + 1].Split('-').Select(int.Parse).ToArray();
                players = Enumerable.Range(range[0], range[^1] - range[0] + 1).Select(n => ("average", 0.4f, 0.45f, 0.45f, n)).ToArray();
            }
            foreach ((string label, float miss, float reaction, float interval, int seed) in players)
            {
                report.Info($"=== scenario defense: {label} player, misses {miss:P0}, reacts after {reaction:F2} s, one shot every {interval:F2} s");
                ChapterCarryOver.Clear();
                Random.InitState(seed);
                yield return LoadScene("LastSignal");
                if (!bot.Bind())
                {
                    Abort("player present", "LastSignal");
                    yield break;
                }
                if (compareOnly) TryCamera();
                var session = FindFirstObjectByType<GameSession>();
                var objectives = FindFirstObjectByType<ObjectiveSystem>();
                yield return WaitReal(() => ScreenFader_Clear(), 8f);
                yield return CollectForDefense();
                var result = new E2EResult();
                yield return Transmit(objectives, result);
                if (!result.Ok)
                {
                    Abort("radio before the defense", result.Reason);
                    yield break;
                }
                bot.MissRate = miss;
                bot.BackAway = bot.NeverTeleport = true;
                bot.ReactionSeconds = reaction;
                bot.ShotInterval = interval;
                try
                {
                    var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
                    yield return DefendRoof(spawner.RallyPoint.position, () => session.IsOver || IsEvacuating(objectives));
                    yield return WaitFrames(2);
                    if (session.IsPlaying) yield return BoardUnaided(session);
                }
                finally
                {
                    bot.MissRate = bot.ReactionSeconds = bot.ShotInterval = 0f;
                    bot.BackAway = bot.NeverTeleport = false;
                }
                outcome.Add($"{label} {session.State} hp {bot.Health.Current} ammo {bot.Inventory.Ammo}");
                report.Info($"DEFENSE RESULT {label}: {session.State}, {E2EPlayerBot.Describe(bot.Health, bot.Inventory)}, teleports {bot.Teleports}");
                yield return WaitFrames(5);
            }
            report.Info("DEFENSE SUMMARY " + string.Join(" | ", outcome));
            int Wins(string who) => outcome.Count(o => o.StartsWith(who + " Won"));
            if (compareOnly)
            {
                report.Info($"DEFENSE COMPARE average {Wins("average")} of {players.Length}");
                yield break;
            }
            report.Check(Wins("careful") == 3 && Wins("average") >= 2, "the defense can be won without help by a player who misses and reacts late",
                $"careful {Wins("careful")} of 3, average {Wins("average")} of 3, weak {Wins("weak")} of 1", E2EEvidence.InputBypass);
            report.Check(bot.Teleports == 0, "no artificial help in the defense", $"{bot.Teleports} teleports");
            yield return NobodyAppearsBeside();
        }

        /// <summary>A player who waits on top of a way up must not have the next enemy appear in the same place.</summary>
        private IEnumerator NobodyAppearsBeside()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            if (!bot.Bind()) { Abort("player present", "LastSignal"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            var result = new E2EResult();
            yield return Transmit(FindFirstObjectByType<ObjectiveSystem>(), result);
            report.Intervention(E2EEvidence.ApiProbe, "stand on the west hatch, stay alive and keep two enemies at most");
            Vector3 hatch = GameObject.Find("Marker_EnemySpawn_Wave_01_WestHatch").transform.position;
            int seen = spawner.SpawnedCount, late = 0;
            float nearest = float.MaxValue;
            for (float t = 0f; t < 66f && result.Ok; t += Time.deltaTime)
            {
                Put(hatch);
                KeepAlive();
                if (WaveAlive(spawner) > 2) KillOneWaveNpc(spawner);
                yield return null;
                if (spawner.SpawnedCount == seen) continue;
                seen = spawner.SpawnedCount;
                late++;
                nearest = Mathf.Min(nearest, Vector3.Distance(NewestWaveNpc(spawner).transform.position, bot.Position));
            }
            report.Check(late >= 8 && spawner.SpawnClearance >= 10f && nearest >= spawner.SpawnClearance - 0.5f && spawner.SkippedCount == 0,
                "nobody appears beside the player", $"{late} arrivals while standing on the hatch, nearest {nearest:F1} m, wanted {spawner.SpawnClearance:F0} m", E2EEvidence.ApiProbe);
            bot.CombatEnabled = bot.UseKits = true;
        }

        private static bool ScreenFader_Clear() => UI.ScreenFader.Alpha <= 0f;

        private IEnumerator CollectForDefense()
        {
            var pending = ChapterPickups().Where(p => p.Config && p.isActiveAndEnabled).ToList();
            var result = new E2EResult();
            while (pending.Count > 0 && bot.Alive)
            {
                Pickup next = pending.OrderBy(p => Vector3.Distance(p.transform.position, bot.Position)).First();
                pending.Remove(next);
                yield return bot.Interact(next, next.GetComponent<Collider>(), result, false);
            }
            report.Info("prepared for the defense: " + E2EPlayerBot.Describe(bot.Health, bot.Inventory));
        }

        /// <summary>Holds the rally point and fetches ammunition that is still lying around when the reserve runs low.</summary>
        private IEnumerator DefendRoof(Vector3 place, Func<bool> done)
        {
            var result = new E2EResult();
            float end = Time.time + 120f;
            while (!done() && bot.Alive && Time.time < end)
            {
                Pickup left = ChapterPickups()
                    .Where(p => p.isActiveAndEnabled && p.Config && p.Config.ItemKind == Config.PickupConfig.Kind.Ammo)
                    .OrderBy(p => Vector3.Distance(p.transform.position, bot.Position)).FirstOrDefault();
                Pickup supply = bot.Inventory.Ammo > 14 || bot.FindThreat() ? null : left;
                if (supply)
                {
                    yield return bot.MoveTo(supply.transform.position, 1.6f, 12f, true, result, () => done() || bot.FindThreat());
                    if (!done() && bot.Alive && !bot.FindThreat())
                        yield return bot.Interact(supply, supply.GetComponent<Collider>(), result, false);
                    continue;
                }
                yield return bot.Hold(place, () => done() || left && bot.Inventory.Ammo <= 14 && !bot.FindThreat(), 5f);
                yield return null;
            }
        }

        private IEnumerator BoardUnaided(GameSession session)
        {
            var finale = FindFirstObjectByType<RescueFinale>();
            yield return bot.Hold(bot.Position, () => session.IsOver || finale.Phase == RescuePhase.Ready, 60f);
            if (session.IsOver || finale.Phase != RescuePhase.Ready) yield break;
            float started = Time.time;
            var result = new E2EResult();
            yield return bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), result, false);
            report.Info($"boarding unaided: {(result.Ok ? "on the ladder" : "failed, " + result.Reason)} after {Time.time - started:F1} s");
            // Two people climb and the aircraft flies off: about 75 s until the victory. Only a limit for waiting.
            for (int i = 0; i < 110 * CaptureFramerate && !session.IsOver && result.Ok; i++) yield return null;
        }

        // ================================================================ scenario "npc"

        private NpcBrain runnerPrefab, listenerPrefab;
        private readonly List<NpcBrain> placed = new();
        // The free strip along the south edge of the roof and a place behind the radio relay, hidden from all of it.
        private static readonly Vector3 StripWest = new(-6f, 12f, 12.5f), StripEast = new(9f, 12f, 12.5f), BehindRelay = new(-16f, 12f, 16f);

        private IEnumerator NpcScenario()
        {
            report.Info("=== scenario npc: Runner and Listener on the open roof of LastSignal, before any wave");
            ChapterCarryOver.Clear();
            Random.InitState(5);
            yield return LoadScene("LastSignal");
            if (!bot.Bind())
            {
                Abort("player present", "LastSignal");
                yield break;
            }
            string entry = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            bot.CombatEnabled = false;
            bot.UseKits = false;
            npcs.Quiet = quietObservers = true; // enemies come and go here by command, the usual watch over their lives would misread it
            FindNpcPrefabs();
            report.Intervention(E2EEvidence.ApiProbe, "place single enemies and the player on the roof, publish some noises directly");
            yield return WaitReal(ScreenFader_Clear, 8f);

            yield return Senses();
            yield return WallBetween();
            yield return LostSight();
            yield return Distraction();
            yield return CompetingNoises();
            yield return OldNoises();
            yield return Crowd();
            yield return CrowdAtDoor();
            yield return FrameRates();
            yield return AfterDefeat(entry);
            bot.CombatEnabled = bot.UseKits = true;
            npcs.Quiet = quietObservers = false;
        }

        private void FindNpcPrefabs()
        {
            Array entries = (Array)Get(FindFirstObjectByType<EnemyWaveSpawner>(), "entries");
            foreach (EnemyWaveSpawner.Entry entry in entries)
                if (entry.Prefab is RunnerBrain) runnerPrefab = entry.Prefab;
                else listenerPrefab = entry.Prefab;
        }

        private NpcBrain Place(NpcBrain prefab, Vector3 at, float yaw)
        {
            NpcBrain npc = Instantiate(prefab, at, Quaternion.Euler(0f, yaw, 0f));
            npc.IsReinforcement = true;
            placed.Add(npc);
            return npc;
        }

        private IEnumerator ClearPlaced()
        {
            foreach (NpcBrain npc in placed)
                if (npc && !npc.IsDead && npc.TryGetComponent(out Health body)) body.ApplyDamage(body.Maximum * 2);
            yield return WaitFrames(3);
            foreach (NpcBrain npc in placed)
                if (npc) npc.gameObject.SetActive(false);
            placed.Clear();
            bot.Health.Heal(bot.Health.Maximum);
            yield return WaitFrames(2);
        }

        private void Put(Vector3 at, float yaw = 0f)
        {
            bot.Motor.Teleport(at, yaw);
            bot.Stop();
        }

        /// <summary>The same silent player and the same step noise in front of both types.</summary>
        private IEnumerator Senses()
        {
            float runnerSaw = -1f;
            Put(StripWest);
            NpcBrain runner = Place(runnerPrefab, StripWest + Vector3.right * 10f, 270f);
            for (float t = 0f; t < 3f && runnerSaw < 0f; t += Time.deltaTime)
            {
                if (runner.State == NpcState.Chase) runnerSaw = t;
                yield return null;
            }
            yield return ClearPlaced();
            NpcBrain listener = Place(listenerPrefab, StripWest + Vector3.right * 10f, 270f);
            bool noticed = false;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                noticed |= listener.State is NpcState.Chase or NpcState.Investigate or NpcState.Search;
                yield return null;
            }
            report.Check(runnerSaw >= 0f && runnerSaw < 1f && !noticed, "a silent player 10 m ahead is seen by the Runner and not by the Listener",
                $"Runner after {runnerSaw:F2} s, Listener {listener.State}", E2EEvidence.ApiProbe);
            yield return ClearPlaced();

            NpcState[] afterStep = new NpcState[2];
            for (int i = 0; i < 2; i++)
            {
                NpcBrain npc = Place(i == 0 ? runnerPrefab : listenerPrefab, StripWest + Vector3.right * 7f, 90f); // back turned
                yield return WaitFrames(5);
                SoundBus.Publish(bot.Position, 4f, SoundKind.Walk, bot.Player);
                yield return WaitFrames(3);
                afterStep[i] = npc.State;
                yield return ClearPlaced();
            }
            report.Check(afterStep[0] == NpcState.Patrol && afterStep[1] == NpcState.Listen, "one step 7 m behind is heard by the Listener and not by the Runner",
                $"Runner {afterStep[0]}, Listener {afterStep[1]}", E2EEvidence.ApiProbe);
        }

        /// <summary>Nobody knows about a player behind a wall, a noise gives away one place and not the person, and no blow goes through.</summary>
        private IEnumerator WallBetween()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Test wall";
            wall.transform.localScale = new Vector3(0.3f, 3f, 5f);
            Vector3 middle = new(2f, 12f, 12.8f);
            try
            {
                foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
                {
                    wall.transform.position = middle + Vector3.up * 1.5f;
                    Physics.SyncTransforms();
                    Put(middle + Vector3.left * 0.75f, 90f);
                    NpcBrain npc = Place(prefab, middle + Vector3.right * 0.75f, 270f);
                    bool knew = false;
                    for (float t = 0f; t < 2f; t += Time.deltaTime)
                    {
                        knew |= npc.CanSeeTarget || npc.State is NpcState.Chase or NpcState.Attack;
                        yield return null;
                    }
                    report.Check(!knew && bot.Health.Current == bot.Health.Maximum, "a silent player behind a wall 1.5 m away is neither seen nor hit",
                        $"{prefab.name}: {npc.State}", E2EEvidence.ApiProbe);

                    // The wall comes down for the start of a blow and stands again before it lands.
                    wall.transform.position = middle + Vector3.down * 20f;
                    Physics.SyncTransforms();
                    bool struck = false;
                    int landed = 0;
                    void Start_() => struck = true;
                    void End_(bool hit) { if (hit) landed++; }
                    npc.AttackStarted += Start_;
                    npc.AttackResolved += End_;
                    for (float t = 0f; t < 3f && !struck; t += Time.deltaTime) yield return null;
                    wall.transform.position = middle + Vector3.up * 1.5f;
                    Physics.SyncTransforms();
                    yield return WaitSeconds(1.2f);
                    npc.AttackStarted -= Start_;
                    npc.AttackResolved -= End_;
                    report.Check(struck && landed == 0 && bot.Health.Current == bot.Health.Maximum, "a blow does not land through a wall that came between",
                        $"{prefab.name}: started {struck}, landed {landed}, health {bot.Health.Current}", E2EEvidence.ApiProbe);
                    yield return ClearPlaced();
                }
            }
            finally
            {
                Destroy(wall);
            }
            yield return WaitFrames(2);
        }

        /// <summary>The player disappears 15 m away. What does the enemy do about it, and does it ever know too much?</summary>
        private IEnumerator LostSight()
        {
            foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
            {
                bool runner = prefab is RunnerBrain;
                float gap = runner ? 15f : 6f;
                const int trials = 6;
                float dwell = 0f, along = 0f, total = 0f, travel = 0f;
                int arrived = 0, cheated = 0, looks = 0, ended = 0;
                for (int trial = 0; trial < trials; trial++)
                {
                    Put(StripWest);
                    NpcBrain npc = Place(prefab, StripWest + Vector3.right * gap, 270f);
                    for (float t = 0f; t < 2f && !npc.CanSeeTarget; t += Time.deltaTime) yield return null;
                    // The player runs west along the strip for a moment, so there is a heading to remember, and is gone.
                    bot.Camera.SetLook(270f, 0f);
                    bot.Motor.ScriptedMove = Vector2.up;
                    yield return WaitSeconds(0.4f);
                    Vector3 seenAt = npc.LastKnownPosition;
                    Put(BehindRelay);
                    float lost = Time.time, reached = -1f;
                    bool searched = false, moving = false;
                    float sumAlong = 0f;
                    int samples = 0;
                    while (Time.time - lost < 20f)
                    {
                        yield return null;
                        if (!npc.CanSeeTarget && (npc.LastKnownPosition - bot.Position).sqrMagnitude < 4f) cheated++;
                        searched |= npc.State == NpcState.Search;
                        if (npc.CanSeeTarget) break; // found by looking, which is fair
                        if (searched && npc.State == NpcState.Patrol) break;
                        if (reached < 0f && E2EPlayerBot.Flat(npc.transform.position - seenAt) < 1.2f) reached = Time.time;
                        if (reached < 0f) continue;
                        sumAlong += seenAt.x - npc.transform.position.x;
                        samples++;
                        bool now = npc.GetComponent<NavMeshAgent>().velocity.sqrMagnitude > 0.1f;
                        if (moving && !now) looks++;
                        moving = now;
                    }
                    if (npc.State == NpcState.Patrol) ended++;
                    total += Time.time - lost;
                    if (reached >= 0f)
                    {
                        arrived++;
                        travel += reached - lost;
                        dwell += Time.time - reached;
                        along += samples > 0 ? sumAlong / samples : 0f;
                    }
                    yield return ClearPlaced();
                }
                report.Info($"NPC LOST SIGHT {prefab.name} at {gap:F0} m, {trials} times: reached the last seen place {arrived}, after {travel / Mathf.Max(1, arrived):F1} s, " +
                    $"then looked around there for {dwell / Mathf.Max(1, arrived):F1} s with {looks / (float)trials:F1} stops, average {along / Mathf.Max(1, arrived):F1} m towards the way the player ran, " +
                    $"back to patrol {ended}, whole search {total / trials:F1} s");
                report.Check(cheated == 0, "an unseen silent player's place is never known", $"{prefab.name}: {cheated} frames", E2EEvidence.ApiProbe);
                report.Check(dwell / Mathf.Max(1, arrived) > 5f && along / Mathf.Max(1, arrived) > 0.7f, "the search has time at the last seen place and leans towards the way the player ran",
                    $"{prefab.name}: {dwell / Mathf.Max(1, arrived):F1} s, {along / Mathf.Max(1, arrived):F1} m", E2EEvidence.ApiProbe);
                report.Check(arrived == trials, "the last seen place is searched", $"{prefab.name}: {arrived} of {trials}", E2EEvidence.ApiProbe);
            }

            // Seen again in the middle of the search: the chase goes on at once.
            Put(StripWest);
            NpcBrain hunter = Place(runnerPrefab, StripEast, 270f);
            for (float t = 0f; t < 2f && !hunter.CanSeeTarget; t += Time.deltaTime) yield return null;
            Put(BehindRelay);
            for (float t = 0f; t < 5f && hunter.State != NpcState.Search; t += Time.deltaTime) yield return null;
            bool searching = hunter.State == NpcState.Search;
            Put(hunter.transform.position + hunter.transform.forward * 6f);
            int frames = 0;
            while (frames < 100 && hunter.State != NpcState.Chase)
            {
                frames++;
                yield return null;
            }
            report.Check(searching && frames < 5, "a searching Runner that sees the player again chases at once", $"{frames} frames", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
        }

        /// <summary>
        /// What a bottle buys. The player stands 8 m behind a Listener, the glass breaks 12 m on its other side. Once the
        /// player stays quiet, once they walk along behind it, 6 to 8 m away.
        /// </summary>
        private IEnumerator Distraction()
        {
            foreach (string mode in new[] { "quiet", "walking", "crouching" })
            {
                const int trials = 4;
                float window = 0f, closest = 0f;
                int reachedGlass = 0, turned = 0, caught = 0;
                for (int trial = 0; trial < trials; trial++)
                {
                    Vector3 glass = new(-14f, 12f, 12.5f);
                    NpcBrain npc = Place(listenerPrefab, new Vector3(-2f, 12f, 12.5f), 90f);
                    Put(new Vector3(6f, 12f, 12.5f), 270f);
                    yield return WaitFrames(30);
                    SoundBus.Publish(glass, 15f, SoundKind.BottleImpact, null);
                    float start = Time.time, near = float.PositiveInfinity;
                    bool arrived = false, sidetracked = false, hunted = false;
                    if (mode == "crouching") yield return input.Tap(UnityEngine.InputSystem.Key.C);
                    yield return WaitSeconds(0.3f);
                    while (Time.time - start < 25f)
                    {
                        float distance = E2EPlayerBot.Flat(npc.transform.position - bot.Position);
                        near = Mathf.Min(near, E2EPlayerBot.Flat(npc.transform.position - glass));
                        arrived |= near < 1.2f;
                        bot.Camera.SetLook(270f, 0f);
                        bot.Motor.ScriptedMove = mode != "quiet" && distance > 6f ? Vector2.up : Vector2.zero;
                        sidetracked |= !arrived && npc.State == NpcState.Investigate && E2EPlayerBot.Flat(npc.InvestigatePoint - glass) > 1.5f;
                        hunted |= npc.State is NpcState.Chase or NpcState.Attack;
                        if (sidetracked || hunted || arrived && npc.State == NpcState.Patrol) break;
                        yield return null;
                    }
                    bot.Stop();
                    if (mode == "crouching") yield return input.Tap(UnityEngine.InputSystem.Key.C);
                    window += Time.time - start;
                    closest += near;
                    if (arrived) reachedGlass++;
                    if (sidetracked) turned++;
                    if (hunted) caught++;
                    yield return ClearPlaced();
                }
                report.Info($"NPC BOTTLE {mode} player, {trials} times: free for {window / trials:F1} s, Listener reached the glass {reachedGlass}, " +
                    $"turned back to a step before that {turned}, chased the player {caught}, came within {closest / trials:F1} m of the glass");
                report.Check(reachedGlass == trials && window / trials > 4f, "a bottle buys time", $"{mode} player: {window / trials:F1} s, glass reached {reachedGlass} of {trials}", E2EEvidence.ApiProbe);
            }
        }

        /// <summary>Two equal noises on opposite sides, one after the other. How often does the enemy turn round?</summary>
        private IEnumerator CompetingNoises()
        {
            Put(BehindRelay);
            foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
            {
                var left = new GameObject("Noise left");
                var right = new GameObject("Noise right");
                NpcBrain npc = Place(prefab, new Vector3(0f, 12f, 12.5f), 0f);
                yield return WaitFrames(10);
                int turns = 0, published = 0;
                float lastSide = 0f, next = Time.time;
                for (float start = Time.time; Time.time - start < 6f;)
                {
                    if (Time.time >= next)
                    {
                        next += 0.4f;
                        bool west = published++ % 2 == 0;
                        SoundBus.Publish(new Vector3(west ? -9f : 9f, 12f, 12.5f), 15f, SoundKind.BottleImpact, west ? left : right);
                    }
                    yield return null;
                    float side = npc.State == NpcState.Investigate ? Mathf.Sign(npc.InvestigatePoint.x) : 0f;
                    if (side != 0f && lastSide != 0f && side != lastSide) turns++;
                    if (side != 0f) lastSide = side;
                }
                report.Info($"NPC NOISES {prefab.name}: {published} equal noises from two sides in 6 s, changed its mind {turns} times, moved {E2EPlayerBot.Flat(npc.transform.position - new Vector3(0f, 12f, 12.5f)):F1} m");
                report.Check(turns <= 3, "competing noises do not turn it back and forth", $"{prefab.name}: {turns} changes for {published} noises", E2EEvidence.ApiProbe);
                Destroy(left);
                Destroy(right);
                yield return ClearPlaced();
            }
        }

        /// <summary>One noise is answered once. Afterwards everything is quiet again.</summary>
        private IEnumerator OldNoises()
        {
            Put(BehindRelay);
            foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
            {
                NpcBrain npc = Place(prefab, new Vector3(4f, 12f, 12.5f), 0f);
                yield return WaitFrames(10);
                SoundBus.Publish(new Vector3(-4f, 12f, 12.5f), 25f, SoundKind.Gunshot, bot.Player);
                float start = Time.time, calm = -1f;
                bool went = false;
                while (Time.time - start < 30f && calm < 0f)
                {
                    yield return null;
                    went |= npc.State == NpcState.Investigate;
                    if (went && npc.State == NpcState.Patrol) calm = Time.time - start;
                }
                yield return WaitSeconds(3f);
                report.Check(went && calm > 0f && npc.State is NpcState.Patrol or NpcState.Listen, "one noise is looked into once and then forgotten",
                    $"{prefab.name}: calm after {calm:F1} s, then {npc.State}", E2EEvidence.ApiProbe);
                yield return ClearPlaced();
            }
        }

        /// <summary>Killed in the middle of a pursuit. The next try starts without it, and enemies work as before.</summary>
        private IEnumerator AfterDefeat(string entry)
        {
            Vector3 stand = new(0f, 12f, 17f), ahead = stand + new Vector3(0f, 0f, 6f);
            Put(stand);
            NpcBrain hunter = Place(runnerPrefab, ahead, 180f);
            for (float end = Time.time + 6f; Time.time < end && hunter.State is not (NpcState.Chase or NpcState.Attack);) yield return null;
            bool hunted = hunter.State is NpcState.Chase or NpcState.Attack;
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage with a Runner in pursuit");
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(3);
            yield return RestartAndCheck(FindFirstObjectByType<GameSession>(), entry, "after a defeat in a pursuit");
            if (aborted) yield break;
            bot.CombatEnabled = bot.UseKits = false;
            placed.Clear();
            int left = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Count(n => !n.IsDead);

            Put(BehindRelay);
            NpcBrain unaware = Place(runnerPrefab, new Vector3(4f, 12f, 12.5f), 0f);
            int alert = 0;
            for (float end = Time.time + 4f; Time.time < end;)
            {
                yield return null;
                if (unaware.State != NpcState.Patrol) alert++;
            }
            yield return ClearPlaced();

            Put(stand);
            Place(runnerPrefab, ahead, 180f);
            int health = bot.Health.Current;
            float started = Time.time;
            while (Time.time - started < 6f && bot.Health.Current == health) yield return null;
            float struck = Time.time - started;
            report.Check(hunted && left == 0 && alert == 0 && bot.Health.Current < health, "a restart leaves no old pursuit behind",
                $"hunted before {hunted}, enemies left {left}, a new one that sees nobody was alert in {alert} frames, one that sees the player struck after {struck:F1} s", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
        }

        /// <summary>Six at once around a player who stands still. Room for everybody, two blows at a time, nobody stuck.</summary>
        private IEnumerator Crowd()
        {
            Vector3 stand = new(0f, 12f, 17f);
            Put(stand);
            var strikers = new HashSet<NpcBrain>();
            var watch = new List<(NpcBrain npc, Action started)>();
            for (int i = 0; i < 6; i++)
            {
                Vector3 side = Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward;
                NpcBrain npc = Place(i % 3 == 2 ? listenerPrefab : runnerPrefab, stand + side * 5f, Quaternion.LookRotation(-side).eulerAngles.y);
                void Struck() => strikers.Add(npc);
                npc.AttackStarted += Struck;
                watch.Add((npc, Struck));
            }
            yield return WaitSeconds(1.5f);
            float nearest = float.PositiveInfinity;
            int windups = 0;
            var idle = new float[placed.Count];
            float puzzled = 0f, waited = 0f;
            for (float t = 0f; t < 10f; t += Time.deltaTime)
            {
                KeepAlive();
                int now = 0;
                for (int a = 0; a < placed.Count; a++)
                {
                    if (placed[a].AttackPhase == MeleePhase.Windup) now++;
                    bool stands = placed[a].State == NpcState.Chase && placed[a].GetComponent<NavMeshAgent>().velocity.sqrMagnitude < 0.01f;
                    if (stands && placed[a].WaitsForRoom) waited += Time.deltaTime;
                    idle[a] = stands && !placed[a].WaitsForRoom ? idle[a] + Time.deltaTime : 0f;
                    puzzled = Mathf.Max(puzzled, idle[a]);
                    for (int b = a + 1; b < placed.Count; b++)
                        nearest = Mathf.Min(nearest, E2EPlayerBot.Flat(placed[a].transform.position - placed[b].transform.position));
                }
                windups = Mathf.Max(windups, now);
                yield return null;
            }
            foreach (var (npc, started) in watch) npc.AttackStarted -= started;
            report.Info($"NPC CROWD six enemies: {strikers.Count} of them struck, at most {windups} blows at once, never closer to each other than {nearest:F2} m, " +
                string.Join(", ", placed.Select(n => $"{n.GetType().Name[0]} {n.State} {E2EPlayerBot.Flat(n.transform.position - bot.Position):F1} m")));
            report.Check(waited > 0f && puzzled < 1.5f, "the second row waits on purpose and is told apart from being stuck",
                $"waited {waited:F1} s on purpose, longest unexplained stop {puzzled:F1} s", E2EEvidence.ApiProbe);
            report.Check(windups <= 2 && nearest > 0.65f && strikers.Count >= 3, "a crowd keeps its distance and takes turns",
                $"nearest {nearest:F2} m, windups {windups}, attackers {strikers.Count}", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
        }

        /// <summary>Four behind one door, the player in front of it. All of them have to come through without jamming it.</summary>
        private IEnumerator CrowdAtDoor()
        {
            var door = FindObjectsByType<PassageDoor>(FindObjectsSortMode.None).First(d => d.name == "Roof door");
            float gate = door.transform.position.x; // the leaf lies across the x axis, the roof is on its low side
            door.Open(true);
            Put(new Vector3(6f, 12f, 52f), 60f);
            foreach (Vector3 inside in new[] { new Vector3(16.9f, 12f, 56f), new Vector3(18.3f, 12f, 56f), new Vector3(16.9f, 12f, 54.6f), new Vector3(18.3f, 12f, 54.6f) })
                Place(placed.Count % 4 == 3 ? listenerPrefab : runnerPrefab, inside, 270f);
            yield return WaitFrames(5);
            SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player);
            var idle = new float[placed.Count];
            float longest = 0f, last = -1f, nearest = float.PositiveInfinity;
            for (float t = 0f; t < 15f && last < 0f; t += Time.deltaTime)
            {
                KeepAlive();
                for (int i = 0; i < placed.Count; i++)
                {
                    bool behind = placed[i].transform.position.x > gate - 0.5f;
                    bool stands = behind && placed[i].State is NpcState.Chase or NpcState.Investigate && placed[i].GetComponent<NavMeshAgent>().velocity.sqrMagnitude < 0.01f;
                    idle[i] = stands ? idle[i] + Time.deltaTime : 0f;
                    longest = Mathf.Max(longest, idle[i]);
                    for (int k = i + 1; k < placed.Count; k++)
                        nearest = Mathf.Min(nearest, E2EPlayerBot.Flat(placed[i].transform.position - placed[k].transform.position));
                }
                if (placed.All(n => n.transform.position.x < gate - 0.5f)) last = t;
                yield return null;
            }
            report.Check(last > 0f && last < 8f && longest < 1.5f && nearest > 0.5f, "four enemies come through one door without a jam",
                $"all through after {last:F1} s, longest stop behind it {longest:F1} s, never closer than {nearest:F2} m", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
            door.Close(true);
        }

        /// <summary>The same approach and blow at 30, 60 and 120 simulated frames per second.</summary>
        private IEnumerator FrameRates()
        {
            float before = Time.captureDeltaTime;
            var rows = new List<string>();
            var contact = new List<float>();
            var windup = new List<float>();
            foreach (int rate in new[] { 30, 60, 120 })
            {
                Put(StripWest);
                NpcBrain npc = Place(runnerPrefab, StripWest + Vector3.right * 12f, 270f);
                Time.captureDeltaTime = 1f / rate;
                float seen = -1f, started = -1f, landed = -1f;
                void Start_() { if (started < 0f) started = Time.time; }
                void End_(bool hit) { if (landed < 0f) landed = Time.time; }
                npc.AttackStarted += Start_;
                npc.AttackResolved += End_;
                for (float t = 0f; t < 6f && landed < 0f; t += Time.deltaTime)
                {
                    if (seen < 0f && npc.State == NpcState.Chase) seen = Time.time;
                    yield return null;
                }
                npc.AttackStarted -= Start_;
                npc.AttackResolved -= End_;
                contact.Add(started - seen);
                windup.Add(landed - started);
                rows.Add($"{rate} fps: contact after {started - seen:F2} s, windup {landed - started:F3} s");
                Time.captureDeltaTime = before;
                yield return ClearPlaced();
            }
            report.Check(contact.Max() - contact.Min() < 0.15f && windup.Max() - windup.Min() < 0.05f, "chase and blow take the same time at every frame rate",
                string.Join(" | ", rows), E2EEvidence.ApiProbe);
        }

        // ================================================================ scenario "perf"

        private sealed class FrameLog
        {
            private readonly float[] frame = new float[20000], main = new float[20000], render = new float[20000], gpu = new float[20000], alloc = new float[20000], draws = new float[20000];
            private readonly FrameTiming[] timing = new FrameTiming[1];
            private readonly ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            private readonly ProfilerRecorder draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            private readonly ProfilerRecorder used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            private int count;

            public int Count => count;
            public void Clear() => count = 0;

            public void Add()
            {
                if (count >= frame.Length) return;
                FrameTimingManager.CaptureFrameTimings();
                bool timed = FrameTimingManager.GetLatestTimings(1, timing) > 0;
                frame[count] = Time.unscaledDeltaTime * 1000f;
                main[count] = timed ? (float)timing[0].cpuMainThreadFrameTime : 0f;
                render[count] = timed ? (float)timing[0].cpuRenderThreadFrameTime : 0f;
                gpu[count] = timed ? (float)timing[0].gpuFrameTime : 0f;
                alloc[count] = gc.Valid ? gc.LastValue : 0f;
                draws[count] = draw.Valid ? draw.LastValue : 0f;
                count++;
            }

            private float Mean(float[] values)
            {
                double sum = 0;
                for (int i = 0; i < count; i++) sum += values[i];
                return count == 0 ? 0f : (float)(sum / count);
            }

            public string Report(string label)
            {
                if (count < 30) return $"PERF {label}: only {count} frames";
                var sorted = new float[count];
                Array.Copy(frame, sorted, count);
                Array.Sort(sorted);
                int worst = Mathf.Max(1, count / 100);
                double slow = 0;
                for (int i = count - worst; i < count; i++) slow += sorted[i];
                float P(float p) => sorted[Mathf.Clamp(Mathf.CeilToInt(p * count) - 1, 0, count - 1)];
                float mean = Mean(frame);
                return $"PERF {label}: frames {count}, fps {1000f / mean:F0}, 1% low {1000f / (float)(slow / worst):F0}, frame ms mean {mean:F2} median {P(0.5f):F2} p95 {P(0.95f):F2} p99 {P(0.99f):F2} max {sorted[count - 1]:F1}, " +
                    $"main {Mean(main):F2} render {Mean(render):F2} gpu {Mean(gpu):F2} ms, gc {Mean(alloc):F0} B/frame, draw calls {Mean(draws):F0}, memory {(used.Valid ? used.LastValue / 1048576f : 0f):F0} MB";
            }

            public void Dispose()
            {
                gc.Dispose();
                draw.Dispose();
                used.Dispose();
            }
        }

        /// <summary>
        /// Real frame times at the game's own quality, without a frame limit and without the fixed test clock. The placeholder
        /// characters are still in, so this is a comparison between two versions and not the speed of the finished game.
        /// </summary>
        private IEnumerator PerfScenario()
        {
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate;
            float capture = Time.captureDeltaTime;
            var log = new FrameLog();
            npcs.Quiet = quietObservers = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 0f;
            report.Info($"=== scenario perf at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}. " +
                $"No vsync and no frame limit during the run (the game's own values {vsync} / {limit} come back afterwards)");
            try
            {
                IEnumerator Sample(string label, float seconds, Action each = null)
                {
                    float until = Time.realtimeSinceStartup + 1.5f;
                    while (Time.realtimeSinceStartup < until) { each?.Invoke(); yield return null; }
                    log.Clear();
                    until = Time.realtimeSinceStartup + seconds;
                    while (Time.realtimeSinceStartup < until) { each?.Invoke(); yield return null; log.Add(); }
                    report.Info(log.Report(label));
                }
                foreach (string chapter in ChapterOrder)
                {
                    ChapterCarryOver.Clear();
                    yield return LoadScene(chapter);
                    if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                    bot.CombatEnabled = false;
                    yield return WaitReal(ScreenFader_Clear, 8f);
                    yield return Sample(chapter + " start", 5f);
                }

                // The roof with a bottle in the hand and RMB held.
                bot.Inventory.RestoreState(20, 8, 0, 3, true, null, false, WeaponSlot.Bottle);
                Put(new Vector3(0f, 12f, 35f), 180f);
                yield return Sample("roof, bottle in hand", 5f);
                input.HoldAim(true);
                yield return Sample("roof, bottle in hand and RMB held", 5f, () => bot.Camera.SetLook(180f + 20f * Mathf.Sin(Time.time), -4f));
                input.HoldAim(false);
                yield return WaitFrames(3);

                // The densest moment of the finale: everybody the wave allows, all after a player who does not fight.
                bot.Inventory.RestoreState(20, 8, 0, 0, true, null, false, WeaponSlot.Pistol);
                report.Intervention(E2EEvidence.ApiProbe, "stand at the radio, keep the player alive while frames are counted");
                Put(new Vector3(-12f, 12f, 19f), 180f);
                yield return WaitFrames(5);
                var result = new E2EResult();
                Time.captureDeltaTime = 1f / CaptureFramerate; // the steps at the radio are counted in test frames
                yield return Transmit(FindFirstObjectByType<ObjectiveSystem>(), result);
                Time.captureDeltaTime = 0f;
                var wave = FindFirstObjectByType<EnemyWaveSpawner>();
                var byCount = new SortedDictionary<int, FrameLog>();
                Put(new Vector3(-3f, 12f, 26f));
                float end = Time.realtimeSinceStartup + 70f;
                while (Time.realtimeSinceStartup < end && result.Ok && wave.enabled)
                {
                    KeepAlive();
                    int alive = wave.AliveCount;
                    yield return null;
                    if (alive == 0) continue;
                    if (!byCount.TryGetValue(alive, out FrameLog frames)) byCount[alive] = frames = new FrameLog();
                    frames.Add();
                    if (alive >= wave.MaxAlive && frames.Count > 100 && Time.realtimeSinceStartup < end - 15f && fullSince < 0f)
                    {
                        fullSince = Time.realtimeSinceStartup;
                        end = Mathf.Min(end, fullSince + 15f);
                    }
                }
                fullSince = -1f;
                foreach (var pair in byCount)
                {
                    report.Info(pair.Value.Report($"defense with {pair.Key} enemies alive"));
                    pair.Value.Dispose();
                }
                report.Check(result.Ok && byCount.Count > 0, "performance run complete", $"{byCount.Count} crowd sizes");
            }
            finally
            {
                log.Dispose();
                npcs.Quiet = quietObservers = false;
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = limit;
                Time.captureDeltaTime = capture;
                bot.CombatEnabled = true;
            }
        }

        private float fullSince = -1f;
    }
}
#endif
