#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TheLastSignal.Audio;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// MANUAL-QA-FIX-01: watches every rendered frame of a chapter doorway, from the moment the door opens until the
    /// previous chapter is gone. The walk must be one unbroken shot: the same player, camera, HUD, audio and session
    /// objects, no curtain, no jump of player or camera, no dark or empty frame, and no halt in movement. The
    /// "passages" scenario walks, sprints and crouches through all three doorways and saves pictures and a frame log.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private struct PassageFrame
        {
            public int Frame;
            public string Scene;
            public Vector3 Player, Camera;
            public Quaternion View, Asked;
            public float Fov, Depth, Speed, Curtain, Luminance, Blend, RealMs;
            public bool Grounded, FloorBelow, Crouching;
            public bool EnemyAtLens; // a chaser between player and camera covers the picture by itself
            public int EmptyRays, Scenes;
        }

        private sealed class PassageWatch
        {
            public readonly List<PassageFrame> Frames = new();
            public string From, To, SystemsBefore, SystemsAfter;
            public Vector3 Origin, Forward;
            public float Pushing; // speed the player kept while input was held, lowest of the walk
            public bool Preloaded;
            public int CommitFrame = -1, GoneFrame = -1;
        }

        private PassageWatch watch;
        private RenderTexture watchTarget;
        private Texture2D watchPixels;
        private float watchClock;
        private string passageImages;

        /// <summary>Identity of everything that must survive the doorway as the same object.</summary>
        private static string PersistentSystems()
        {
            string Id<T>() where T : Component
            {
                T[] all = FindObjectsByType<T>(FindObjectsSortMode.None);
                return $"{typeof(T).Name}={string.Join("+", all.Select(o => o.GetInstanceID().ToString()))}";
            }
            return string.Join(" ", Id<PlayerMotor>(), Id<Camera>(), Id<AudioListener>(), Id<GameSession>(),
                Id<ObjectiveSystem>(), Id<SandboxHud>(), Id<SessionHud>(), Id<AudioDirector>(),
                Id<UnityEngine.EventSystems.EventSystem>());
        }

        private void HandleDoorOpened(string next)
        {
            ChapterExit[] exits = FindObjectsByType<ChapterExit>(FindObjectsSortMode.None);
            ChapterExit exit = exits.FirstOrDefault(e => e.NextScene == next);
            // On the way back the same doorway is walked from the other side.
            bool back = !exit;
            if (back) exit = exits.FirstOrDefault(e => e.gameObject.scene.name == next);
            if (!exit) return;
            watch = new PassageWatch
            {
                From = ChapterStreamer.Current, To = next, Origin = exit.PassageOrigin,
                Forward = back ? -exit.PassageForward : exit.PassageForward, SystemsBefore = PersistentSystems(),
                Preloaded = SceneManager.GetSceneByName(next).isLoaded
            };
            watchClock = Time.realtimeSinceStartup;
        }

        private readonly List<float> loadingFrames = new();
        private string loadingChapter;
        private float frameClock;

        // The next chapter loads while the player is still in play, before the door opens; a stall there is felt too.
        private void WatchLoading()
        {
            float now = Time.realtimeSinceStartup;
            string arriving = ChapterStreamer.PreloadingScene;
            bool busy = arriving != null && !ChapterStreamer.IsPreloadReady && !ChapterStreamer.IsStreaming;
            if (busy) loadingChapter = arriving;
            if (loadingChapter != null) loadingFrames.Add((now - frameClock) * 1000f);
            if (loadingChapter != null && !busy)
            {
                loadingFrames.Sort();
                report.Info($"loading {loadingChapter} beside the running chapter: {loadingFrames.Count} frames, real time median " +
                            $"{loadingFrames[loadingFrames.Count / 2]:F0} ms, longest {loadingFrames[^1]:F0} ms, " +
                            $"{loadingFrames.Count(ms => ms > 33f)} over 33 ms");
                loadingFrames.Clear();
                loadingChapter = null;
            }
            frameClock = now;
        }

        // Start of Update: transforms still hold the pose of the last rendered frame.
        private void WatchPassage()
        {
            WatchLoading();
            if (watch == null || watch.SystemsAfter != null) return;
            GameObject who = GameObject.FindWithTag("Player");
            Camera cam = Camera.main;
            if (!who || !cam)
            {
                report.Fail("player and camera exist on every frame", $"{watch.From} -> {watch.To} frame {Time.frameCount}");
                watch = null;
                return;
            }
            var motor = who.GetComponent<PlayerMotor>();
            float now = Time.realtimeSinceStartup;
            var frame = new PassageFrame
            {
                Frame = Time.frameCount, Scene = ChapterStreamer.Current, Player = who.transform.position,
                Camera = cam.transform.position, View = cam.transform.rotation, Asked = bot?.Asked ?? Quaternion.identity, Fov = cam.fieldOfView,
                Depth = Vector3.Dot(who.transform.position - watch.Origin, watch.Forward), Speed = motor.PlanarSpeed,
                Curtain = ScreenFader.Alpha, Blend = ChapterGradeFade.Progress, Grounded = motor.IsGrounded,
                EnemyAtLens = Physics.CheckSphere(cam.transform.position, 1.2f, LayerMask.GetMask("Enemy"), QueryTriggerInteraction.Ignore),
                Crouching = motor.IsCrouching, Scenes = ChapterScene.Loaded.Count(c => c.IsAwake), RealMs = (now - watchClock) * 1000f,
                FloorBelow = Physics.Raycast(who.transform.position + Vector3.up * 0.5f, Vector3.down, 1.5f, WorldMask,
                    QueryTriggerInteraction.Ignore)
            };
            // The lower half of the picture must always show something solid: no empty world, no missing floor.
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 9; x++)
                    if (!Physics.Raycast(cam.ViewportPointToRay(new Vector3((x + 0.5f) / 9f, (y + 0.5f) / 10f, 0f)), 400f, WorldMask,
                            QueryTriggerInteraction.Ignore))
                    {
                        if (frame.EmptyRays++ == 0 && watch.Frames.All(f => f.EmptyRays == 0))
                            ExplainEmptyRay(cam.ViewportPointToRay(new Vector3((x + 0.5f) / 9f, (y + 0.5f) / 10f, 0f)), x, y);
                    }
            if (passageImages != null)
                frame.Luminance = MeasureLuminance(cam);
            watch.Frames.Add(frame);
            if (watch.CommitFrame < 0 && frame.Scene == watch.To) watch.CommitFrame = watch.Frames.Count - 1;
            if (watch.GoneFrame < 0 && watch.CommitFrame >= 0 && OnlyAwake(watch.To)) watch.GoneFrame = watch.Frames.Count - 1;
            if (watch.GoneFrame >= 0 && !ChapterStreamer.IsStreaming && ChapterGradeFade.Progress >= 1f)
                watch.SystemsAfter = PersistentSystems();
            watchClock = Time.realtimeSinceStartup; // the measurement above is not part of the frame
        }

        // A ray without a hit is either a hole in the world or a query that misses what stands there. Asks every
        // collider on the way directly, then asks the physics scene again after a sync.
        private void ExplainEmptyRay(Ray ray, int x, int y)
        {
            var onTheWay = new List<(float At, string Text)>();
            int active = 0;
            foreach (Collider c in FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool on = c.enabled && c.gameObject.activeInHierarchy;
                if (on) active++;
                if (c.isTrigger || ((1 << c.gameObject.layer) & WorldMask) == 0) continue;
                if (on && c.Raycast(ray, out RaycastHit direct, 400f))
                    onTheWay.Add((direct.distance, $"{c.name} [{c.gameObject.scene.name}] answers directly at {direct.distance:F1} m, found nearby: " +
                                                  Physics.OverlapSphere(direct.point, 0.3f, WorldMask, QueryTriggerInteraction.Ignore).Contains(c)));
                else if (!on && c.name.Contains("floor", StringComparison.OrdinalIgnoreCase))
                    onTheWay.Add((900f, $"{c.name} [{c.gameObject.scene.name}] is off"));
            }
            Physics.SyncTransforms();
            bool after = Physics.Raycast(ray, out RaycastHit again, 400f, WorldMask, QueryTriggerInteraction.Ignore);
            report.Info($"first empty ray at column {x}, row {y}, {ray.origin:F2} towards {ray.direction:F2}, {active} colliders on; " +
                        $"after a sync it hits {(after ? again.collider.name : "nothing")}; on the way: " +
                        (onTheWay.Count == 0 ? "nothing" : string.Join("; ", onTheWay.OrderBy(e => e.At).Take(6).Select(e => e.Text))));
        }

        /// <summary>
        /// Every chapter except this one is switched off. Chapters stay in memory since GAMEPLAY-QUALITY-03, so that the
        /// player can walk back; before that they were unloaded and the scene count was 1.
        /// </summary>
        private static bool OnlyAwake(string chapter) =>
            ChapterScene.Loaded.Count(c => c.IsAwake) == 1 && ChapterScene.Find(chapter) is { IsAwake: true };

        private const int WorldMask = ~((1 << 2) | (1 << 6) | (1 << 9));

        private float MeasureLuminance(Camera cam)
        {
            const int w = 96, h = 54;
            if (!watchTarget)
            {
                watchTarget = new RenderTexture(w, h, 24);
                watchPixels = new Texture2D(w, h, TextureFormat.RGB24, false);
            }
            RenderTexture before = cam.targetTexture, active = RenderTexture.active;
            cam.targetTexture = watchTarget;
            cam.Render();
            cam.targetTexture = before;
            RenderTexture.active = watchTarget;
            watchPixels.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = active;
            float sum = 0f;
            Color32[] pixels = watchPixels.GetPixels32();
            foreach (Color32 p in pixels) sum += 0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b;
            return sum / pixels.Length / 255f;
        }

        private void SavePassageImage(string name)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tlsNoPictures") >= 0) return;
            Camera cam = Camera.main;
            if (passageImages == null || !cam) return;
            var target = RenderTexture.GetTemporary(960, 540, 24);
            RenderTexture before = cam.targetTexture, active = RenderTexture.active;
            cam.targetTexture = target;
            cam.Render();
            cam.targetTexture = before;
            RenderTexture.active = target;
            var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            File.WriteAllBytes($"{passageImages}-{name}.png", image.EncodeToPNG());
            Destroy(image);
        }

        private void CheckPassage(string from, string to)
        {
            PassageWatch w = watch;
            watch = null;
            if (w == null || w.From != from || w.To != to || w.CommitFrame < 0 || w.GoneFrame < 0 || w.SystemsAfter == null)
            {
                report.Fail("passage measured", w == null ? "no door opened"
                    : $"{w.From} -> {w.To}, frames {w.Frames.Count}, commit {w.CommitFrame}, gone {w.GoneFrame}");
                return;
            }
            PassageFrame first = w.Frames[0], commit = w.Frames[w.CommitFrame], last = w.Frames[^1];
            report.Info($"passage {from} -> {to}: {w.Frames.Count} frames, both chapters awake for {w.GoneFrame} frames, " +
                        $"systems moved at frame {w.CommitFrame}, {commit.Depth:F1} m past the door");
            report.Check(w.Preloaded, "next chapter stands behind the door before it opens", to);
            report.Check(w.SystemsBefore == w.SystemsAfter, "same player, camera, HUD, audio and session objects",
                $"{w.SystemsBefore} | {w.SystemsAfter}");
            report.Check(w.Frames.All(f => f.Curtain <= 0f), "no curtain on any frame", $"max {w.Frames.Max(f => f.Curtain):F2}");

            float worstStep = 0f, worstCamera = 0f, worstTurn = 0f, worstAsked = 0f, worstFov = 0f, longest = 0f;
            int worstCameraFrame = 0;
            float worstRaw = 0f, rawTurn = 0f;
            for (int i = 1; i < w.Frames.Count; i++)
            {
                PassageFrame a = w.Frames[i - 1], b = w.Frames[i];
                float walked = Mathf.Max(a.Speed, b.Speed) / CaptureFramerate;
                Vector3 moved = b.Player - a.Player;
                worstStep = Mathf.Max(worstStep, new Vector2(moved.x, moved.z).magnitude - walked);
                // The camera belongs to the player: a jump is what remains after the player's step and the player's own
                // turning of the view, which swings the camera around the head.
                Vector3 head = Vector3.up * 1.6f;
                Vector3 swung = head + b.View * Quaternion.Inverse(a.View) * (a.Camera - a.Player - head);
                float camera = (b.Camera - b.Player - swung).magnitude;
                float raw = (b.Camera - a.Camera - moved).magnitude;
                if (raw > worstRaw) { worstRaw = raw; rawTurn = Quaternion.Angle(a.View, b.View); }
                if (camera > worstCamera) { worstCamera = camera; worstCameraFrame = i; }
                // Where the bot itself turned to its next goal, only what goes beyond that turn is the game's doing.
                float turn = Quaternion.Angle(a.View, b.View), asked = Quaternion.Angle(a.Asked, b.Asked);
                worstAsked = Mathf.Max(worstAsked, asked);
                worstTurn = Mathf.Max(worstTurn, turn - asked);
                worstFov = Mathf.Max(worstFov, Mathf.Abs(a.Fov - b.Fov));
                longest = Mathf.Max(longest, b.RealMs);
            }
            report.Check(worstStep < 0.08f, "player is never moved by the transition", $"largest unexplained step {worstStep:F3} m");
            // Both are rules for somebody who walks. A jump leaves the floor, and under a lintel the camera has to give way.
            if (hopping) report.Info($"player jumps through the doorway: largest camera step beside the player {worstCamera:F2} m, {w.Frames.Count(f => !f.FloorBelow)} frames in the air");
            else report.Check(worstCamera < 0.35f, "camera never jumps",
                $"largest camera step beside the player {worstCamera:F2} m at frame {worstCameraFrame} (depth {w.Frames[worstCameraFrame].Depth:F1} m){(w.Frames[worstCameraFrame].EnemyAtLens ? ", an enemy stands at the lens" : "")}");
            report.Info($"largest camera movement including the player's own turning {worstRaw:F2} m while turning {rawTurn:F1} degrees");
            report.Check(worstTurn < 6f && worstFov < 2f, "view never turns or zooms by itself", $"turn {worstTurn:F1} deg, fov {worstFov:F1}, largest turn the bot asked for {worstAsked:F1} deg");
            if (!hopping) report.Check(w.Frames.All(f => f.FloorBelow), "floor under the player on every frame",
                $"{w.Frames.Count(f => !f.FloorBelow)} frames without floor");
            report.Check(w.Frames.All(f => f.EmptyRays == 0), "no empty world in the lower half of the view",
                $"{w.Frames.Count(f => f.EmptyRays > 0)} frames, worst {w.Frames.Max(f => f.EmptyRays)}/36 rays");
            report.Info($"longest real frame {longest:F0} ms (measured with rendering of the test pictures, not a performance result)");
            if (w.Frames.All(f => f.Luminance <= 0f))
                return;

            // Darkness must arrive like walking indoors does: gradually, and never below the darker of both ends.
            float floor = Mathf.Min(first.Luminance, last.Luminance), worstDrop = 0f;
            for (int i = 1; i < w.Frames.Count; i++)
                if (!w.Frames[i].EnemyAtLens && !w.Frames[i - 1].EnemyAtLens)
                    worstDrop = Mathf.Max(worstDrop, Mathf.Abs(w.Frames[i].Luminance - w.Frames[i - 1].Luminance));
            int covered = w.Frames.Count(f => f.EnemyAtLens);
            if (covered > 0) report.Info($"an enemy stood at the camera on {covered} of {w.Frames.Count} frames; brightness not judged there");
            report.Check(covered < w.Frames.Count / 2, "most frames judged for brightness", $"{w.Frames.Count - covered}/{w.Frames.Count}");
            float darkest = w.Frames.Where(f => !f.EnemyAtLens).Select(f => f.Luminance).DefaultIfEmpty(0f).Min();
            report.Check(darkest > floor * 0.4f && darkest > 0.005f && worstDrop < 0.12f, "no black or flashing frame",
                $"darkest {darkest:F3}, ends {first.Luminance:F3}/{last.Luminance:F3}, largest step {worstDrop:F3}");
            // From the evening street into the hospital: the eye gets its two to three seconds, and nothing jumps up.
            if (w.Frames[0].Scene == "ForgottenCity" && w.Frames[^1].Scene == "SilentHospital" && w.Frames[0].Depth < -6f && last.Luminance > first.Luminance)
            {
                float rise = last.Luminance - first.Luminance, sudden = 0f;
                int risen = w.Frames.FindIndex(f => f.Luminance > first.Luminance + rise * 0.1f), lit = w.Frames.FindIndex(f => f.Luminance > first.Luminance + rise * 0.9f);
                for (int i = CaptureFramerate / 2; i < w.Frames.Count; i++) sudden = Mathf.Max(sudden, w.Frames[i].Luminance - w.Frames[i - CaptureFramerate / 2].Luminance);
                float taken = (lit - risen) / (float)CaptureFramerate;
                report.Check(taken is > 1.8f and < 8f && sudden < 0.15f && last.Luminance < 0.4f, "the hospital brightens gradually and stays dim",
                    $"{taken:F2} s from a tenth to nine tenths, at most {sudden:F3} in half a second, inside {last.Luminance:F3}");
            }
            var log = new StringBuilder("frame;scene;scenes;depth;px;py;pz;cx;cy;cz;speed;fov;luminance;blend;curtain;grounded;empty;realMs\n");
            foreach (PassageFrame f in w.Frames)
                log.Append(FormattableString.Invariant($"{f.Frame};{f.Scene};{f.Scenes};{f.Depth:F2};{f.Player.x:F2};{f.Player.y:F2};{f.Player.z:F2};{f.Camera.x:F2};{f.Camera.y:F2};{f.Camera.z:F2};{f.Speed:F2};{f.Fov:F1};{f.Luminance:F3};{f.Blend:F2};{f.Curtain:F2};{f.Grounded};{f.EmptyRays};{f.RealMs:F0}\n"));
            if (passageLog != null)
                File.WriteAllText(passageLog, log.ToString());
        }

        private string passageLog;

        /// <summary>Completes every step before the exit through the rules, so only the walk itself is left.</summary>
        private void CompleteUntilExit(string label)
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Intervention(E2EEvidence.ApiProbe, $"{label}: complete the steps before the exit and stand in front of it");
            for (int i = 0; i < 60 && objectives.CurrentIndex < objectives.StepCount - 1; i++)
            {
                var step = objectives.Current.Value;
                if (step.Kind == ObjectiveSequence.Kind.CollectItem)
                {
                    if (step.Id == Inventory.WeaponItemId) bot.Inventory.TryAddWeapon(0);
                    else if (step.Id == Inventory.AxeItemId) bot.Inventory.TryAddAxe();
                    else bot.Inventory.TryAddQuestItem(step.Id);
                }
                else
                    objectives.Report(step.Id);
            }
            report.Check(objectives.CurrentIndex == objectives.StepCount - 1, "only the exit step is left",
                $"{objectives.CurrentIndex + 1}/{objectives.StepCount}");
        }

        private static ChapterExit ActiveExit() =>
            FindObjectsByType<ChapterExit>(FindObjectsSortMode.None).First(e => e.gameObject.scene == SceneManager.GetActiveScene());

        /// <summary>Stands the player in front of the closed door, off centre and looking slightly aside.</summary>
        private void StandBefore(ChapterExit exit, float distance)
        {
            Vector3 right = Vector3.Cross(Vector3.up, exit.PassageForward);
            bot.Motor.Teleport(exit.PassageOrigin - exit.PassageForward * distance + right * 0.3f, exit.PassageYaw);
            bot.Look(exit.PassageYaw + 4f, 6f);
        }

        // The fade-in of the full load that set this test up, and the camera's first settling after the teleport, are not
        // part of the walk. The door is still closed here.
        private IEnumerator SettleView()
        {
            yield return WaitReal(() => ScreenFader.Alpha <= 0f, 10f);
            yield return WaitFrames(40);
            report.Check(ScreenFader.Alpha <= 0f && !ChapterStreamer.IsStreaming, "door closed and picture clear before the walk",
                $"curtain={ScreenFader.Alpha:F2} streaming={ChapterStreamer.IsStreaming}");
        }

        /// <summary>
        /// Walks on through the exit door with held forward input until the next chapter has taken over and the old
        /// one is gone. The player steers toward the middle of the way ahead like anyone would.
        /// </summary>
        private IEnumerator WalkThrough(ChapterExit exit, bool sprint = false)
        {
            int before = sceneLoads;
            Vector3 origin = exit.PassageOrigin, forward = exit.PassageForward;
            float yaw = exit.PassageYaw;
            string next = exit.NextScene;
            bot.Motor.ScriptedMove = Vector2.up;
            bot.Motor.ScriptedSprint = sprint;
            bool[] saved = new bool[5];
            // The load runs on wall time while the test clock runs faster, so waiting at the closed door is allowed.
            float deadline = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < deadline && bot.Alive)
            {
                float depth = Vector3.Dot(bot.Position - origin, forward);
                void Picture(int index, string name, bool now)
                {
                    if (saved[index] || !now) return;
                    saved[index] = true;
                    SavePassageImage(name);
                }
                Picture(0, "1-door-opening", ChapterStreamer.IsStreaming && exit && exit.Door && exit.Door.IsOpen);
                Picture(1, "2-in-the-doorway", depth > 0f);
                Picture(2, "3-inside-door-still-open", depth > 1.8f);
                Picture(3, "4-chapter-changed", sceneLoads != before);
                // Look where a person would: at the middle of the way a little further on, turning at a hand's pace.
                Vector3 goal = origin + forward * (depth + 2.5f) - bot.Position;
                bot.Look(Mathf.MoveTowardsAngle(bot.Camera.Yaw, Mathf.Atan2(goal.x, goal.z) * Mathf.Rad2Deg,
                    200f * Time.deltaTime), Mathf.MoveTowards(bot.Camera.Pitch, 6f, 60f * Time.deltaTime));
                float ahead = sceneLoads != before ? 4.5f : 6f;
                bot.Motor.ScriptedMove = depth < ahead ? Vector2.up : Vector2.zero;
                if (sceneLoads != before && !ChapterStreamer.IsStreaming)
                    break;
                yield return null;
            }
            bot.Stop();
            for (int i = 0; i < 120 && ChapterGradeFade.Progress < 1f; i++)
                yield return null;
            SavePassageImage("5-after");
            if (passageImages != null)
            {
                bot.Look(yaw + 180f, 4f);
                yield return WaitFrames(20);
                SavePassageImage("6-looking-back");
                bot.Look(yaw, 6f);
                yield return WaitFrames(5);
            }
            if (sceneLoads == before)
                report.Fail("doorway walked through", $"toward {next}: player at {bot.Position}, ready={ChapterStreamer.IsPreloadReady}, " +
                                                      $"open={ChapterStreamer.IsStreaming}, reached={exit && exit.Reached}");
        }

        private IEnumerator PassagesScenario()
        {
            report.Info("=== scenario passages: every chapter doorway walked, sprinted and crouched through");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "E2E"));
            Directory.CreateDirectory(folder);
            foreach (string mode in new[] { "walk", "sprint", "crouch", "slant-left", "slant-right" })
                foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" })
                {
                    ChapterCarryOver.Clear();
                    yield return LoadScene(chapter);
                    if (!bot.Bind())
                    {
                        Abort("player present", "no complete player in " + chapter);
                        yield break;
                    }
                    bot.CombatEnabled = false;
                    ChapterExit exit = ActiveExit();
                    CompleteUntilExit($"{chapter} {mode}");
                    ChapterStreamer.Preload(exit.NextScene);
                    yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                    StandBefore(exit, chapter == "ForgottenCity" ? 9f : chapter == "SilentHospital" ? 6.5f : 5.9f);
                    if (mode.StartsWith("slant", StringComparison.Ordinal)) StandAside(exit, mode == "slant-left" ? -1f : 1f);
                    yield return SettleView();
                    bot.Inventory.RestoreState(17, 5, 2, 1, true, bot.Inventory.QuestItems.ToArray());
                    if (mode == "crouch") yield return input.Tap(UnityEngine.InputSystem.Key.C);
                    passageImages = Path.Combine(folder, $"passage-{chapter}-{mode}");
                    passageLog = passageImages + "-frames.csv";
                    SavePassageImage("0-before");
                    yield return WalkThrough(exit, mode == "sprint");
                    string next = SceneManager.GetActiveScene().name;
                    if (next != chapter)
                    {
                        report.Check(bot.Motor.IsCrouching == (mode == "crouch"), "stance kept through the doorway", mode);
                        ChapterCarryOver.TryGet(next, out PlayerSnapshot stored);
                        report.Check(stored != null && bot.Inventory.Ammo == 17 && stored.Ammo == 17,
                            "state carried through the doorway", $"stored {E2EPlayerBot.Describe(stored)}");
                        yield return SeamlessChecks(chapter, next);
                        yield return TurnBackAtTheDoor(mode);
                    }
                    passageImages = passageLog = null;
                }
            yield return DeathInTheDoorway();
        }

        /// <summary>Moves the start to one side of the way and turns the view across it, as when coming round a corner.</summary>
        private void StandAside(ChapterExit exit, float side)
        {
            Vector3 right = Vector3.Cross(Vector3.up, exit.PassageForward);
            Vector3 at = bot.Position;
            float free = 1.3f;
            if (Physics.SphereCast(at + Vector3.up, 0.4f, right * side, out RaycastHit wall, 1.3f, WorldMask, QueryTriggerInteraction.Ignore))
                free = Mathf.Max(0f, wall.distance - 0.1f);
            bot.Motor.Teleport(at + right * (side * free) + Vector3.up * 0.02f, exit.PassageYaw - side * 35f);
            bot.Look(exit.PassageYaw - side * 35f, 10f);
            report.Info($"slanted start {side * free:F1} m beside the way, view turned {-side * 35f:F0} degrees");
        }

        // Until GAMEPLAY-QUALITY-03 the closed door was the end of the old chapter and this step proved that nobody could
        // push through it. The way back is a requirement now, so it proves the opposite: the door is shut behind the
        // player, opens when they turn round and walk up to it, and leads back and on again without a cut.
        private IEnumerator TurnBackAtTheDoor(string mode)
        {
            if (mode != "walk") yield break;
            string later = ChapterStreamer.Current;
            ChapterScene chapter = ChapterScene.Find(later);
            var door = chapter ? chapter.Entrance : null;
            if (!door)
            {
                report.Fail("chapter has its own door", SceneManager.GetActiveScene().name);
                yield break;
            }
            report.Check(door.IsClosed, "door is shut behind the player", $"{Vector3.Distance(bot.Position, door.transform.position):F1} m away");
            string images = passageImages, log = passageLog;
            passageImages = images + "-back";
            passageLog = passageImages + "-frames.csv";
            // The bot does not fight here and stands still while frames are saved. Enemies keep attacking; it only starts
            // the way back with full health, so that the door is measured and not how long it survives.
            report.Intervention(E2EEvidence.ApiProbe, $"health filled before the way back, was {bot.Health.Current}");
            bot.Health.RestoreCurrent(bot.Health.Maximum);
            yield return WalkKnownDoor(false);
            passageImages = images + "-again";
            passageLog = passageImages + "-frames.csv";
            yield return WalkKnownDoor(true);
            passageImages = images;
            passageLog = log;
            report.Check(ChapterStreamer.Current == later && ChapterStreamer.Frontier == later, "back in the later chapter", ChapterStreamer.Current);
        }

        // A hit that lands in the open doorway must end the chapter here, and a restart must still work with the next
        // chapter standing behind the door.
        private IEnumerator DeathInTheDoorway()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("SilentHospital");
            if (!bot.Bind())
            {
                Abort("player present", "no complete player in SilentHospital");
                yield break;
            }
            bot.CombatEnabled = false;
            ChapterExit exit = ActiveExit();
            var session = FindFirstObjectByType<GameSession>();
            CompleteUntilExit("SilentHospital death");
            ChapterStreamer.Preload(exit.NextScene);
            yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
            int before = sceneLoads;
            StandBefore(exit, 6.5f);
            yield return SettleView();
            StandBefore(exit, 3f);
            yield return WaitReal(() => ChapterStreamer.IsStreaming, 5f);
            bot.Motor.ScriptedMove = Vector2.up;
            for (int i = 0; i < 200 && exit.Depth(bot.Position) < 0.5f; i++)
                yield return null;
            report.Intervention(E2EEvidence.ApiProbe, "take a lethal hit while standing in the open doorway");
            bool open = ChapterStreamer.IsStreaming;
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            bot.Stop();
            yield return WaitFrames(45);
            report.Check(open && sceneLoads == before && session && session.State == GameState.Lost &&
                         SceneManager.GetActiveScene().name == "SilentHospital" && ScreenFader.Alpha < 0.01f,
                "death in the doorway stays in the chapter",
                $"state={(session ? session.State.ToString() : "none")} scene={SceneManager.GetActiveScene().name} curtain={ScreenFader.Alpha:F2}");
            watch = null;
            session.Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(5);
            session = FindFirstObjectByType<GameSession>();
            report.Check(bot.Bind() && session && session.IsPlaying && bot.Alive && SceneManager.sceneCount == 1 &&
                         SceneManager.GetActiveScene().name == "SilentHospital" && ChapterStreamer.PreloadingScene == null &&
                         !ChapterStreamer.IsStreaming && FindObjectsByType<ChapterGradeFade>(FindObjectsSortMode.None).Length == 0,
                "restart after a death in the doorway", $"scenes={SceneManager.sceneCount} hp={bot.Health.Current}");
        }
    }
}
#endif
