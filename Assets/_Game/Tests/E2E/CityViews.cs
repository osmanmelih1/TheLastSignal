#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TheLastSignal.Game;
using Unity.Profiling;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Timing and pictures of one chapter from fixed camera places, in real time and without the test bot.
    /// <c>-tlsViews &lt;list.tsv&gt; &lt;out folder&gt; [-tlsScene name] [-tlsShots] [-tlsSeconds 2]</c>. One line per place: name, camera
    /// x y z, target x y z. Enemies are switched off, so two builds show the same picture. Not in release builds.
    /// <c>-tlsCompare &lt;file&gt;</c> repeats every place with parts of the scene switched off: a name, then their paths with ; between.
    /// </summary>
    public sealed class CityViews : MonoBehaviour
    {
        private static string[] args;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-tlsViews") < 0) return;
            var host = new GameObject(nameof(CityViews));
            DontDestroyOnLoad(host);
            host.AddComponent<CityViews>();
        }

        private static string After(string name, int places = 1)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + places < args.Length ? args[i + places] : null;
        }

        private IEnumerator Start()
        {
            var c = CultureInfo.InvariantCulture;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            string folder = After("-tlsViews", 2);
            Directory.CreateDirectory(folder);
            bool shots = Array.IndexOf(args, "-tlsShots") >= 0;
            float seconds = float.Parse(After("-tlsSeconds") ?? "2", c);
            string scene = After("-tlsScene") ?? SceneFlow.FirstChapter;
            double began = Time.realtimeSinceStartupAsDouble;
            yield return SceneManager.LoadSceneAsync(scene);
            if (Array.IndexOf(args, "-tlsPowered") >= 0)
            {
                // As after a restart with everything switched on: the second load finds the switches used.
                foreach (Interaction.ObjectiveSwitch device in FindObjectsByType<Interaction.ObjectiveSwitch>(FindObjectsSortMode.None))
                    WorldState.Set(WorldState.KeyOfEvent(scene, device.EventId), true);
                yield return SceneManager.LoadSceneAsync(scene);
            }
            double loaded = Time.realtimeSinceStartupAsDouble - began;
            yield return new WaitForSecondsRealtime(2f);
            foreach (AI.NpcBrain npc in FindObjectsByType<AI.NpcBrain>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            Camera view = Camera.main;
            foreach (CinemachineBrain brain in FindObjectsByType<CinemachineBrain>(FindObjectsSortMode.None)) brain.enabled = false;

            var text = new StringBuilder();
            text.AppendLine($"{SystemInfo.graphicsDeviceName} | {SystemInfo.graphicsDeviceType} | {SystemInfo.processorType} | {Screen.width}x{Screen.height} | " +
                            $"pipeline {GraphicsSettings.currentRenderPipeline?.name} | {scene} loaded in {loaded.ToString("F1", c)} s | renderers {FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length}");
            text.AppendLine("view\tfps\tms avg\tms p99\tcpu main\tcpu render\tgpu\tframes\tdraws\tset pass\ttriangles\t1% low");
            var counters = new[] { "Draw Calls Count", "SetPass Calls Count", "Triangles Count" }.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
            var timing = new FrameTiming[1];
            string variants = After("-tlsCompare");
            foreach (string[] variant in variants == null ? new[] { new[] { "" } } : File.ReadAllLines(variants).Where(l => l.Length > 0).Select(l => l.Split('\t')))
            {
            GameObject[] away = variant.Length < 2 ? Array.Empty<GameObject>() : variant[1].Split(';').Where(p => p.Length > 0).Select(GameObject.Find).ToArray();
            if (variants != null) text.AppendLine($"# {variant[0]}: {away.Count(g => g)} parts switched off, {away.Count(g => !g)} not found");
            foreach (GameObject part in away) if (part) part.SetActive(false);
            string prefix = variants == null ? "" : variant[0] + "_";
            foreach (string line in File.ReadAllLines(After("-tlsViews")))
            {
                string[] f = line.Split('\t');
                if (f.Length < 7 || line[0] == '#') continue;
                float[] v = f.Skip(1).Take(6).Select(s => float.Parse(s, c)).ToArray();
                Vector3 at = new(v[0], v[1], v[2]);
                view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(v[3], v[4], v[5]) - at));
                for (double until = Time.realtimeSinceStartupAsDouble + 0.8; Time.realtimeSinceStartupAsDouble < until;) yield return null;
                var frames = new List<double>();
                double main = 0, render = 0, gpu = 0;
                int timed = 0;
                var counted = new double[counters.Length];
                double start = Time.realtimeSinceStartupAsDouble, last = start;
                while (last - start < seconds)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    frames.Add((now - last) * 1000);
                    for (int i = 0; i < counters.Length; i++) counted[i] += counters[i].LastValue;
                    last = now;
                    if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                    main += timing[0].cpuMainThreadFrameTime;
                    render += timing[0].cpuRenderThreadFrameTime;
                    gpu += timing[0].gpuFrameTime;
                    timed++;
                }
                frames.Sort();
                double Mean(double sum) => timed > 0 ? sum / timed : -1;
                text.AppendLine(string.Format(c, "{0}\t{1:F0}\t{2:F2}\t{3:F2}\t{4:F2}\t{5:F2}\t{6:F2}\t{7}\t{8:F0}\t{9:F0}\t{10:F0}\t{11:F0}", prefix + f[0], frames.Count / (last - start),
                    frames.Average(), frames[frames.Count * 99 / 100], Mean(main), Mean(render), Mean(gpu), frames.Count,
                    counted[0] / frames.Count, counted[1] / frames.Count, counted[2] / frames.Count, 1000 / frames.Skip(frames.Count * 99 / 100).Average()));
                if (!shots) continue;
                ScreenCapture.CaptureScreenshot($"{folder}/{prefix}{f[0]}.png");
                yield return null;
                yield return null;
            }
            foreach (GameObject part in away) if (part) part.SetActive(true);
            }
            text.AppendLine($"memory MB: used {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20}, graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20}");
            File.WriteAllText($"{folder}/views.txt", text.ToString());
            Application.Quit(0);
        }
    }
}
#endif
