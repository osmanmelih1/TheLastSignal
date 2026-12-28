#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Game;
using TheLastSignal.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>Standalone timing probe. Runs separately from the fixed-step E2E bot.</summary>
    public sealed class CityProfile : MonoBehaviour
    {
        private const int Frames = 1200;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-tlsE2E") >= 0 ||
                (Array.IndexOf(args, "-tlsCityProfile") < 0 && Array.IndexOf(args, "-tlsChapterProfile") < 0))
                return;

            var host = new GameObject(nameof(CityProfile));
            DontDestroyOnLoad(host);
            host.AddComponent<CityProfile>();
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tlsChapterProfile") >= 0)
            {
                yield return ChapterSamples();
                yield break;
            }
            SceneFlow.NewGame();
            Cinematics.OpeningCinematic.Wanted = false; // this measures the city, the opening has its own test
            float deadline = Time.realtimeSinceStartup + 45;
            while (SceneManager.GetActiveScene().name != SceneFlow.FirstChapter)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    Application.Quit(2);
                    yield break;
                }
                yield return null;
            }

            yield return new WaitForSecondsRealtime(2);
            var inventory = FindFirstObjectByType<Inventory>();
            var groups = FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
            Debug.Log($"CITY hardware={SystemInfo.graphicsDeviceName} resolution={Screen.width}x{Screen.height} " +
                      $"captureDelta={Time.captureDeltaTime} LODGroups={groups.Length}");
            yield return Measure("start-unarmed");
            // Controlled comparison at the same camera. This grant is never gameplay evidence.
            if (!inventory || !inventory.TryAddWeapon(12))
            {
                Application.Quit(3);
                yield break;
            }
            yield return Measure("start-armed");
            foreach (var group in groups) group.ForceLOD(0);
            yield return Measure("start-armed-LOD0");
            foreach (var group in groups) group.ForceLOD(-1);
            yield return Measure("start-armed-repeat");
            Application.Quit(0);
        }

        // Opt-in performance fixture only. No captured frame rate, no E2E input or gameplay verdict.
        private IEnumerator ChapterSamples()
        {
            Debug.Log($"PROFILE cpu={SystemInfo.processorType} gpu={SystemInfo.graphicsDeviceName} " +
                      $"ramMB={SystemInfo.systemMemorySize} resolution={Screen.width}x{Screen.height} " +
                      $"captureDelta={Time.captureDeltaTime} graphics={SystemInfo.graphicsDeviceType}");
            foreach (string chapter in E2ERunner.ChapterOrder)
            {
                yield return SceneManager.LoadSceneAsync(chapter);
                yield return new WaitForSecondsRealtime(2);
                var motor = FindFirstObjectByType<PlayerMotor>();
                if (!motor || SceneManager.GetActiveScene().name != chapter)
                {
                    Application.Quit(4);
                    yield break;
                }
                yield return Measure(chapter + "-entry");
                if (chapter != "LastSignal") continue;

                // Run the real wave near its rally point. Heal during this stress sample only.
                var wave = FindFirstObjectByType<EnemyWaveSpawner>();
                if (!wave || !wave.RallyPoint || !motor.TryGetComponent(out TheLastSignal.Combat.Health player))
                {
                    Application.Quit(5);
                    yield break;
                }
                motor.Teleport(wave.RallyPoint.position + Vector3.up * 0.1f, 0f);
                motor.GetComponent<PlayerCamera>().SetLook(0f, 12f);
                // The fixture only owns this coroutine for the duration of this specific wave.
                var protection = StartCoroutine(ProtectSample(player, wave));
                try
                {
                    wave.Begin();
                    float deadline = Time.realtimeSinceStartup + 35f;
                    while (wave && wave.AliveCount < 3 && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    if (!wave || wave.AliveCount != 3 || !player || player.IsDead)
                    {
                        Application.Quit(6);
                        yield break;
                    }
                    yield return new WaitForSecondsRealtime(3);
                    yield return Measure("LastSignal-wave");
                    Debug.Log($"PROFILE alive={wave.AliveCount} elapsed={wave.Elapsed:F1} player={motor.transform.position} " +
                              $"attacking={FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Count(n => n.State == NpcState.Attack)}");
                }
                finally
                {
                    StopCoroutine(protection);
                }
            }
            Application.Quit(0);
        }

        private static IEnumerator ProtectSample(TheLastSignal.Combat.Health player, EnemyWaveSpawner wave)
        {
            while (player && !player.IsDead && wave && wave.gameObject.scene == SceneManager.GetActiveScene())
            {
                if (player.Current < player.Maximum / 2)
                    player.Heal(player.Maximum);
                yield return null;
            }
        }

        private static IEnumerator Measure(string label)
        {
            var render = ProfilerCategory.Render;
            var counters = new[]
            {
                ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread"),
                ProfilerRecorder.StartNew(render, "GPU Frame Time"),
                ProfilerRecorder.StartNew(render, "Draw Calls Count"),
                ProfilerRecorder.StartNew(render, "Triangles Count"),
                ProfilerRecorder.StartNew(render, "Batches Count"),
                ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory")
            };
            try
            {
                var samples = counters.Select(_ => new long[Frames]).ToArray();
                var times = new double[Frames];
                for (int i = 0; i < 180; i++) yield return null;
                var camera = Camera.main.transform;
                var position = camera.position;
                var rotation = camera.rotation;
                double start = Time.realtimeSinceStartupAsDouble;
                double last = start;
                for (int i = 0; i < Frames; i++)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    times[i] = (now - last) * 1000;
                    last = now;
                    for (int j = 0; j < counters.Length; j++)
                        samples[j][i] = counters[j].Valid ? counters[j].LastValue : -1;
                }

                Array.Sort(times);
                string medians = string.Join(",", samples.Select(values =>
                {
                    Array.Sort(values);
                    return values[Frames / 2].ToString(CultureInfo.InvariantCulture);
                }));
                int active = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Count(npc => !npc.IsDead);
                Debug.Log(FormattableString.Invariant(
                    $"CITY {label} npc={active} frames={Frames} fps={Frames/(last-start):F1} ms50={times[Frames/2]:F3} ms95={times[Frames*95/100]:F3} ms99={times[Frames*99/100]:F3} max={times[Frames-1]:F3} motion={Vector3.Distance(position,camera.position):F3} angle={Quaternion.Angle(rotation,camera.rotation):F3} median(mainNs,gpuNs,draws,tris,batches,bytes)={medians}"));
            }
            finally
            {
                foreach (var counter in counters) counter.Dispose();
            }
        }
    }
}
#endif
