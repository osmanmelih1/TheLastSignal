#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        private static readonly string[] AllChapters = { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" };
        private readonly List<ChapterAtmosphere> heldAtmospheres = new();

        /// <summary>
        /// For comparing values without a new build: <c>-tlsAtmosphere folder</c> reads "SceneName.json" over the chapter
        /// files in memory, <c>-tlsCam hipDistance,hipFov,wallBoost,aimDistance,aimFov,shoulder</c> replaces the camera values.
        /// </summary>
        private void HoldAtmospheres()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-tlsAtmosphere");
            foreach (string chapter in AllChapters)
            {
                ChapterAtmosphere file = ChapterAtmosphere.For(chapter);
                if (!file) continue;
                heldAtmospheres.Add(file);
                string trial = i >= 0 && i + 1 < args.Length ? Path.Combine(args[i + 1], chapter + ".json") : null;
                if (trial == null || !File.Exists(trial)) continue;
                JsonUtility.FromJsonOverwrite(File.ReadAllText(trial), file);
                report.Info($"trial values for {chapter} from {trial}");
            }
        }

        private void TryCamera()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-tlsCam");
            if (i < 0 || i + 1 >= args.Length) return;
            float[] v = args[i + 1].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            string[] names = { "hipDistance", "hipFov", "closeWallFovBoost", "aimDistance", "aimFov" };
            for (int n = 0; n < names.Length && n < v.Length; n++)
                typeof(PlayerCamera).GetField(names[n], BindingFlags.Instance | BindingFlags.NonPublic).SetValue(bot.Camera, v[n]);
            if (v.Length <= names.Length) return;
            FieldInfo shoulder = typeof(PlayerCamera).GetField("hipShoulder", BindingFlags.Instance | BindingFlags.NonPublic);
            var offset = (Vector3)shoulder.GetValue(bot.Camera);
            offset.x = v[names.Length];
            shoulder.SetValue(bot.Camera, offset);
        }

        // ================================================================ scenario "framing"

        /// <summary>
        /// How large the player stands in the picture and where, in open and narrow places of every chapter, exploring and
        /// aiming. Checks that no wall is between the player and the camera and that the crosshair stays free.
        /// </summary>
        private IEnumerator FramingScenario()
        {
            report.Info($"=== scenario framing at {Screen.width}x{Screen.height}");
            HoldAtmospheres();
            foreach (var (chapter, places) in new (string, (string name, string marker, Vector3 at, float yaw)[])[]
            {
                ("ForgottenCity", new[] { ("start", "", Vector3.zero, 0f), ("boulevard", "", new Vector3(4f, 5f, -84f), 0f), ("house", "", new Vector3(-83.5f, 5f, -14.5f), -45f) }),
                ("SilentHospital", new[] { ("start", "", Vector3.zero, 0f), ("corridor", "Marker_Wander_Listener_01_Corridor", Vector3.zero, 0f), ("ward", "Marker_Wander_Listener_02_WardA", Vector3.zero, 90f), ("corridor-back", "Marker_Wander_Listener_01_Corridor", Vector3.zero, 180f), ("upstairs", "Marker_Wander_Listener_03_Office", Vector3.zero, 90f) }),
                ("Awakening", new[] { ("start", "", Vector3.zero, 0f), ("hall", "Marker_Patrol_Runner_01", Vector3.zero, 0f), ("generator", "Marker_Pickup_Ammo_01_GeneratorRoom", Vector3.zero, 90f) }),
                ("LastSignal", new[] { ("start", "", Vector3.zero, 0f), ("roof", "", OpenRoof, 180f), ("roof-west", "", OpenRoof, 270f) })
            })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = bot.UseKits = false;
                yield return WaitFrames(3);
                npcs.RemoveEnemies("this scenario measures the picture");
                TryCamera();
                yield return WaitForTitle();
                var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
                foreach (var (name, marker, at, yaw) in places)
                {
                    if (name != "start")
                    {
                        GameObject mark = marker.Length > 0 ? GameObject.Find(marker) : null;
                        if (marker.Length > 0 && !mark) { report.Fail("framing place", $"{chapter}: no {marker}"); continue; }
                        Vector3 spot = mark ? mark.transform.position : at;
                        if (Physics.Raycast(spot + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 4f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore)) spot = floor.point;
                        Put(spot, yaw);
                        bot.Camera.SetLook(yaw, 4f);
                    }
                    bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.Pistol);
                    yield return WaitSeconds(1.6f);
                    // Without this a place without a floor would pass everything below: nothing is in the way while falling.
                    report.Check(bot.Motor.IsGrounded, $"{chapter} {name}: the player stands on the ground", $"feet at {bot.Position}");
                    float hipFov = Camera.main.fieldOfView;
                    Frame(chapter, name, "explore", follow);
                    yield return Picture($"framing-{chapter}-{name}-explore");
                    input.HoldAim(true);
                    float widest = 0f, last = hipFov;
                    for (int i = 0; i < 40; i++)
                    {
                        yield return null;
                        widest = Mathf.Max(widest, Mathf.Abs(Camera.main.fieldOfView - last));
                        last = Camera.main.fieldOfView;
                    }
                    Frame(chapter, name, "aim", follow);
                    report.Check(bot.Camera.AimWeight == 1f && Camera.main.fieldOfView < hipFov && widest < 6f, $"{chapter} {name}: the camera comes closer in one soft movement",
                        $"FOV {hipFov:F1} -> {Camera.main.fieldOfView:F1}, largest step {widest:F1} deg", E2EEvidence.VirtualAction);
                    yield return Picture($"framing-{chapter}-{name}-aim");
                    input.HoldAim(false);
                    yield return WaitSeconds(0.6f);
                    report.Check(bot.Camera.AimWeight == 0f && Mathf.Abs(Camera.main.fieldOfView - hipFov) < 0.05f, $"{chapter} {name}: and goes back to the same picture",
                        $"FOV {Camera.main.fieldOfView:F2}", E2EEvidence.VirtualAction);
                }
            }
            bot.CombatEnabled = bot.UseKits = true;
        }

        private void Frame(string chapter, string place, string mode, CinemachineThirdPersonFollow follow)
        {
            Camera view = Camera.main;
            Vector3 feet = bot.Position, pivot = bot.Camera.CameraTarget.position;
            Vector3 low = view.WorldToViewportPoint(feet), high = view.WorldToViewportPoint(feet + Vector3.up * 2f), human = view.WorldToViewportPoint(feet + Vector3.up * 1.84f);
            float depth = Vector3.Dot(pivot - view.transform.position, view.transform.forward);
            // The near side of the 0.4 m wide capsule, on the side of the crosshair.
            float edge = view.WorldToViewportPoint(feet + Vector3.up * 1.2f + view.transform.right * 0.4f).x;
            report.Info(string.Format(CultureInfo.InvariantCulture,
                "FRAME\t{0}\t{1}\t{2}\tdepth {3:F2}/{4:F2} m\tFOV {5:F1}\theight {6:P0} (1.84 m model {7:P0})\tfeet {8:P0}\thead {9:P0}\tx {10:P0}\tedge {11:P0}\thidden {12}",
                chapter, place, mode, depth, follow.CameraDistance, view.fieldOfView, high.y - low.y, human.y - low.y, low.y, high.y, low.x, edge, bot.Camera.BodyHidden));
            bool clear = !Physics.Linecast(pivot, view.transform.position, out RaycastHit wall, follow.AvoidObstacles.CollisionFilter, QueryTriggerInteraction.Ignore);
            report.Check(clear && !Physics.CheckSphere(view.transform.position, 0.08f, follow.AvoidObstacles.CollisionFilter, QueryTriggerInteraction.Ignore),
                $"{chapter} {place} {mode}: no wall in front of or around the camera", clear ? $"depth {depth:F2} m" : wall.collider.name);
            report.Check(bot.Camera.BodyHidden || edge < 0.5f, $"{chapter} {place} {mode}: the body leaves the crosshair free", $"body ends at {edge:P1}");
        }

        // ================================================================ scenario "atmosphere"

        private static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;

        /// <summary>The picture belongs to the chapter the player is in, and every other loaded chapter is dark.</summary>
        private void CheckOwner(string chapter, string when)
        {
            ChapterAtmosphere file = ChapterAtmosphere.For(chapter);
            ChapterScene scene = ChapterScene.Find(chapter);
            if (!file || !scene) { report.Fail($"{chapter}: atmosphere file", $"file {(bool)file}, scene {(bool)scene}"); return; }
            // Outside the hour moves on, so only its start is compared there.
            bool dayOnly = scene.Hour > 0.02f;
            report.Check(dayOnly || Near(RenderSettings.ambientSkyColor, file.Sky) && Near(RenderSettings.ambientEquatorColor, file.Equator) && Near(RenderSettings.ambientGroundColor, file.Ground) &&
                Near(RenderSettings.fogColor, file.Fog) && Mathf.Abs(RenderSettings.fogDensity - file.FogDensity) < 0.0005f && RenderSettings.ambientMode == AmbientMode.Trilight,
                $"{chapter}: ambient light and fog are this chapter's own {when}",
                $"sky {RenderSettings.ambientSkyColor}, fog {RenderSettings.fogColor} {RenderSettings.fogDensity:F4}, hour {scene.Hour:F2}");
            Light sun = RenderSettings.sun;
            report.Check(sun && sun.gameObject.scene.name == chapter && sun.isActiveAndEnabled &&
                (dayOnly || Near(sun.color, file.KeyColor) && Mathf.Abs(sun.intensity - file.KeyIntensity) < 0.01f), $"{chapter}: its own sun or moon shines {when}",
                sun ? $"{sun.gameObject.scene.name}/{sun.name} {sun.color} {sun.intensity:F2}" : "none");
            string[] strangers = FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.isActiveAndEnabled && l.intensity > 0.001f && l.gameObject.scene.name != chapter && ChapterScene.Of(l.gameObject.scene))
                .Select(l => $"{l.gameObject.scene.name}/{l.name}")
                .Concat(FindObjectsByType<Volume>(FindObjectsSortMode.None).Where(v => v.isActiveAndEnabled && v.isGlobal && v.weight > 0.001f && v.gameObject.scene.name != chapter && ChapterScene.Of(v.gameObject.scene))
                .Select(v => $"{v.gameObject.scene.name}/{v.name} weight {v.weight:F2}")).ToArray();
            report.Check(strangers.Length == 0, $"{chapter}: no light or grade of a sleeping chapter reaches the picture {when}", $"{ChapterScene.Loaded.Count} chapters loaded, {strangers.Length} strangers {string.Join(", ", strangers.Take(4))}");
        }

        /// <summary>Each chapter started directly, then all four walked in one go, with the owner of the light checked each time.</summary>
        private IEnumerator AtmosphereScenario()
        {
            report.Info("=== scenario atmosphere: every chapter shows its own light, and a sleeping one shows none");
            HoldAtmospheres();
            foreach (string chapter in AllChapters)
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                yield return WaitFrames(3);
                npcs.RemoveEnemies("this scenario watches the light");
                yield return WaitForTitle();
                CheckOwner(chapter, "after a direct start");
                report.Info($"LIGHT\t{chapter}\tpicture {MeasureLuminance(Camera.main):F3}");
            }
            ChapterCarryOver.Clear();
            yield return LoadScene(AllChapters[0]);
            if (!bot.Bind()) { Abort("player present", AllChapters[0]); yield break; }
            bot.CombatEnabled = false;
            for (int i = 0; i + 1 < AllChapters.Length; i++)
            {
                string chapter = AllChapters[i], next = AllChapters[i + 1];
                yield return WaitFrames(3);
                npcs.RemoveEnemies("this scenario walks through doors");
                ChapterExit exit = ActiveExit();
                CompleteUntilExit(chapter);
                ChapterStreamer.Preload(next);
                yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                StandBefore(exit, chapter == "ForgottenCity" ? 9f : chapter == "SilentHospital" ? 6.5f : 5.9f);
                yield return SettleView();
                CheckOwner(chapter, $"while {next} waits behind its door");
                yield return Picture($"atmosphere-{i}-{chapter}-before-the-door");
                yield return WalkThrough(exit);
                if (ChapterStreamer.Current != next) { report.Fail("walked on", ChapterStreamer.Current); yield break; }
                bot.Stop();
                yield return WaitReal(() => !ChapterStreamer.IsStreaming && ChapterGradeFade.Progress >= 1f && !ChapterGradeFade.IsRunning, 15f);
                yield return WaitFrames(5);
                CheckOwner(next, "after walking in");
                yield return Picture($"atmosphere-{i}-{next}-after-the-door");
                watch = null;
            }
            bot.CombatEnabled = true;
        }
    }
}
#endif
