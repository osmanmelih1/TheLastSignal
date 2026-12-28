#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// TLS-OVERNIGHT-PRODUCTION-INTEGRATION-02. The companion behind a player who jumps on and on while walking or running
    /// ("companion-jump": 10, 20 and 30 jumps in a row, sudden turns, jumps on the spot), on the stairs of the hospital and
    /// of Awakening ("companion-jump-stairs"), and through all doorways ("companion-jump-world").
    /// The player jumps again in the frame of landing, the hardest case for a follower that waits for solid ground.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private int hops;
        private bool hopping;

        /// <summary>Jumps again at every landing while the player moves. Counts the jumps that really left the ground.</summary>
        private IEnumerator Hop(bool onTheSpot = false)
        {
            hopping = true;
            hops = 0;
            bool air = false;
            while (hopping)
            {
                PlayerMotorState(out bool grounded, out float pace);
                if (!grounded && !air) hops++;
                air = !grounded;
                if (grounded && (onTheSpot || pace > 1f)) bot.Motor.RequestScriptedJump();
                yield return null;
            }
        }

        private void PlayerMotorState(out bool grounded, out float pace)
        {
            grounded = !bot.Player || bot.Motor.IsGrounded;
            pace = bot.Player ? bot.Motor.PlanarSpeed : 0f;
        }

        private IEnumerator SheRests(string label, float limit)
        {
            float t = 0f;
            for (; t < 9f && !(HerGap < 4.2f && Her.State is CompanionState.Idle or CompanionState.Hide); t += Time.deltaTime) yield return null;
            report.Check(t < limit, $"{label}: the player stops and she comes to rest beside them", $"{t:F1} s, {HerGap:F1} m, {Her.State}");
        }

        private void NobodyElse()
        {
            npcs.RemoveEnemies("this scenario is about the way");
            foreach (EnemyWaveSpawner wave in FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None)) wave.enabled = false;
        }

        private IEnumerator CompanionJump()
        {
            report.Info("=== scenario companion-jump: forward with one jump after the other");
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            NobodyElse();
            CompleteUntilExit("ForgottenCity");
            var goals = new List<Vector3>();
            foreach (Vector3 place in FindObjectsByType<Pickup>(FindObjectsSortMode.None).Select(p => p.transform.position).Concat(FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None).Select(c => c.InteractPosition)))
                if (bot.TryReachablePoint(place, 3f, out Vector3 point, out _)) goals.Add(point);
            foreach ((int count, bool sprint) in new[] { (10, false), (10, true), (20, true), (30, false) })
            {
                string label = $"{count} jumps in a row while {(sprint ? "running" : "walking")}";
                var ways = goals.Select(g => (g, ok: bot.TryReachablePoint(g, 1f, out _, out float length), length)).Where(w => w.ok).OrderByDescending(w => w.length).ToList();
                if (ways.Count == 0) { report.Fail(label, "no way"); continue; }
                var log = new CompanionLog(); var way = new E2EResult();
                StartCoroutine(log.Run(bot));
                Coroutine hop = StartCoroutine(Hop()), walk = StartCoroutine(bot.MoveTo(ways[0].g, 1f, 90f, sprint, way));
                float t = 0f, sum = 0f; int frames = 0; Vector3 from = bot.Position;
                for (; t < 45f && hops < count; t += Time.deltaTime) { sum += HerGap; frames++; yield return null; }
                float last = HerGap;
                hopping = false; StopCoroutine(hop); StopCoroutine(walk); bot.Stop();
                yield return SheRests(label, 4f);
                log.Stop = true;
                foreach (string why in log.Why) report.Info($"{label}: held up {why}");
                report.Check(hops >= count, $"{label}: done", $"{hops} jumps, {t:F1} s, {Vector3.Distance(from, bot.Position):F0} m as the crow flies");
                report.Check(log.Farthest < 9f && log.LongestLost < 1f && log.Seats == 0, $"{label}: she keeps up on foot", $"gap mean {sum / Mathf.Max(1, frames):F1} m, at the last jump {last:F1} m; {log.Text}", E2EEvidence.InputBypass);
                report.Check(log.InWall <= log.Frames / 200 && log.OffFloor <= log.Frames / 200, $"{label}: she stays on the floor and out of walls", $"in a wall {log.InWall} at {log.WallAt:F1}, no floor {log.OffFloor} at {log.FloorAt:F1} of {log.Frames}");
                if (count == 20) yield return Picture("companion-jump-20");
            }

            // back and forth: a sudden turn after every third jump
            var turns = new CompanionLog(); StartCoroutine(turns.Run(bot));
            Coroutine again = StartCoroutine(Hop());
            float yaw = bot.Camera.Yaw;
            for (int turn = 0; turn < 6; turn++)
            {
                int goal = hops + 3;
                bot.Camera.SetLook(yaw + (turn % 2 == 0 ? 180f : 0f), 4f);
                for (float t = 0f; t < 5f && hops < goal; t += Time.deltaTime) { bot.Motor.ScriptedMove = Vector2.up; bot.Motor.ScriptedSprint = turn % 3 == 0; yield return null; }
            }
            hopping = false; StopCoroutine(again); bot.Stop();
            yield return SheRests("sudden turns", 4f);
            turns.Stop = true;
            report.Check(turns.Farthest < 9f && turns.Seats == 0 && turns.InPicture <= turns.Frames / 20, "sudden turns between jumps: she stays near, on foot and out of the picture", $"{turns.Text}, in the picture {turns.InPicture}", E2EEvidence.InputBypass);

            // on the spot she has no reason to go anywhere
            yield return WaitSeconds(1f);
            Vector3 stood = Her.transform.position; float moved = 0f;
            Coroutine spot = StartCoroutine(Hop(true));
            for (float t = 0f; t < 6f && hops < 5; t += Time.deltaTime) { moved = Mathf.Max(moved, Vector3.Distance(stood, Her.transform.position)); yield return null; }
            hopping = false; StopCoroutine(spot);
            report.Check(hops >= 5 && moved < 1.2f, "jumps on the spot: she stays where she is", $"{hops} jumps, she moved {moved:F2} m");
        }

        private IEnumerator CompanionJumpStairs()
        {
            foreach (string chapter in new[] { "SilentHospital", "Awakening" })
            {
                report.Info($"=== scenario companion-jump-stairs: {chapter}");
                yield return CompanionStart(chapter);
                if (aborted || !Her) yield break;
                NobodyElse();
                if (chapter == "Awakening") yield return GeneratorByHand();
                CompleteWithDevices(chapter);
                yield return WaitSeconds(2f);
                npcs.RemoveEnemies("a wave of a machine");
                if (!SlopeForPlayer(out Vector3 low, out Vector3 high, out float angle)) { report.Fail($"{chapter}: stairs", "none"); continue; }
                var way = new E2EResult(); var log = new CompanionLog();
                yield return bot.MoveTo(low, 0.8f, 90f, true, way);
                yield return SheRests($"{chapter}: foot of the stairs", 9f);
                StartCoroutine(log.Run(bot));
                Coroutine hop = StartCoroutine(Hop());
                yield return bot.MoveTo(high, 0.8f, 25f, false, way); bool up = way.Ok;
                yield return SheRests($"{chapter}: up {high.y - low.y:F1} m of stairs ({angle:F0} deg) with jumps", 6f); float gapUp = HerGap;
                yield return bot.MoveTo(low, 0.8f, 25f, true, way); bool down = way.Ok;
                hopping = false; StopCoroutine(hop); bot.Stop();
                yield return SheRests($"{chapter}: down again", 6f);
                log.Stop = true;
                foreach (string why in log.Why) report.Info($"{chapter}: held up {why}");
                report.Check(up && down && hops >= 4 && gapUp < 4.5f && HerGap < 4.5f && log.SeatsSeen == 0, $"{chapter}: she follows a jumping player on the stairs", $"{hops} jumps, up {gapUp:F1} m, down {HerGap:F1} m; {log.Text}", E2EEvidence.InputBypass);
            }
        }

        private IEnumerator CompanionJumpWorld()
        {
            Coroutine hop = StartCoroutine(Hop());
            yield return CompanionWorld();
            hopping = false; StopCoroutine(hop);
            report.Info($"{hops} jumps on the way through all doorways");
        }
    }
}
#endif
