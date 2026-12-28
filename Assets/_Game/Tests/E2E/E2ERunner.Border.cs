#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// Scenario "border": NPCs never change chapters, so an open door has a strip that an enemy sees but cannot reach.
        /// Nobody may shoot from there at a standing target: either the enemy strikes, or it takes cover when it is hit
        /// and comes back.
        /// </summary>
        private IEnumerator BorderScenario()
        {
            report.Info("=== scenario border: one enemy, the open door of the chapter, and the player standing in it");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = bot.UseKits = false;
                yield return WaitForTitle();
                ChapterExit exit = ActiveExit();
                Vector3 origin = exit.PassageOrigin, forward = exit.PassageForward;
                var way = new NavMeshPath();
                bool Connected(NpcBrain n) => NavMesh.SamplePosition(n.transform.position, out NavMeshHit a, 2f, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(origin - forward * 2f, out NavMeshHit b, 1f, NavMesh.AllAreas) &&
                    NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, way) && way.status == NavMeshPathStatus.PathComplete;
                NpcBrain runner = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Where(n => !n.IsDead && Connected(n))
                    .OrderBy(n => Vector3.Distance(n.transform.position, origin)).FirstOrDefault();
                if (!runner) { report.Info($"NOT APPLICABLE {chapter}: no enemy of this chapter can walk to its exit"); continue; }
                report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: only {runner.name} stays, it is placed in front of the door");
                npcs.RemoveEnemies("only one enemy is needed at the door");
                runner.gameObject.SetActive(true);
                CompleteUntilExit(chapter);
                runner.enabled = false; // until the door is open
                Vector3 home = runner.transform.position;
                FloorMap($"{chapter}, door closed", home, origin, forward);
                ChapterStreamer.Preload(exit.NextScene);
                yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                StandBefore(exit, 2.5f);
                yield return WaitReal(() => ChapterStreamer.IsOpen(exit) && exit.Door.IsOpen, 20f);
                report.Check(exit.Door.IsOpen, $"{chapter}: the door is open", $"streaming {ChapterStreamer.IsStreaming}");
                if (!exit.Door.IsOpen) continue;
                FloorMap($"{chapter}, door open", home, origin, forward);
                runner.enabled = true;
                var agent = runner.GetComponent<NavMeshAgent>();
                foreach (float depth in new[] { -1f, 0f, 0.5f, 1f, 1.4f })
                {
                    if (ChapterStreamer.Current != chapter || !bot.Alive) break;
                    bot.Health.RestoreCurrent(bot.Health.Maximum);
                    Vector3 stand = origin + forward * depth;
                    bot.Motor.Teleport(stand + Vector3.up * 0.05f, exit.PassageYaw + 180f);
                    bot.Camera.SetLook(exit.PassageYaw + 180f, 6f);
                    bool placed = NavMesh.SamplePosition(origin - forward * 4.5f, out NavMeshHit start, 2f, NavMesh.AllAreas) && agent.Warp(start.position);
                    runner.transform.rotation = Quaternion.LookRotation(forward);
                    float health = bot.Health.Current, nearest = 99f, seen = 0f, struck = -1f;
                    float quit = Time.realtimeSinceStartup + 30f;
                    for (float t = 0f; t < 7f && struck < 0f && bot.Alive && Time.realtimeSinceStartup < quit; t += Time.deltaTime)
                    {
                        yield return null;
                        nearest = Mathf.Min(nearest, Vector3.Distance(runner.transform.position, bot.Position));
                        if (runner.CanSeeTarget) seen += Time.deltaTime;
                        if (bot.Health.Current < health) struck = t;
                    }
                    string facts = $"struck after {struck:F1} s, nearest {nearest:F2} m, saw the player {seen:F1} s, state {runner.State}, player at {bot.Position:F2}, enemy at {runner.transform.position:F2}, now in {ChapterStreamer.Current}";
                    if (struck >= 0f || !placed)
                    {
                        report.Check(placed, $"{chapter}: an enemy that sees the player {depth:F1} m into the door gets to strike", facts, E2EEvidence.InputBypass);
                        continue;
                    }

                    // Out of its reach: a real shot at it from here.
                    var body = runner.GetComponent<Health>();
                    body.RestoreCurrent(body.Maximum);
                    bot.Inventory.RestoreState(8, 8, 0, 0, true, null, true, WeaponSlot.None);
                    bot.Inventory.TryEquip(WeaponSlot.Pistol);
                    yield return input.Shoulder(true);
                    Collider chest = runner.GetComponentInChildren<Collider>();
                    for (int i = 0; i < 25; i++) { bot.AimAt(chest.bounds.center); yield return null; }
                    yield return input.Click(true);
                    yield return input.Shoulder(false);
                    float hurt = body.Maximum - body.Current, gone = -1f, back = -1f;
                    bool covered = false;
                    for (float t = 0f; t < 16f && back < 0f && bot.Alive && Time.realtimeSinceStartup < quit + 30f; t += Time.deltaTime)
                    {
                        yield return null;
                        covered |= runner.TakesCover;
                        Vector3 eye = bot.Camera.CameraTarget.position, at = runner.transform.position + Vector3.up;
                        bool open = !Physics.Linecast(eye, at, out RaycastHit wall, runner.Config.SightMask, QueryTriggerInteraction.Ignore) || wall.transform.IsChildOf(runner.transform);
                        if (gone < 0f && !open) gone = t;
                        else if (gone >= 0f && open && !runner.TakesCover) back = t;
                    }
                    report.Check(hurt > 0f && covered && gone >= 0f && gone < 4f && back > gone,
                        $"{chapter}: shot at from {depth:F1} m into the door, where it cannot strike, the enemy takes cover and comes back",
                        $"{facts}; damage {hurt}, out of sight after {gone:F1} s, back after {back:F1} s", E2EEvidence.VirtualAction);
                }
            }
            bot.CombatEnabled = bot.UseKits = true;
        }

        // Where the walkable floor of the enemy ends: points along the middle of the way, as seen from its home.
        private void FloorMap(string label, Vector3 home, Vector3 origin, Vector3 forward)
        {
            var path = new NavMeshPath();
            var row = new System.Text.StringBuilder();
            for (float depth = -9f; depth <= 3f; depth += 0.5f)
            {
                Vector3 at = origin + forward * depth;
                bool floor = NavMesh.SamplePosition(at, out NavMeshHit hit, 0.4f, NavMesh.AllAreas);
                bool whole = floor && NavMesh.CalculatePath(home, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                row.Append($" {depth:F1}:{(!floor ? "-" : whole ? "Y" : "n")}");
            }
            report.Info($"floor map {label}, home {home:F1}, door {origin:F1}:{row}");
        }
    }
}
#endif
