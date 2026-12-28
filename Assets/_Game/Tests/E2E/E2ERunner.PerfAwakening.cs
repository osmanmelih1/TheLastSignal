#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// Scenario "perf-awakening": frame times in the generator hall while the view turns once round, before and after
        /// the power is on, then with six Runners and six Listeners hunting the player there. Real time, no frame limit.
        /// </summary>
        private IEnumerator PerfAwakeningScenario()
        {
            const string Chapter = "Awakening";
            report.Info($"=== scenario perf-awakening at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}. Real time, no frame limit");
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate;
            float capture = Time.captureDeltaTime;
            var log = new FrameLog();
            npcs.Quiet = quietObservers = true;
            try
            {
                foreach (bool powered in new[] { false, true })
                {
                    Time.captureDeltaTime = capture;
                    ChapterCarryOver.Clear();
                    yield return LoadScene(Chapter);
                    if (powered)
                    {
                        // As after a restart with everything switched on: the second load finds the switches used.
                        foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
                            WorldState.Set(WorldState.KeyOfEvent(Chapter, device.EventId), true);
                        yield return LoadScene(Chapter);
                    }
                    if (!bot.Bind()) { Abort("player present", Chapter); yield break; }
                    bot.CombatEnabled = false;
                    yield return WaitReal(ScreenFader_Clear, 8f);
                    ObjectiveSwitch generator = FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None).FirstOrDefault(d => d.EventId == "aw_generator");
                    NpcBrain[] residents = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
                    NpcBrain runner = residents.FirstOrDefault(n => n is RunnerBrain), listener = residents.FirstOrDefault(n => n is ListenerBrain);
                    foreach (NpcBrain npc in residents) npc.gameObject.SetActive(false);
                    if (!generator || !runner || !listener ||
                        !NavMesh.SamplePosition(generator.transform.position + generator.transform.forward * 2f, out NavMeshHit spot, 4f, NavMesh.AllAreas))
                    {
                        report.Fail("generator, Runner and Listener to measure", $"{generator} {runner} {listener}");
                        continue;
                    }
                    report.Intervention(E2EEvidence.ApiProbe, "stand at the generator, keep the player alive while frames are counted");
                    Put(spot.position + Vector3.up * 0.05f);
                    QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 0f;

                    var crowd = new List<NpcBrain>();
                    foreach (int each in powered ? new[] { 0, 6 } : new[] { 0 })
                    {
                        while (crowd.Count < each * 2)
                        {
                            Vector3 place = spot.position + Quaternion.Euler(0f, crowd.Count * 30f, 0f) * Vector3.forward * 5f;
                            if (NavMesh.SamplePosition(place, out NavMeshHit free, 4f, NavMesh.AllAreas)) place = free.position;
                            GameObject copy = Instantiate((crowd.Count % 2 == 0 ? runner : listener).gameObject, place, Quaternion.identity);
                            copy.SetActive(true);
                            crowd.Add(copy.GetComponent<NpcBrain>());
                        }
                        float until = Time.realtimeSinceStartup + 2f;
                        while (Time.realtimeSinceStartup < until) { KeepAlive(); yield return null; }
                        log.Clear();
                        float began = Time.realtimeSinceStartup;
                        while (Time.realtimeSinceStartup < began + 8f)
                        {
                            KeepAlive();
                            bot.Look((Time.realtimeSinceStartup - began) * 45f, 6f);
                            yield return null;
                            log.Add();
                        }
                        report.Info(log.Report($"generator hall, power {(powered ? "on" : "off")}, {each} Runners and {each} Listeners"));
                        yield return Picture($"perf-awakening-{(powered ? "on" : "off")}-{each}");
                    }
                    if (powered)
                        report.Check(crowd.Count == 12 && crowd.All(n => n && !n.IsDead), "all twelve enemies alive during the measurement",
                            $"{crowd.Count(n => n && !n.IsDead)}, hunting {crowd.Count(n => n && n.State is NpcState.Chase or NpcState.Attack)}");
                }
            }
            finally
            {
                QualitySettings.vSyncCount = vsync; Application.targetFrameRate = limit; Time.captureDeltaTime = capture;
                log.Dispose();
                npcs.Quiet = quietObservers = false;
            }
        }
    }
}
#endif
