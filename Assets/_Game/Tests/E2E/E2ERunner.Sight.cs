#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// What a player must be able to see, and what must never appear or disappear in front of them. Found in the hands-on
    /// test of 26 December: Morgan vanished under the crosshair, the roof floor lay over the last stairs, the stairhouse went
    /// away near its door, and the pistol lay inside a closed carton. All judged from pictures of the running game: the same
    /// view is drawn twice and the pixels are counted.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private const int EyeWidth = 640, EyeHeight = 360;
        private Camera eye;
        private Texture2D eyeCopy;

        /// <summary>A picture of the world from this pose, without interface and film look.</summary>
        private Color32[] Draw(Vector3 from, Quaternion look, float lens = 55f, string save = null, bool nobody = false)
        {
            if (!eye)
            {
                eye = new GameObject("Test eye").AddComponent<Camera>();
                eye.enabled = false;
                eye.nearClipPlane = 0.1f;
                eye.farClipPlane = 1000f;
                eye.targetTexture = new RenderTexture(EyeWidth, EyeHeight, 24);
                eye.GetUniversalAdditionalCameraData().renderPostProcessing = false;
                eyeCopy = new Texture2D(EyeWidth, EyeHeight, TextureFormat.RGBA32, false);
            }
            Camera main = Camera.main;
            Renderer[] people = nobody ? FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None).Where(p => !p.forceRenderingOff).Cast<Renderer>().Concat(bot.Motor.GetComponentsInChildren<Renderer>().Where(p => !p.forceRenderingOff)).Distinct().ToArray() : System.Array.Empty<Renderer>();
            foreach (Renderer p in people) p.forceRenderingOff = true;
            if (main) { eye.cullingMask = main.cullingMask; eye.clearFlags = main.clearFlags; eye.backgroundColor = main.backgroundColor; }
            eye.fieldOfView = lens;
            eye.transform.SetPositionAndRotation(from, look);
            eye.Render();
            foreach (Renderer p in people) p.forceRenderingOff = false;
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = eye.targetTexture;
            eyeCopy.ReadPixels(new Rect(0, 0, EyeWidth, EyeHeight), 0, 0);
            RenderTexture.active = before;
            if (save != null)
            {
                eyeCopy.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(PictureFolder, save + ".png"), eyeCopy.EncodeToPNG());
            }
            return eyeCopy.GetPixels32();
        }

        private static bool Far(Color32 a, Color32 b, int tolerance) =>
            Mathf.Abs(a.r - b.r) > tolerance || Mathf.Abs(a.g - b.g) > tolerance || Mathf.Abs(a.b - b.b) > tolerance;

        private static int Different(Color32[] a, Color32[] b, int tolerance = 14)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++)
                if (Far(a[i], b[i], tolerance)) n++;
            return n;
        }

        private Material marker;

        /// <summary>Paints these parts in one glaring colour that nothing else has, so that they can be counted in a picture.</summary>
        private System.Action Mark(IEnumerable<Renderer> parts)
        {
            if (!marker)
            {
                marker = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                marker.SetColor("_BaseColor", new Color(1f, 0f, 1f, 1f));
            }
            var before = new List<(Renderer part, Material[] own)>();
            foreach (Renderer r in parts)
            {
                if (!r || r is not (MeshRenderer or SkinnedMeshRenderer) || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                Material[] own = r.sharedMaterials;
                before.Add((r, own));
                r.sharedMaterials = own.Select(_ => marker).ToArray();
            }
            return () => { foreach ((Renderer part, Material[] own) in before) if (part) part.sharedMaterials = own; };
        }

        private int Marked(Vector3 from, Quaternion look, float lens = 55f, string save = null)
        {
            int n = 0;
            foreach (Color32 c in Draw(from, look, lens, save)) if (c.r > 140 && c.b > 140 && c.g < 90) n++;
            return n;
        }

        /// <summary>Pixels of these parts in the picture: what is really to be seen of them past everything in front.</summary>
        private int Pixels(IEnumerable<Renderer> parts, Vector3 from, Quaternion look, float lens = 55f, string save = null)
        {
            System.Action undo = Mark(parts);
            int n = Marked(from, look, lens, save);
            undo();
            return n;
        }

        /// <summary>Which of these parts make the difference in this picture, by name.</summary>
        private string Culprits(IEnumerable<Renderer> parts, Vector3 from, Quaternion look, float lens)
        {
            Draw(from, look, lens);
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(eye);
            var count = new Dictionary<string, int>();
            int all = Marked(from, look, lens);
            foreach (Renderer r in parts.Where(r => r && r.enabled && !r.forceRenderingOff && GeometryUtility.TestPlanesAABB(planes, r.bounds)).ToArray())
            {
                r.forceRenderingOff = true;
                int n = all - Marked(from, look, lens);
                r.forceRenderingOff = false;
                if (n > 40) count[PathOf(r)] = count.GetValueOrDefault(PathOf(r)) + n;
            }
            if (count.Count == 0)
            {
                // Several parts one behind the other: taken away one after another until nothing is left.
                var gone = new List<Renderer>();
                string layers = "";
                for (int now = all; gone.Count < 400 && now > 40;)
                {
                    Renderer next = parts.FirstOrDefault(r => r && r.enabled && !r.forceRenderingOff && GeometryUtility.TestPlanesAABB(planes, r.bounds));
                    if (!next) break;
                    next.forceRenderingOff = true;
                    gone.Add(next);
                    int left = Marked(from, look, lens);
                    if (now - left > 40) layers += $" {PathOf(next)} {now - left} px at {next.bounds.min:F2}..{next.bounds.max:F2},";
                    now = left;
                }
                foreach (Renderer r in gone) r.forceRenderingOff = false;
                if (layers.Length > 0) return "one behind the other:" + layers;
            }
            return count.Count == 0 ? "no single part (light or shadow)" : string.Join(", ", count.OrderByDescending(c => c.Value).Take(5).Select(c => $"{c.Key} {c.Value} px"));
        }

        /// <summary>Every lamp that shines now and the light of the world around, by name.</summary>
        private Dictionary<string, string> Lamps()
        {
            var found = new Dictionary<string, string>
            {
                ["world ambient"] = $"{RenderSettings.ambientMode} {RenderSettings.ambientIntensity:F2} {RenderSettings.ambientLight}",
                ["world reflections"] = $"{RenderSettings.reflectionIntensity:F2}",
                ["world fog"] = $"{RenderSettings.fog} {RenderSettings.fogDensity:F4} {RenderSettings.fogColor}",
                ["world sun"] = RenderSettings.sun ? $"{RenderSettings.sun.gameObject.scene.name}/{RenderSettings.sun.name}" : "none"
            };
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled))
            {
                string name = l.gameObject.scene.name + PathOf(l.transform);
                while (found.ContainsKey(name)) name += "'";
                found[name] = $"{l.type} {l.intensity:F2} {l.shadows}";
            }
            return found;
        }

        /// <summary>Places the player can walk to around a door, on this side of it.</summary>
        private List<Vector3> PlacesNear(Vector3 door, Vector3 inward, float range, float longestWay, float apart, int most)
        {
            Vector3 front = door + inward * 1.6f;
            var found = new List<Vector3>();
            if (!NavMesh.SamplePosition(front, out NavMeshHit from, 2f, NavMesh.AllAreas)) return found;
            var path = new NavMeshPath();
            for (float x = -range; x <= range; x += 0.8f) for (float z = -range; z <= range; z += 0.8f) for (float y = -13f; y <= 13f; y += 1.3f)
            {
                Vector3 raw = front + new Vector3(x, y, z);
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, 0.6f, NavMesh.AllAreas) || found.Any(f => Vector3.Distance(f, hit.position) < apart)) continue;
                // behind the door it is the other chapter's ground, even where this mesh goes on
                if (Vector3.Dot(hit.position - door, inward) < 0.7f && Mathf.Abs(hit.position.y - door.y) < 2.6f) continue;
                if (!NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete || E2EPlayerBot.PathLength(path) > longestWay) continue;
                // The mesh also lies on tops of walls and canopies. Nobody gets there: the way to it leads through something solid.
                // In short pieces that follow the floor, or a flight of stairs would cut the line between two corners.
                Vector3[] way = path.corners;
                bool blocked = false;
                for (int i = 1; i < way.Length && !blocked; i++)
                {
                    Vector3 last = way[i - 1];
                    for (float done = 0.4f, length = Vector3.Distance(way[i - 1], way[i]); done < length + 0.4f && !blocked; done += 0.4f)
                    {
                        Vector3 next = Vector3.Lerp(way[i - 1], way[i], done / length);
                        if (NavMesh.SamplePosition(next, out NavMeshHit floor, 1.2f, NavMesh.AllAreas)) next = floor.position;
                        blocked = Physics.Linecast(last + Vector3.up * 1.5f, next + Vector3.up * 1.5f, CompanionFloor, QueryTriggerInteraction.Ignore); // above a railing
                        last = next;
                    }
                }
                if (blocked) continue;
                found.Add(hit.position);
            }
            return found.OrderBy(f => Vector3.Distance(f, front)).Take(most).ToList();
        }

        // ================================================================ Morgan

        /// <summary>
        /// "sight-morgan": she may not vanish because the crosshair is on her or the camera turns. She may only step aside for a
        /// lens that is really inside her body. Every frame counts.
        /// </summary>
        private sealed class SightLog
        {
            public int Frames, InPicture, Missing, UnderCross, MissingUnderCross, InBody;
            public float LongestMissing, Nearest = 99f;
            private float missing;
            public readonly List<string> Notes = new();
            public string Text => $"{Frames} frames, in the picture {InPicture}, not drawn {Missing} (longest {LongestMissing:F2} s); crosshair on her {UnderCross}, not drawn then {MissingUnderCross}; lens inside her body {InBody}; nearest lens {Nearest:F2} m{(Notes.Count > 0 ? ": " + string.Join("; ", Notes) : "")}";

            /// <summary>Metres between the lens and the line from her shins to her head.</summary>
            public static float LensGap(CompanionController her, Vector3 lens)
            {
                Vector3 feet = her.transform.position; float top = her.IsCrouching ? 1.05f : 1.6f;
                float y = Mathf.Clamp(lens.y, feet.y + 0.2f, feet.y + top);
                return Vector3.Distance(lens, new Vector3(feet.x, y, feet.z));
            }

            public void Add(CompanionController her, Camera lens, string what)
            {
                if (!her || !lens || Time.deltaTime <= 0f || !her.transform.Find("Visual").gameObject.activeSelf) return;
                Frames++;
                float gap = LensGap(her, lens.transform.position); Nearest = Mathf.Min(Nearest, gap);
                if (gap < 0.45f) { InBody++; missing = 0f; return; }
                bool inside = false;
                foreach (float h in new[] { 0.3f, 0.9f, 1.5f })
                {
                    Vector3 at = lens.WorldToViewportPoint(her.transform.position + Vector3.up * h);
                    inside |= at.z > 0.2f && at.x is > 0f and < 1f && at.y is > 0f and < 1f;
                }
                if (!inside) { missing = 0f; return; }
                InPicture++;
                Vector3 to = her.transform.position + Vector3.up * 1f - lens.transform.position;
                Vector3 off = to - lens.transform.forward * Vector3.Dot(to, lens.transform.forward); off.y -= Mathf.Clamp(off.y, -0.6f, 0.6f);
                bool cross = off.magnitude < 0.25f; if (cross) UnderCross++;
                bool drawn = her.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
                if (drawn) { missing = 0f; return; }
                Missing++; if (cross) MissingUnderCross++; missing += Time.deltaTime; LongestMissing = Mathf.Max(LongestMissing, missing);
                if (Notes.Count < 5 && Missing % 12 == 1) Notes.Add($"{what}: lens {gap:F2} m from her, {off.magnitude:F2} m off the crosshair");
            }
        }

        private IEnumerator SightMorgan()
        {
            report.Info("=== scenario sight-morgan: is she drawn whenever she is in the picture?");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" })
            {
                yield return CompanionStart(chapter);
                if (aborted || !Her) yield break;
                NobodyElse();
                Carry(true, true, WeaponSlot.Pistol);
                var places = new List<(string name, Vector3 at)> { ("start", bot.Position) };
                if (SlopeForPlayer(out Vector3 low, out Vector3 high, out _)) { places.Add(("foot of the stairs", low)); places.Add(("top of the stairs", high)); }
                // the narrowest place nearby: the one with the least room to both sides
                Vector3 tight = NavTriangles().Select(t => t.centre).Where(c => Vector3.Distance(c, bot.Position) < 30f && Walkable(c)).OrderBy(Room).FirstOrDefault();
                if (tight != default) places.Add(("narrow place", tight));
                foreach ((string place, Vector3 at) in places)
                {
                    if (place != "start")
                    {
                        report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: player and Morgan put to {place}");
                        bot.Motor.Teleport(at + Vector3.up * 0.05f, bot.Camera.Yaw); yield return WaitFrames(3);
                        if (HerGap > 5f && NavMesh.SamplePosition(at + Quaternion.Euler(0f, bot.Camera.Yaw, 0f) * Vector3.back * 1.4f, out NavMeshHit beside, 1.5f, NavMesh.AllAreas)) { Her.transform.position = beside.position; Her.ResumeFollow(); }
                        yield return WaitSeconds(1.5f);
                    }
                    int aimedAt = 0;
                    foreach (string mode in new[] { "standing", "aiming", "crouching" })
                    {
                        if (mode == "crouching") yield return input.Tap(Key.C);
                        if (mode == "aiming") input.HoldAim(true);
                        yield return WaitSeconds(0.5f);
                        var log = new SightLog(); string label = $"{chapter}, {place}, {mode}";
                        // the crosshair goes to her and stays on her
                        for (float t = 0f; t < 3f; t += Time.deltaTime) { bot.AimAt(Her.transform.position + Vector3.up * (mode == "crouching" ? 0.8f : 1.2f)); yield return new WaitForEndOfFrame(); log.Add(Her, Camera.main, "aimed at"); }
                        // the camera goes once round
                        float yaw = bot.Camera.Yaw;
                        for (float t = 0f; t < 5f; t += Time.deltaTime) { bot.Look(yaw + 72f * t, 4f + 10f * Mathf.Sin(t * 1.7f)); yield return new WaitForEndOfFrame(); log.Add(Her, Camera.main, $"turning at {72f * t:F0} deg"); }
                        // she stands between the camera and the player, right in the line of the view
                        foreach (float back in new[] { 0.7f, 1.2f, 1.8f })
                        {
                            Vector3 behind = bot.Position - Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized * back;
                            if (!NavMesh.SamplePosition(behind, out NavMeshHit hit, 0.5f, NavMesh.AllAreas)) continue;
                            Her.transform.position = hit.position;
                            for (float t = 0f; t < 0.8f; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); log.Add(Her, Camera.main, $"{back:F1} m behind the player"); if (t < Time.deltaTime * 1.5f && back == 1.2f && mode == "standing") yield return Picture($"sight-morgan-{chapter}-{place.Replace(' ', '-')}"); }
                        }
                        report.Check(log.InPicture > 100 && log.Missing == 0, $"{label}: she is drawn in every frame she is in", log.Text, E2EEvidence.ApiProbe);
                        aimedAt += log.UnderCross;
                        if (mode == "aiming") input.HoldAim(false);
                        if (mode == "crouching") yield return input.Tap(Key.C);
                    }
                    report.Check(aimedAt > 100, $"{chapter}, {place}: the crosshair really was on her", $"{aimedAt} frames", E2EEvidence.ApiProbe);
                }
            }
        }

        private static float Room(Vector3 at)
        {
            float least = 99f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 way = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward; float Free(Vector3 w) => Physics.Raycast(at + Vector3.up, w, out RaycastHit h, 6f, CompanionFloor, QueryTriggerInteraction.Ignore) ? h.distance : 6f;
                float a = Free(way), b = Free(-way);
                if (Mathf.Min(a, b) > 0.35f) least = Mathf.Min(least, a + b);
            }
            return least < 1.3f ? 99f : least;
        }

        // ================================================================ two chapters behind one door

        /// <summary>
        /// "sight-doors": the next chapter stands complete behind its closed door. On this side nothing of it may be seen,
        /// wherever the player stands and looks.
        /// </summary>
        private IEnumerator SightDoors()
        {
            report.Info("=== scenario sight-doors: nothing of the next chapter is to be seen while its door is closed");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                yield return WaitForTitle();
                NobodyElse();
                ChapterExit exit = ActiveExit(); string next = exit.NextScene;
                StandBefore(exit, 2.2f);
                ChapterStreamer.Preload(next);
                yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 40f);
                report.Check(ChapterStreamer.IsPreloadReady && !ChapterStreamer.IsStreaming, $"{chapter}: {next} stands ready behind the closed door", "", E2EEvidence.ApiProbe);
                List<Vector3> places = PlacesNear(exit.PassageOrigin, -exit.PassageForward, 13f, 34f, 1.7f, chapter == "Awakening" ? 46 : 26);
                if (chapter == "Awakening")
                    foreach ((string name, Vector3 at, float yaw, float pitch) in new[] { ("foot", new Vector3(20f, 8.05f, 44.4f), 0f, 0f), ("few-steps", new Vector3(20f, 9.6f, 49f), 0f, 8f), ("half-way", new Vector3(20f, 10.6f, 51.2f), 0f, 12f), ("turned-back", new Vector3(20f, 10.6f, 51.2f), 180f, 14f), ("landing", new Vector3(20f, 12.05f, 56f), 180f, 18f) })
                    {
                        bot.Motor.Teleport(at, yaw); bot.Look(yaw, pitch);
                        yield return WaitFrames(30);
                        yield return Picture($"sight-stairs-{name}");
                    }
                // The last flight up to the roof, step by step: this is where the player saw the wrong floor.
                if (chapter == "Awakening")
                    for (float z = 43.5f; z <= 57f; z += 1.1f)
                        if (NavMesh.SamplePosition(new Vector3(20f, Mathf.Lerp(8f, 12f, Mathf.InverseLerp(44.4f, 55f, z)), z), out NavMeshHit step, 0.8f, NavMesh.AllAreas) && places.All(p => Vector3.Distance(p, step.position) > 0.6f))
                            places.Add(step.position);
                int views = 0, spoiled = 0, worst = 0; string where = ""; (Vector3 eye, Quaternion look) pose = default; (Vector3 eye, Quaternion look, Vector3 at) common = default;
                Renderer[] theirs = UnityEngine.SceneManagement.SceneManager.GetSceneByName(next).GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>()).Where(r => !r.GetComponentInParent<PassageDoor>()).ToArray(); // its own leaf in the shared doorway is part of the doorway
                System.Action unmark = Mark(theirs);
                foreach (Vector3 at in places)
                {
                    bot.Motor.Teleport(at + Vector3.up * 0.05f, bot.Camera.Yaw);
                    yield return WaitFrames(6);
                    for (int turn = 0; turn < 8; turn++)
                    {
                        bot.Look(turn * 45f, turn % 2 == 0 ? 6f : 22f);
                        yield return WaitFrames(5);
                        yield return new WaitForEndOfFrame();
                        Transform view = Camera.main.transform; views++;
                        Draw(view.position, view.rotation, Camera.main.fieldOfView); // the first picture after a jump still uses the detail levels of the last one
                        int seen = Marked(view.position, view.rotation, Camera.main.fieldOfView);
                        if (seen > EyeWidth * EyeHeight / 400 && spoiled++ % 9 == 0)
                        {
                            common = (view.position, view.rotation, bot.Position);
                            Draw(view.position, view.rotation, Camera.main.fieldOfView, $"sight-doors-{chapter}-live-{spoiled}");
                            report.Info($"{chapter}: {seen} px from {bot.Position:F1}, looking {turn * 45f:F0} deg: {Culprits(theirs, view.position, view.rotation, Camera.main.fieldOfView)}");
                        }
                        if (seen <= worst) continue;
                        worst = seen; pose = (view.position, view.rotation); where = $"player {bot.Position:F1}, looking {turn * 45f:F0} deg, camera {view.position:F1}";
                    }
                }
                if (worst > 0)
                {
                    float lens = Camera.main.fieldOfView;
                    Draw(pose.eye, pose.look, lens, $"sight-doors-{chapter}-worst");
                    if (spoiled > 0) Draw(common.eye, common.look, lens, $"sight-doors-{chapter}-ordinary");
                    unmark();
                    Draw(pose.eye, pose.look, lens, $"sight-doors-{chapter}-worst-as-it-looks");
                    foreach (Renderer r in theirs) if (r) r.forceRenderingOff = true;
                    Draw(pose.eye, pose.look, lens, $"sight-doors-{chapter}-worst-without");
                    foreach (Renderer r in theirs) if (r) r.forceRenderingOff = false;
                    Mark(theirs);
                    if (spoiled > 0) report.Info($"{chapter}: in the worst view {Culprits(theirs, pose.eye, pose.look, lens)}");
                    if (spoiled > 0) report.Info($"{chapter}: in an ordinary view {Culprits(theirs, common.eye, common.look, lens)}; player {common.at:F1}");
                }
                report.Check(places.Count > 8 && spoiled == 0, $"{chapter}: nothing of {next} shows on this side of the closed door", $"{spoiled} of {views} views from {places.Count} places, worst {100f * worst / (EyeWidth * EyeHeight):F1} % of the picture{(where == "" ? "" : ": " + where)}", E2EEvidence.ApiProbe);
            }
        }

        /// <summary>
        /// "sight-swap": when a known neighbour wakes behind its closed door, or falls asleep again, nothing the player can see
        /// may change. The same views are drawn far from the door and close to it.
        /// </summary>
        private IEnumerator SightSwap()
        {
            report.Info("=== scenario sight-swap: a neighbour that wakes behind its closed door changes nothing in the picture");
            foreach (string chapter in new[] { "SilentHospital", "Awakening" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                yield return WaitForTitle();
                Shield(); NobodyElse();
                if (chapter == "Awakening") yield return GeneratorByHand();
                CompleteWithDevices(chapter); NobodyElse();
                yield return FirstWalk(chapter, chapter == "Awakening" ? 5.9f : 6.5f);
                if (aborted) yield break;
                NobodyElse();
                ChapterScene here = ChapterScene.Find(ChapterStreamer.Current), there = ChapterScene.Find(chapter);
                PassageDoor door = here.Entrance; Vector3 origin = door.transform.position, into = door.transform.forward;
                List<Vector3> places = PlacesNear(origin, into, 14f, 24f, 1.2f, 400).Where(p => Vector3.Distance(p, origin) > 1.4f && Mathf.Abs(p.y - origin.y) < 1f && Vector3.Dot(p - origin, into) > 0.7f).ToList();
                Vector3 far = places.Where(p => Vector3.Distance(p, origin) > 9f).OrderBy(p => Vector3.Distance(p, origin)).FirstOrDefault(), near = places.Where(p => Vector3.Distance(p, origin) is > 5f and < 6f).OrderBy(p => Mathf.Abs(Vector3.Distance(p, origin) - 5.6f)).FirstOrDefault();
                report.Check(far != default && near != default, $"{here.Name}: places far from the door and close to it", $"{far:F1}, {near:F1} of {places.Count}");
                if (far == default || near == default) continue;
                // views a player close to the door can have: the camera behind the shoulder, all around
                var views = new List<(Vector3 eye, Quaternion look)>();
                foreach (Vector3 at in places.Where(p => Vector3.Distance(p, origin) < 7.5f))
                    for (int turn = 0; turn < 8; turn++)
                    {
                        Quaternion look = Quaternion.Euler(8f, turn * 45f, 0f); Vector3 head = at + Vector3.up * 1.6f; float arm = Physics.SphereCast(head, 0.2f, look * Vector3.back, out RaycastHit h, 3.5f, CompanionFloor, QueryTriggerInteraction.Ignore) ? h.distance : 3.5f;
                        views.Add((head + look * Vector3.back * arm, look));
                    }
                IEnumerator Stand(Vector3 at, bool wantHidden)
                {
                    bot.Motor.Teleport(at + Vector3.up * 0.05f, bot.Camera.Yaw);
                    for (float t = 0f; t < 20f && !(here.SharedHidden == wantHidden && there.IsAwake == wantHidden && door.IsClosed); t += Time.deltaTime) yield return null;
                    yield return WaitSeconds(1.5f);
                }
                report.Intervention(E2EEvidence.ApiProbe, $"{here.Name}: player put far from the door and close to it, {views.Count} views drawn from fixed places");
                yield return Stand(far, false);
                bool alone = !there.IsAwake && !here.SharedHidden;
                Dictionary<string, string> lampsAlone = Lamps();
                var plain = views.Select(v => Draw(v.eye, v.look, nobody: true)).ToList();
                yield return WaitSeconds(1f);
                int still = 0; for (int i = 0; i < views.Count; i += 5) still = Mathf.Max(still, Different(plain[i], Draw(views[i].eye, views[i].look, nobody: true)));
                yield return Stand(near, here.SharesSpace);
                bool beside = there.IsAwake && door.IsClosed;
                int changed = 0, worst = 0, at2 = 0;
                for (int i = 0; i < views.Count; i++)
                {
                    int n = Different(plain[i], Draw(views[i].eye, views[i].look, nobody: true)); if (n > EyeWidth * EyeHeight / 100) changed++; if (n > worst) { worst = n; at2 = i; }
                    if (i % 40 == 39) yield return null;
                }
                Draw(views[at2].eye, views[at2].look, 55f, $"sight-swap-{here.Name}-close-to-the-door", true);
                Dictionary<string, string> lampsBeside = Lamps();
                string[] other = lampsAlone.Keys.Union(lampsBeside.Keys).Where(k => lampsAlone.GetValueOrDefault(k) != lampsBeside.GetValueOrDefault(k)).Where(k => k.StartsWith(here.Name) || k.StartsWith("world")).ToArray();
                report.Info($"{here.Name}: light of its own that differs beside {there.Name}: {(other.Length == 0 ? "none" : string.Join("; ", other.Take(12).Select(k => $"{k} {lampsAlone.GetValueOrDefault(k, "off")} -> {lampsBeside.GetValueOrDefault(k, "off")}")))}");
                foreach (Light lamp in FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled && l.gameObject.scene.name == there.Name))
                {
                    int with = Different(plain[at2], Draw(views[at2].eye, views[at2].look, nobody: true));
                    lamp.enabled = false;
                    int without = Different(plain[at2], Draw(views[at2].eye, views[at2].look, nobody: true));
                    lamp.enabled = true;
                    if (with - without > 400) report.Info($"{here.Name}: lamp of {there.Name} in the worst view: {PathOf(lamp.transform)} {lamp.type} intensity {lamp.intensity:F1} range {lamp.range:F0}, {with - without} px");
                }
                yield return Stand(far, false);
                Draw(views[at2].eye, views[at2].look, 55f, $"sight-swap-{here.Name}-far-from-it", true);
                report.Check(alone && beside, $"{here.Name}: {there.Name} asleep far from the door, awake behind the closed door close to it", $"{alone}, {beside}");
                report.Check(views.Count > 20 && changed == 0, $"{here.Name}: nothing appears or vanishes when {there.Name} wakes behind the closed door", $"{changed} of {views.Count} views change, worst {100f * worst / (EyeWidth * EyeHeight):F1} % of the picture from {views[at2].eye:F1}; the same view twice without a change {100f * still / (EyeWidth * EyeHeight):F2} %", E2EEvidence.ApiProbe);
                Unshield();
            }
        }

        // ================================================================ things to take

        /// <summary>
        /// "sight-loot": whatever the game offers to take can also be seen. For every pickup: stand where a player would, look at it,
        /// and count the pixels of its model in that view.
        /// </summary>
        private IEnumerator SightLoot()
        {
            report.Info("=== scenario sight-loot: everything that can be taken is to be seen");
            const int Least = 45;
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                yield return WaitForTitle();
                Shield(); NobodyElse();
                report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: player put in front of every pickup, storage opened through its own switch");
                foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None).OrderBy(p => p.name))
                {
                    OpenableContainer box = OpenableContainer.Of(pickup); Collider body = pickup.GetComponent<Collider>(); string label = $"{chapter}, {pickup.name}";
                    var stands = new List<Vector3>();
                    if (box) stands.Add(E2EPlayerBot.InFrontOf(box));
                    else
                        foreach (float r in new[] { 1.1f, 1.7f }) for (int i = 0; i < 8; i++) stands.Add(pickup.transform.position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * r);
                    int offered = 0, seen = 0, best = -1; Vector3 bestAt = default; float bestYaw = 0f, bestPitch = 0f;
                    foreach (Vector3 raw in stands)
                    {
                        // The floor in front of a counter lies well below the thing on it.
                        if (!NavMesh.SamplePosition(raw, out NavMeshHit ground, 1.3f, NavMesh.AllAreas) && !NavMesh.SamplePosition(raw + Vector3.down * 1.1f, out ground, 1.3f, NavMesh.AllAreas)) continue;
                        if (Vector3.ProjectOnPlane(ground.position - raw, Vector3.up).magnitude > (box ? 0.8f : 0.45f)) continue;
                        bot.Motor.Teleport(ground.position + Vector3.up * 0.05f, 0f);
                        yield return WaitFrames(3);
                        if (box && !box.IsOpen) { box.TryInteract(bot.Inventory); yield return WaitSeconds(1.2f); }
                        for (int i = 0; i < 9; i++) { bot.AimAt(body.bounds.center); yield return null; }
                        IInteractable target = bot.Interactor.GetTarget();
                        if (!(ReferenceEquals(target, pickup) || box && ReferenceEquals(target, box) && box.Prompt == pickup.Prompt)) continue;
                        offered++; Transform view = Camera.main.transform;
                        int pixels = Pixels(pickup.GetComponentsInChildren<Renderer>(), view.position, view.rotation, Camera.main.fieldOfView);
                        if (pixels >= Least) seen++;
                        if (pixels > best) { best = pixels; bestAt = bot.Position; bestYaw = bot.Camera.Yaw; bestPitch = bot.Camera.Pitch; }
                    }
                    report.Check(offered > 0 && seen * 10 >= offered * 7, $"{label}: seen from where it is offered", $"seen from {seen} of {offered} places, at best {best} pixels of {EyeWidth}x{EyeHeight}, lies at {pickup.transform.position:F2}{(box ? ", in " + PathOf(box) : "")}", E2EEvidence.ApiProbe);
                    if (best < 0) continue;
                    bot.Motor.Teleport(bestAt + Vector3.up * 0.02f, bestYaw); bot.Look(bestYaw, bestPitch);
                    yield return WaitFrames(12);
                    yield return Picture($"sight-loot-{chapter}-{pickup.name}");
                    if (seen * 10 < offered * 7) Pixels(pickup.GetComponentsInChildren<Renderer>(), Camera.main.transform.position, Camera.main.transform.rotation, Camera.main.fieldOfView, $"sight-loot-{chapter}-{pickup.name}-marked");
                }
                Unshield();
            }
        }
    }
}
#endif
