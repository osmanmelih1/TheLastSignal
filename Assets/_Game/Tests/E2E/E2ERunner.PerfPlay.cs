#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>Calls back once at the end of every frame, also while a nested step of the bot is running.</summary>
        private sealed class FrameTicker : MonoBehaviour
        {
            public Action Tick;
            private void LateUpdate() => Tick?.Invoke();
        }

        /// <summary>
        /// Scenario "perf-play": frame times of the city while it is played. Real time, enemies, sounds and HUD on, the
        /// player sprints through every area, then fights four enemies, then walks into the hospital. The player is kept
        /// alive, so this is a measurement and not a test of difficulty.
        /// </summary>
        private IEnumerator PerfPlayScenario()
        {
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate;
            float capture = Time.captureDeltaTime;
            npcs.Quiet = quietObservers = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 0f;
            var log = new FrameLog();
            var ticker = gameObject.AddComponent<FrameTicker>();
            var slow = new List<string>();
            bool counting = false;
            int most = 0;
            string area = "";
            NpcBrain[] all = Array.Empty<NpcBrain>();
            ticker.Tick = () =>
            {
                if (!counting) return;
                KeepAlive();
                log.Add();
                int after = 0;
                foreach (NpcBrain n in all) if (n && !n.IsDead && n.State is NpcState.Chase or NpcState.Attack) after++;
                most = Mathf.Max(most, after);
                float ms = Time.unscaledDeltaTime * 1000f;
                if (ms > 33.3f) slow.Add($"{area} {ms:F0} ms at {bot.Position:F0}");
            };
            void Begin(string name)
            {
                all = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
                (area, most, counting) = (name, 0, true);
                log.Clear();
            }
            void End()
            {
                counting = false;
                report.Info($"{log.Report(area)}, enemies awake {all.Count(n => n && !n.IsDead && n.isActiveAndEnabled)}, most in pursuit {most}");
            }
            report.Info($"=== scenario perf-play at {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, " +
                $"{SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}. No vsync and no frame limit during the run (the game's own values {vsync} / {limit} come back afterwards)");
            try
            {
                ChapterCarryOver.Clear();
                float clock = Time.realtimeSinceStartup;
                yield return LoadScene(SceneFlow.FirstChapter);
                report.Info($"{SceneFlow.FirstChapter} loaded in {Time.realtimeSinceStartup - clock:F2} s");
                if (!bot.Bind()) { Abort("player present", SceneFlow.FirstChapter); yield break; }
                bot.CombatEnabled = false;
                bot.NeverTeleport = true;
                yield return WaitReal(ScreenFader_Clear, 8f);
                var walk = new E2EResult();
                int areas = 0;
                foreach (var (name, points) in new (string, Vector3[])[]
                {
                    ("forest entrance and road", new[] { new Vector3(-94.6f, 9f, -282.4f), new Vector3(-80f, 8f, -258f), new Vector3(-56f, 7f, -238f) }),
                    ("forest camp and trail", new[] { new Vector3(-47f, 7f, -225f), new Vector3(-24.5f, 6f, -226f), new Vector3(-8f, 5.4f, -210f) }),
                    ("transport yard", new[] { new Vector3(2f, 5f, -171f), new Vector3(2f, 5f, -136f) }),
                    ("D5 depot inside", new[] { new Vector3(-33f, 5f, -124f), new Vector3(-24f, 5f, -116f), new Vector3(-40f, 5f, -104f) }),
                    ("boulevard", new[] { new Vector3(4f, 5f, -84f), new Vector3(4f, 5f, -34f) }),
                    ("D5 market inside", new[] { new Vector3(-20f, 5f, -52f), new Vector3(-31f, 5f, -62f), new Vector3(-22f, 5f, -62f) }),
                    ("Elm Street", new[] { new Vector3(-41f, 5f, -25f), new Vector3(-100f, 5f, -25f) }),
                    ("D5 house A inside", new[] { new Vector3(-83.5f, 5f, -14.5f), new Vector3(-88f, 5f, -9f), new Vector3(-83.5f, 5f, -14.5f) }),
                    ("D5 house B inside", new[] { new Vector3(-56.5f, 5f, -35.5f), new Vector3(-61f, 5f, -40f), new Vector3(-56.5f, 5f, -35.5f) }),
                    ("parking", new[] { new Vector3(45f, 5f, -65f), new Vector3(68f, 5f, -62f), new Vector3(62f, 5f, -42f) }),
                    ("hospital plaza", new[] { new Vector3(4f, 5f, -30f), new Vector3(4f, 5f, -12f) })
                })
                {
                    if (!NavMesh.SamplePosition(points[0], out NavMeshHit start, 5f, NavMesh.AllAreas)) { report.Info($"PERF {name}: NOT RUN, no floor at {points[0]}"); continue; }
                    Vector3 to = points[1] - points[0];
                    Put(start.position + Vector3.up * 0.05f, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                    bot.Camera.SetLook(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 6f);
                    yield return WaitReal(() => false, 1f); // the camera and the LODs settle after the jump
                    Begin(name);
                    float until = Time.realtimeSinceStartup + 5f;
                    for (int i = 1; Time.realtimeSinceStartup < until && i < 40; i++)
                    {
                        Vector3 goal = NavMesh.SamplePosition(points[i % points.Length], out NavMeshHit hit, 5f, NavMesh.AllAreas) ? hit.position : points[i % points.Length];
                        yield return bot.MoveTo(goal, 0.8f, 6f, true, walk, () => Time.realtimeSinceStartup > until);
                        yield return null;
                    }
                    End();
                    areas++;
                }

                // Four enemies of the city after the player on the boulevard, real shots until the time is over.
                Put(new Vector3(4f, 5f, -60f), 0f);
                if (NavMesh.SamplePosition(new Vector3(4f, 5f, -60f), out NavMeshHit middle, 5f, NavMesh.AllAreas)) Put(middle.position + Vector3.up * 0.05f);
                bot.Inventory.RestoreState(60, 8, 0, 0, true, null, true, WeaponSlot.None);
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                report.Intervention(E2EEvidence.ApiProbe, "place four enemies around the player and keep the player alive while frames are counted");
                all = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
                int placed = 0;
                foreach (NpcBrain n in all.Where(n => !n.IsDead && n.isActiveAndEnabled).OrderBy(n => Vector3.Distance(n.transform.position, bot.Position)))
                {
                    Vector3 at = bot.Position + Quaternion.Euler(0f, -45f + 30f * placed, 0f) * Vector3.forward * (9f + placed);
                    if (!NavMesh.SamplePosition(at, out NavMeshHit spot, 3f, NavMesh.AllAreas) || !n.GetComponent<NavMeshAgent>().Warp(spot.position)) continue;
                    n.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(bot.Position - spot.position, Vector3.up));
                    if (++placed == 4) break;
                }
                bot.CombatEnabled = true;
                int shots = bot.Shots, kills = bot.Kills;
                Begin("combat on the boulevard");
                yield return bot.Hold(bot.Position, () => false, 10f);
                End();
                bot.CombatEnabled = false;
                report.Info($"combat: {placed} enemies placed, shots {bot.Shots - shots}, kills {bot.Kills - kills}");

                // The next chapter is loaded beside the running one and entered on foot, in real time.
                ChapterExit exit = ActiveExit();
                StandBefore(exit, 9f);
                yield return WaitReal(() => false, 1f);
                Begin("hospital loading beside the city");
                clock = Time.realtimeSinceStartup;
                CompleteUntilExit(SceneFlow.FirstChapter);
                ChapterStreamer.Preload(exit.NextScene);
                yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                float ready = Time.realtimeSinceStartup - clock;
                yield return WaitReal(() => false, 1f);
                End();
                Begin("walk into the hospital");
                clock = Time.realtimeSinceStartup;
                yield return WalkThrough(exit);
                End();
                report.Info($"hospital ready beside the city after {ready:F2} s, then walked from 9 m before the door into {ChapterStreamer.Current} in {Time.realtimeSinceStartup - clock:F1} s");
                report.Info($"memory MB: used {Profiler.GetTotalAllocatedMemoryLong() >> 20}, reserved {Profiler.GetTotalReservedMemoryLong() >> 20}, graphics {Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20}");
                report.Info($"frames over 33 ms: {slow.Count}{(slow.Count == 0 ? "" : ": " + string.Join("; ", slow.Take(20)))}");
                report.Check(areas == 11 && placed > 0 && ChapterStreamer.Current == "SilentHospital", "performance walk complete",
                    $"{areas}/11 areas, {placed} enemies in the fight, now in {ChapterStreamer.Current}");
            }
            finally
            {
                Destroy(ticker);
                log.Dispose();
                npcs.Quiet = quietObservers = false;
                Time.captureDeltaTime = capture;
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = limit;
            }
        }
    }
}
#endif
