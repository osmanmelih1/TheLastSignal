#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// SEAMLESS-TRANSITION-02: controlled comparison of Awakening entries. The entry path (single load or the real
    /// chapter streamer) and the carried state (fresh, or what a full playthrough brings) are varied one at a time,
    /// so a streaming fault can be told apart from chapter difficulty. The timeline only observes.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private E2ETimeline timeline;

        /// <summary>
        /// Restart Chapter in an Awakening that was entered through the streamer: the entry state (axe, inventory,
        /// health, world state) must come back once, with a single set of player, HUD and audio systems.
        /// </summary>
        private IEnumerator AwakeningRestart()
        {
            report.Info("=== scenario Awakening restart: streamed entry, changes inside the chapter, Restart Chapter twice");
            ChapterCarryOver.Clear();
            yield return LoadScene("SilentHospital");
            if (!bot.Bind())
            {
                Abort("player present", "no complete player in SilentHospital");
                yield break;
            }
            bot.CombatEnabled = false;
            int before = 0;
            CompleteUntilExit("SilentHospital");
            report.Intervention(E2EEvidence.ApiProbe, "carry both weapons, axe in hand, 70 HP, then walk through the basement door");
            bot.Health.ApplyDamage(30);
            // RestoreState is silent by design. The HUD now stays through the doorway, so take the axe in hand with an
            // ordinary weapon change that it hears about.
            bot.Inventory.RestoreState(28, 5, 2, 2, true, new[] { "fh_panel_online", "fuse" }, true, WeaponSlot.None);
            report.Check(bot.Inventory.TryEquip(WeaponSlot.Axe), "axe in hand before the doorway", "", E2EEvidence.ApiProbe);
            string entry = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            StandBefore(ActiveExit(), 3f);
            yield return WalkThrough(ActiveExit());
            yield return EnterChapter("SilentHospital");
            if (aborted) yield break;
            bot.CombatEnabled = false;
            int residents = LivingNpcs();
            int pickups = FindObjectsByType<Pickup>(FindObjectsSortMode.None).Length;

            foreach (string round in new[] { "first", "second" })
            {
                report.Intervention(E2EEvidence.ApiProbe, $"{round} pass: take a supply, take damage, change weapon, start the generator");
                Pickup supply = FindObjectsByType<Pickup>(FindObjectsSortMode.None)
                    .First(p => p.Config.ItemKind is PickupConfig.Kind.Ammo or PickupConfig.Kind.Bottle or PickupConfig.Kind.HealthKit);
                bool took = supply.TryInteract(bot.Inventory);
                bot.Health.ApplyDamage(20);
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                var generator = FindFirstObjectByType<ObjectiveSwitch>();
                var objectives = FindFirstObjectByType<ObjectiveSystem>();
                for (int i = 0; i < 20 && objectives.Current is { } step && step.Id != generator.EventId; i++)
                {
                    objectives.Report(step.Id);
                    yield return null;
                }
                yield return StartGenerator(generator);
                bool powered = generator.IsActivated;
                // Restart in the middle of the alarm: its reinforcements must not survive into the new attempt.
                var wave = FindFirstObjectByType<EnemyWaveSpawner>();
                for (float t = 0f; t < 40f && bot.Alive && !wave.IsFinished; t += Time.deltaTime)
                    yield return null;
                yield return WaitSeconds(0.5f);
                report.Check(wave.SpawnedCount == wave.EntryCount && LivingNpcs() == residents + wave.EntryCount && bot.Alive,
                    "alarm wave alive before the restart", $"{wave.SpawnedCount}/{wave.EntryCount}, NPCs={LivingNpcs()}, hp={bot.Health.Current}");
                report.Check(took && powered && generator.IsActivated && E2EPlayerBot.Describe(bot.Health, bot.Inventory) != entry,
                    "chapter changed before the restart", $"took={took} powered={powered} " + E2EPlayerBot.Describe(bot.Health, bot.Inventory));

                before = sceneLoads;
                FindFirstObjectByType<GameSession>().Restart();
                for (int i = 0; i < 900 && sceneLoads == before; i++)
                    yield return null;
                yield return WaitFrames(10);
                var session = FindFirstObjectByType<GameSession>();
                if (!bot.Bind() || !session)
                {
                    Abort("restart loads the chapter", "player or session missing");
                    yield break;
                }
                bot.CombatEnabled = false;
                string after = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
                report.Check(after == entry, "restart restores the streamed entry state", $"{entry} -> {after}");
                report.Check(SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == "Awakening" &&
                             ChapterStreamer.PreloadingScene == null && !ChapterStreamer.IsStreaming, "only Awakening is loaded",
                    $"scenes={SceneManager.sceneCount} active={SceneManager.GetActiveScene().name}");
                report.Check(GameObject.FindGameObjectsWithTag("Player").Length == 1 &&
                             FindObjectsByType<SandboxHud>(FindObjectsSortMode.None).Length == 1 &&
                             FindObjectsByType<SessionHud>(FindObjectsSortMode.None).Length == 1 &&
                             FindObjectsByType<Audio.AudioDirector>(FindObjectsSortMode.None).Length == 1 &&
                             FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length == 1, "no duplicate systems");
                generator = FindFirstObjectByType<ObjectiveSwitch>();
                report.Check(generator && !generator.IsActivated && LivingNpcs() == residents &&
                             FindObjectsByType<Pickup>(FindObjectsSortMode.None).Length == pickups &&
                             FindFirstObjectByType<ObjectiveSystem>().CurrentIndex <= 1, "world is back to the entry state",
                    $"NPCs {LivingNpcs()}/{residents}, pickups {FindObjectsByType<Pickup>(FindObjectsSortMode.None).Length}/{pickups}, " +
                    $"generator={generator && generator.IsActivated}, committed={WorldState.CommittedCount}, pending={WorldState.PendingCount}");
                Vector3 spawn = session.PlayerSpawn.position;
                report.Check(session.IsPlaying && Mathf.Approximately(Time.timeScale, 1f) &&
                             Vector3.Distance(bot.Position, spawn) < 1.5f, "playing from the chapter start",
                    $"{bot.Position:F1}, spawn {spawn:F1}");
                Vector3 start = bot.Position;
                bot.Motor.ScriptedMove = Vector2.up;
                yield return WaitSeconds(0.6f);
                bot.Stop();
                float arm = Vector3.Distance(Camera.main.transform.position, bot.Camera.CameraTarget.position);
                report.Check(Vector3.Distance(bot.Position, start) > 0.5f && arm < 6f && bot.Inventory.Equipped == WeaponSlot.Axe,
                    "movement and camera work after the restart", $"moved {Vector3.Distance(bot.Position, start):F1} m, camera {arm:F1} m");
            }
            ChapterCarryOver.Clear();
        }

        private static int LivingNpcs()
        {
            int count = 0;
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                if (!npc.IsDead) count++;
            return count;
        }

        /// <summary>Scenario names: aw-single-fresh, aw-single-carried, aw-stream-fresh, aw-stream-carried.</summary>
        private IEnumerator AwakeningEntry(bool stream, bool carried)
        {
            report.Info($"=== scenario Awakening entry: path={(stream ? "streamed" : "single load")}, state={(carried ? "carried" : "fresh")}");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "load SilentHospital directly as the chapter being left");
            string[] items = carried ? new[] { "fh_panel_online", "fuse" } : System.Array.Empty<string>();
            yield return LoadScene("SilentHospital");
            if (!bot.Bind())
            {
                Abort("player present", "no complete player in SilentHospital");
                yield break;
            }
            if (carried)
            {
                // The state every full playthrough brought to Awakening on 2026-12-22 (reports 120850 to 122017).
                report.Intervention(E2EEvidence.ApiProbe, "store the state a full playthrough carries into Awakening");
                bot.Inventory.RestoreState(28, 8, 3, 2, true, items);
                ChapterCarryOver.Store("Awakening", PlayerSnapshot.Capture(bot.Health, bot.Inventory));
            }
            int before = sceneLoads;
            if (stream)
            {
                bot.CombatEnabled = false;
                CompleteUntilExit("SilentHospital");
                // Without a carried fuse the backup must be offered, so the shortcut above must not hand one over.
                if (carried) bot.Inventory.RestoreState(28, 8, 3, 2, true, items);
                else bot.Inventory.RestoreState(12, 8, 0, 0, true, items);
                // RestoreState is silent by design; an ordinary weapon change lets the kept HUD catch up.
                bot.Inventory.TryEquip(WeaponSlot.None);
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                StandBefore(ActiveExit(), 3f);
                yield return WalkThrough(ActiveExit());
                bot.CombatEnabled = true;
            }
            else
                yield return LoadScene("Awakening");
            yield return EnterChapter(carried ? "SilentHospital" : null);
            if (aborted) yield break;
            before = sceneLoads;
            yield return RunObjectives(() => sceneLoads != before, null);
            yield return WaitFrames(3);
            report.Check(SceneManager.GetActiveScene().name == "LastSignal", "Awakening entry completes",
                $"active {SceneManager.GetActiveScene().name}");
        }
    }

    /// <summary>
    /// Passive record of the player and every NPC twice a second plus each strike and HP change. Written to the report
    /// for Awakening entry scenarios, and as the last seconds before any unplanned player death.
    /// </summary>
    internal sealed class E2ETimeline
    {
        private const int Keep = 40;
        private readonly E2EReport report;
        private readonly E2EPlayerBot bot;
        private readonly bool verbose;
        private readonly Queue<string> recent = new();
        private readonly Dictionary<NpcBrain, Action> hooks = new();
        private float nextSample;
        private int lastHp = -1;
        private Health player;

        public E2ETimeline(E2EReport report, E2EPlayerBot bot, bool verbose)
        {
            this.report = report;
            this.bot = bot;
            this.verbose = verbose;
        }

        public void Observe()
        {
            if (!bot.Player || !bot.Health || !bot.Player.activeInHierarchy)
                return;
            if (player != bot.Health)
            {
                player = bot.Health;
                lastHp = player.Current;
                Clear();
            }
            foreach (NpcBrain npc in UnityEngine.Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                if (!hooks.ContainsKey(npc))
                {
                    NpcBrain source = npc;
                    void Resolved(bool landed) => Line($"strike {source.name} {(landed ? "HIT" : "miss")}");
                    void Changed(NpcState from, NpcState to) => Line($"{source.name} {from}>{to}");
                    npc.AttackResolved += Resolved;
                    npc.StateChanged += Changed;
                    hooks[npc] = () =>
                    {
                        if (!source) return;
                        source.AttackResolved -= Resolved;
                        source.StateChanged -= Changed;
                    };
                }
            if (player.Current != lastHp)
            {
                Line($"HP {lastHp}->{player.Current} (shots {bot.Shots}, kits {bot.Inventory.HealthKits}, " +
                     $"moving={bot.Motor.ScriptedMove}, combat={bot.CombatEnabled})");
                lastHp = player.Current;
                if (lastHp == 0 && !verbose)
                    Dump();
            }
            if (Time.time < nextSample)
                return;
            nextSample = Time.time + 0.5f;
            var sb = new StringBuilder($"P {bot.Position:F1} hp={player.Current} ammo={bot.Inventory.Loaded}/{bot.Inventory.Ammo} kits={bot.Inventory.HealthKits}");
            foreach (NpcBrain npc in hooks.Keys)
                if (npc && !npc.IsDead)
                    sb.Append($" | {npc.name} {npc.State}{(npc.CanSeeTarget ? "*" : "")} {npc.transform.position:F1} d={Vector3.Distance(npc.transform.position, bot.Position):F1}");
            Line(sb.ToString());
        }

        private void Line(string text)
        {
            text = $"t={Time.time:F2} f={Time.frameCount} {text}";
            if (verbose)
            {
                report.Info("TL " + text);
                return;
            }
            recent.Enqueue(text);
            while (recent.Count > Keep) recent.Dequeue();
        }

        /// <summary>Writes the last seconds kept so far.</summary>
        public void Dump()
        {
            foreach (string line in recent) report.Info("TL " + line);
            recent.Clear();
        }

        private void Clear()
        {
            foreach (Action remove in hooks.Values) remove();
            hooks.Clear();
            recent.Clear();
            nextSample = 0f;
        }

        public void Dispose() => Clear();
    }
}
#endif
