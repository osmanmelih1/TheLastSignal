#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TheLastSignal.Audio;
using TheLastSignal.Cinematics;
using TheLastSignal.Combat;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// The last four deliveries in the running game: the signs and borders of the city, the walk of the opening, Morgan's crouch
    /// and the player's run with the backpack. And the choice of the last exploration camera.
    /// </summary>
    public sealed partial class E2ERunner
    {
        // ================================================================ scenario "city-revision"

        private static readonly (string name, int parts)[] CityRoots =
        {
            ("C3_REV_Tabelalar", 15), ("C3_REV_Konut_Bati", 149), ("C3_REV_Konut_Kuzey", 130), ("C3_REV_Arka_Sokak", 120),
            ("C3_REV_Orman_KB", 155), ("C3_REV_Orman_Guney_Yol", 16), ("C3_REV_Orman_Dogu", 24), ("C3_REV_Otopark", 9)
        };

        // Written words that are gone, and where they stood. Four objects share one name, so the place decides.
        private static readonly (string text, Vector3 at)[] OldWords =
        {
            ("ELM ST", new(-69.5f, 6.6f, -28.9f)), ("<   ELM ST", new(-34.5f, 7.4f, -77.55f)), ("CENTRE    >", new(-20f, 7f, -77.655f)), ("STAFF ONLY", new(-31.25f, 7.35f, -51.15f)),
            ("YARD   ^", new(-20.55f, 6.9f, -156.4f)), ("GATE 2", new(9.9f, 6.38f, -180.85f)), ("NORTHLINE FREIGHT", new(-73.557f, 9.883f, -255.47f)), ("NORTHLINE   /   01", new(-35f, 7.55f, -128.635f)),
            ("C   CROUCH", new(-35f, 6.52f, -139.665f)), ("01   SECURITY   <", new(-34f, 6.7f, -106.455f)), ("SECURITY", new(-37.945f, 7f, -110.4f)), ("PERSONNEL", new(-42f, 6.4f, -117.655f)),
            ("DISPATCH  /  02", new(-32f, 8.5f, -94.655f)), ("AUTO SERVICE", new(33f, 8.8f, -76.655f)), ("PISTOL SIGNED OUT", new(-47.84f, 5.75f, -110.6f)), ("DOCK 4", new(-13.85f, 8.8f, -112.4f))
        };

        private IEnumerator CityRevisionScenario()
        {
            report.Info($"=== scenario city-revision at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = false;
            yield return WaitForTitle();
            Shield(); NobodyElse();
            Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var roots = new List<Transform>();
            foreach ((string name, int parts) in CityRoots)
            {
                Transform[] found = all.Where(t => t.name == name).ToArray();
                Transform root = found.Length == 1 ? found[0] : null;
                int groups = root ? root.GetComponentsInChildren<LODGroup>().Length : 0;
                Renderer[] drawn = root ? root.GetComponentsInChildren<Renderer>() : System.Array.Empty<Renderer>();
                report.Check(root && root.parent && root.parent.name == "ART Hayrunisa" && root.position.sqrMagnitude < 1e-6f && Quaternion.Angle(root.rotation, Quaternion.identity) < 0.01f && (root.lossyScale - Vector3.one).sqrMagnitude < 1e-6f,
                    $"{name}: stands once, at the origin of the world", $"{found.Length} times{(root ? $", parent {root.parent?.name}, at {root.position}" : "")}");
                if (!root) continue;
                roots.Add(root);
                string[] broken = drawn.Where(r => r.sharedMaterials.Any(m => !m || !m.shader || !m.shader.isSupported || m.shader.name.Contains("Error")) || r is MeshRenderer && (!r.TryGetComponent(out MeshFilter f) || !f.sharedMesh)).Select(r => r.name).Take(5).ToArray();
                report.Check(groups == parts && broken.Length == 0 && root.GetComponentsInChildren<Collider>(true).Length == 0 && root.GetComponentsInChildren<Light>(true).Length == 0,
                    $"{name}: every part is there with mesh and material, none of them solid", $"{groups} of {parts} parts, {drawn.Length} renderers, broken: {string.Join(", ", broken)}");
            }
            Text[] words = FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            static string Flat(string s) => string.Join(" ", s.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries));
            var left = new List<string>(); int off = 0;
            foreach ((string text, Vector3 at) in OldWords)
            {
                Text word = words.Where(w => Flat(w.text).StartsWith(Flat(text))).OrderBy(w => Vector3.Distance(w.transform.position, at)).FirstOrDefault();
                if (word && Vector3.Distance(word.transform.position, at) < 0.1f && !word.enabled && word.gameObject.activeInHierarchy) off++; else left.Add(text);
            }
            report.Check(off == OldWords.Length, "the old lettering is switched off, its objects are still there", $"{off} of {OldWords.Length}, not so: {string.Join(", ", left)}");
            Transform post = all.FirstOrDefault(t => t.name == "Sign post" && t.parent && t.parent.name == "Woodland approach");
            report.Check(post && post.TryGetComponent(out BoxCollider body) && body.enabled && !body.isTrigger, "the old post of the road sign still stops the player");

            // Whatever closes the view must not be walked through: either nobody gets there, or something solid stands in it.
            var path = new NavMeshPath(); Vector3 home = bot.Position; int open = 0, looked = 0, near = 0; var through = new List<string>();
            var body2 = bot.Player.GetComponent<CharacterController>(); float r = body2.radius, h = body2.height; int solid = 0; for (int i = 0; i < 32; i++) if (!Physics.GetIgnoreLayerCollision(bot.Player.gameObject.layer, i)) solid |= 1 << i;
            solid &= ~(1 << bot.Player.gameObject.layer); var walk = new List<(string name, Vector3 at, Vector3 way, float reach)>();
            foreach (Transform group in roots.Where(g => g.name != "C3_REV_Tabelalar").SelectMany(g => g.Cast<Transform>()).Where(g => g.name.StartsWith("Engel")))
                foreach (LODGroup part in group.GetComponentsInChildren<LODGroup>())
                {
                    Renderer skin = part.GetComponentInChildren<Renderer>(); if (!skin) continue;
                    looked++; Bounds b = skin.bounds; if (b.size.y < 0.5f) continue;
                    Vector3 middle = new(b.center.x, b.min.y + 0.2f, b.center.z), across = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
                    float half = Mathf.Min(b.extents.x, b.extents.z) + r + 0.25f; bool passes = false, there = false;
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Vector3 from = middle + across * (half * side);
                        if (!NavMesh.SamplePosition(from, out NavMeshHit at, 0.6f, NavMesh.AllAreas) || !NavMesh.CalculatePath(home, at.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                        // Behind an unseen wall of the world's edge nobody of flesh arrives, although the NavMesh goes on.
                        bool cut = false; for (int i = 1; i < path.corners.Length && !cut; i++) cut = Physics.Linecast(path.corners[i - 1] + Vector3.up, path.corners[i] + Vector3.up, solid & ~bot.Motor.GroundMask & ~(1 << 7), QueryTriggerInteraction.Ignore);
                        if (cut) continue;
                        there = true; Vector3 foot = at.position + Vector3.up * (r + 0.35f), crown = at.position + Vector3.up * (h - r), way = -across * side;
                        if (Physics.CapsuleCast(foot, crown, r * 0.95f, way, half * 2f, solid, QueryTriggerInteraction.Ignore)) continue;
                        passes = true; walk.Add(($"{Top(part.transform)}/{part.name}", at.position, way, half));
                    }
                    if (there) near++; if (!passes) continue;
                    open++; through.Add($"{Top(part.transform)}/{part.name} {b.center:F1}");
                }
            // The probe is geometry. What counts is where the player ends who walks at it for real, three places for each border.
            int gone = 0; var went = new List<string>();
            foreach (var w in walk.GroupBy(w => w.name[..w.name.IndexOf('/')]).SelectMany(g => g.Where((_, i) => i % Mathf.Max(1, g.Count() / 3) == 0).Take(3)))
            {
                float yaw = Mathf.Atan2(w.way.x, w.way.z) * Mathf.Rad2Deg;
                Put(w.at + Vector3.up * 0.05f, yaw); bot.Camera.SetLook(yaw, 4f); yield return WaitSeconds(0.3f);
                bot.Motor.ScriptedMove = Vector2.up; yield return WaitSeconds(1.6f); bot.Motor.ScriptedMove = null;
                float past = Vector3.Dot(bot.Position - w.at, w.way) - w.reach; if (past > 0f) gone++;
                went.Add($"{w.name} from {w.at:F1}: {(past > 0f ? "THROUGH, " : "stops, ")}{past:F2} m past the middle");
                if (past > 0f && gone % 2 == 1) yield return Picture($"city-through-{gone}");
            }
            report.Check(looked > 100 && gone == 0, "nobody walks through the new barriers", $"{went.Count} places walked at: {string.Join(" | ", went)}");
            report.Info($"layers that stop the player: {System.Convert.ToString(solid, 2)}, ground {System.Convert.ToString(bot.Motor.GroundMask.value, 2)}");
            static string Top(Transform t) { while (t.parent && !t.name.StartsWith("C3_REV_")) t = t.parent; return t.name; }
            report.Info($"{looked} barriers looked at, {near} can be reached, {open} have no wall within a step behind them: {string.Join(" | ", through)}");

            // The sign that explains the low door, as the player comes to it.
            Vector3 low = OnGround(new Vector3(-35f, 5.5f, -144.5f));
            Put(low + Vector3.up * 0.05f, 0f); bot.Camera.SetLook(0f, -4f); yield return WaitSeconds(1.5f);
            yield return Picture("city-low-clearance");
            report.Info($"pictures of all signs and borders: CityViews with the camera list of the package, player at {bot.Position:F1}");
        }

        // ================================================================ scenario "package-clips"

        /// <summary>Joint by joint, how far a body turns in one frame, and how deep its feet go.</summary>
        private sealed class Joints
        {
            private readonly Transform[] bones; private readonly Quaternion[] was; private readonly Animator model;
            public float Worst, Deepest = 9f; public string Where = ""; private int last = -9;
            public Joints(Animator model)
            {
                this.model = model;
                bones = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm }
                    .Select(model.GetBoneTransform).Where(b => b).ToArray();
                was = bones.Select(b => b.localRotation).ToArray();
            }
            public void Add()
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    // In 1/60 s, whatever the frame rate is.
                    float a = Quaternion.Angle(was[i], bones[i].localRotation) / (60f * Time.deltaTime); was[i] = bones[i].localRotation;
                    if (a > Worst && last == Time.frameCount - 1) { Worst = a; Where = $"{bones[i].name} in {Playing(model)}"; }
                }
                last = Time.frameCount;
                Deepest = Mathf.Min(Deepest, LowestFoot(model) - FloorUnder(model.transform.position));
            }
            public override string ToString() => $"{Worst:F0} deg in 1/60 s ({Where}), lowest joint of the feet {Deepest * 100f:F1} cm over the floor";
        }

        private static IEnumerator Watch(Joints joints, float seconds, System.Action each = null)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); if (Time.deltaTime <= 0f) continue; joints.Add(); each?.Invoke(); }
        }

        private IEnumerator PackageClipsScenario()
        {
            report.Info($"=== scenario package-clips at {Screen.width}x{Screen.height}");
            yield return SprintClips();
            if (aborted) yield break;
            yield return CrouchClips();
            if (aborted) yield break;
            yield return OpeningFeet();
        }

        /// <summary>The bend between neighbouring joints of the back, in degrees: the backpack is skinned across them.</summary>
        private static float BackBend(Animator model, out string text)
        {
            var names = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };
            Vector3[] at = names.Append(HumanBodyBones.Neck).Select(b => model.GetBoneTransform(b).position).ToArray();
            float most = 0f; text = "";
            for (int i = 1; i < at.Length - 1; i++) { float a = Vector3.Angle(at[i] - at[i - 1], at[i + 1] - at[i]); most = Mathf.Max(most, a); text += $"{names[i]} {a:F0} "; }
            return most;
        }

        private IEnumerator SprintClips()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.RemoveEnemies("this scenario watches the player's body");
            yield return WaitForTitle();
            Vector3 open = OnGround(new Vector3(4f, 5f, -84f)) + Vector3.up * 0.05f;
            bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.None);
            Animator model = PlayerModel; Transform visual = bot.Player.transform.Find("Visual"); PlayerMotor motor = bot.Motor;
            var clips = model.runtimeAnimatorController.animationClips.Where(c => c.name.EndsWith("_Sprint")).GroupBy(c => c.name).Select(g => g.First()).ToArray();
            report.Check(clips.Length == 4 && clips.All(c => Mathf.Abs(c.length - 0.595f) < 0.005f && c.isLooping && c.events.Length == 0), "four clips for the fast run, 0.595 s, looping, no events",
                string.Join(", ", clips.Select(c => $"{c.name} {c.length:F4} s")));

            foreach ((string clip, WeaponSlot slot, bool aimed) in new[] { ("Player_Sprint", WeaponSlot.None, false), ("Player_Pistol_Sprint", WeaponSlot.Pistol, false), ("Player_PistolAim_Sprint", WeaponSlot.Pistol, true), ("Player_Axe_Sprint", WeaponSlot.Axe, false) })
            {
                Put(open); bot.Camera.SetLook(0f, 4f); bot.Inventory.TryEquip(slot); yield return WaitSeconds(0.8f);
                motor.ScriptedMove = Vector2.up; motor.ScriptedSprint = true;
                if (aimed) input.HoldAim(true); // the run goes on while the pistol is raised
                yield return WaitSeconds(1f);
                float bend = 0f, shown = 9f, rate = 0f; string joints = ""; int frames = 0;
                for (float t = 0f; t < 1.3f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    if (t < 0.4f) continue;
                    frames++; shown = Mathf.Min(shown, model.GetCurrentAnimatorClipInfo(0).Where(c => c.clip.name == clip).Sum(c => c.weight)); rate = Mathf.Max(rate, Mathf.Abs(model.speed - 1f));
                    float b = BackBend(model, out string text); if (b > bend) { bend = b; joints = text; }
                }
                bool held = slot == WeaponSlot.None ? Hand() == "" : Hand() == (slot == WeaponSlot.Axe ? "axe" : "pistol");
                yield return Picture($"sprint-{clip}");
                yield return Side($"sprint-{clip}-side", visual, 90f);
                yield return Side($"sprint-{clip}-back", visual, 200f);
                motor.ScriptedMove = null; motor.ScriptedSprint = false; input.HoldAim(false);
                report.Check(shown > 0.9f && rate < 0.01f && !model.applyRootMotion, $"{clip}: plays alone, at its own speed, without root motion", $"weight at least {shown:F2} in {frames} frames");
                report.Check(bend < (aimed ? 30f : 26f), $"{clip}: the back bends evenly, not in one joint", $"most {bend:F0} deg: {joints}");
                report.Check(held, $"{clip}: the hand holds what it should", $"\"{Hand()}\"");
                yield return WaitSeconds(0.6f);
            }

            // In and out of the run.
            string aimedRun = "";
            IEnumerator Go(string name, WeaponSlot slot, System.Func<IEnumerator> then, System.Func<bool> ended, float most = 45f)
            {
                Put(open); bot.Camera.SetLook(0f, 4f); bot.Inventory.TryEquip(slot); motor.GetComponent<PlayerStamina>().Refill();
                yield return WaitSeconds(0.8f);
                var joints = new Joints(model); bool watching = true;
                IEnumerator Eyes() { while (watching) { yield return new WaitForEndOfFrame(); if (Time.deltaTime > 0f) joints.Add(); } }
                Coroutine eyes = StartCoroutine(Eyes());
                motor.ScriptedMove = Vector2.up; yield return WaitSeconds(0.7f);
                bool walked = Playing(model).Contains("Jog") || Playing(model).Contains("Walk");
                motor.ScriptedSprint = true; yield return WaitSeconds(0.9f);
                bool ran = Playing(model).Contains("Sprint") && motor.IsSprinting; float speed = motor.PlanarSpeed;
                yield return then();
                bool good = ended(); string end = $"{Playing(model)}, {motor.PlanarSpeed:F1} m/s";
                watching = false; StopCoroutine(eyes);
                motor.ScriptedMove = null; motor.ScriptedSprint = false; input.HoldAim(false);
                report.Check(walked && ran && Mathf.Abs(speed - motor.SprintSpeed) < 0.3f && good && joints.Worst < most, $"run, then {name}", $"{end}, {joints}");
                yield return WaitSeconds(0.5f);
                if (motor.IsCrouching) { yield return input.Tap(Key.C); yield return WaitSeconds(0.4f); }
            }
            IEnumerator Slow() { motor.ScriptedSprint = false; yield return WaitSeconds(0.6f); motor.ScriptedMove = null; yield return WaitSeconds(1f); }
            IEnumerator Turn() { for (float t = 0f; t < 0.6f; t += Time.deltaTime) { bot.Camera.SetLook(Mathf.Lerp(0f, 120f, t / 0.6f), 4f); yield return null; } yield return WaitSeconds(0.3f); }
            IEnumerator Aim() { input.HoldAim(true); yield return WaitSeconds(0.5f); aimedRun = Playing(model); yield return WaitSeconds(0.3f); motor.ScriptedSprint = false; yield return WaitSeconds(0.7f); }
            IEnumerator Duck() { yield return input.Tap(Key.C); yield return WaitSeconds(0.7f); }
            IEnumerator Swap() { bot.Inventory.TryEquip(WeaponSlot.Axe); yield return WaitSeconds(0.9f); }
            IEnumerator Load() { yield return input.Tap(Key.R); yield return WaitSeconds(0.3f); }
            foreach (WeaponSlot slot in new[] { WeaponSlot.None, WeaponSlot.Pistol, WeaponSlot.Axe })
                yield return Go($"slow down and stand ({slot})", slot, Slow, () => Playing(model).Contains("Idle") && motor.PlanarSpeed < 0.05f);
            yield return Go("a sharp turn", WeaponSlot.None, Turn, () => motor.IsSprinting && Playing(model).Contains("Sprint"), 60f);
            yield return Go("aim", WeaponSlot.Pistol, Aim, () => bot.Camera.AimWeight > 0.95f && aimedRun.Contains("PistolAim_Sprint") && !motor.IsSprinting && motor.PlanarSpeed < motor.WalkSpeed + 0.2f, 60f);
            yield return Go("crouch", WeaponSlot.None, Duck, () => motor.IsCrouching && !motor.IsSprinting && motor.PlanarSpeed < 2f, 60f);
            yield return Go("pistol to axe", WeaponSlot.Pistol, Swap, () => bot.Inventory.Equipped == WeaponSlot.Axe && Hand() == "axe", 60f);
            bot.Inventory.RestoreState(20, 2, 1, 1, true, null, true, WeaponSlot.Pistol);
            yield return Go("reload", WeaponSlot.Pistol, Load, () => bot.Weapon.IsReloading && WiredInHand("pistol"), 60f);
        }

        private IEnumerator CrouchClips()
        {
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            NobodyElse(); CompleteUntilExit("ForgottenCity");
            Animator model = HerModel; model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            AnimationClip[] clips = model.runtimeAnimatorController.animationClips;
            AnimationClip rest = clips.FirstOrDefault(c => c.name == "CrouchIdle"), walk = clips.FirstOrDefault(c => c.name == "CrouchWalk");
            report.Check(rest && walk && Mathf.Abs(rest.length - 3.55f) < 0.01f && Mathf.Abs(walk.length - 3.55f) < 0.01f && walk.isLooping && walk.events.Length == 0, "both clips are the new ones: 3.55 s, no events",
                $"{rest?.length:F3} s, {walk?.length:F3} s");
            // Steps are neither heard nor published for her. The clip has ten of them now instead of two, so nothing may count them.
            int hers = 0; void Heard(SoundEvent s) { if (s.Source && Her && s.Source.transform.IsChildOf(Her.transform)) hers++; }
            SoundBus.Published += Heard;
            int voices = Her.GetComponentsInChildren<AudioSource>(true).Length;

            Vector3 from = OnGround(new Vector3(4f, 5f, -84f)) + Vector3.up * 0.05f;
            void Both() { Put(from, 0f); bot.Camera.SetLook(0f, 6f); Her.SetCinematic(true); Her.MoveForShot(new Pose(OnGround(from + new Vector3(-1.2f, 0.5f, -1.6f)), Quaternion.identity), false); Her.SetCinematic(false); }
            Both(); yield return SheRests("on the street", 9f); yield return WaitSeconds(0.6f);
            bool Has(string clip, float weight = 0.5f) => Plays(clip, weight);
            var joints = new Joints(model);
            yield return input.Tap(Key.C); yield return Watch(joints, 1f);
            report.Check(Has("CrouchIdle", 0.9f), "standing > crouching", $"{Playing(model)}, {joints}");
            float head = model.GetBoneTransform(HumanBodyBones.Head).position.y - model.transform.position.y;
            report.Check(head is > 0.85f and < 1.1f, "crouched her head is low", $"{head:F2} m");
            yield return Side("crouch-idle-side", model.transform, 80f); yield return Side("crouch-idle-back", model.transform, 200f);

            bot.Motor.ScriptedMove = Vector2.up; float began = -1f; var speeds = new List<float>(); var toes = new List<float>(); var rates = new List<float>(); Vector3 last = Her.transform.position;
            joints = new Joints(model);
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); joints.Add(); if (began < 0f && Has("CrouchWalk", 0.8f)) began = t; }
            last = Her.transform.position; int steps = 0; bool leftDown = false, rightDown = false; Transform l = model.GetBoneTransform(HumanBodyBones.LeftToes), r = model.GetBoneTransform(HumanBodyBones.RightToes); float span = 0f; Vector3 ll = l.position, lr = r.position;
            for (; span < 4f; span += Time.deltaTime)
            {
                yield return new WaitForEndOfFrame(); joints.Add();
                Vector3 step = Her.transform.position - last; step.y = 0f; last = Her.transform.position; speeds.Add(step.magnitude / Time.deltaTime); rates.Add(model.speed);
                float floor = Her.transform.position.y; float vl = Vector3.ProjectOnPlane(l.position - ll, Vector3.up).magnitude / Time.deltaTime, vr = Vector3.ProjectOnPlane(r.position - lr, Vector3.up).magnitude / Time.deltaTime; ll = l.position; lr = r.position;
                bool low = vl < 0.5f, high = vr < 0.5f; if (low && !leftDown) steps++; if (high && !rightDown) steps++; leftDown = low; rightDown = high;
                toes.Add(Mathf.Min(vl, vr));
            }
            speeds.Sort(); toes.Sort(); rates.Sort(); float pace = speeds[speeds.Count / 2], rate = rates[rates.Count / 2];
            float expected = 10f / 3.55f * rate * span;
            report.Check(began is >= 0f and < 2f && Has("CrouchWalk"), "crouching > crouched walk", $"after {began:F2} s, {Playing(model)}");
            report.Check(Mathf.Abs(pace - bot.Motor.PlanarSpeed) < 0.35f && Mathf.Abs(rate - pace / 1.85f) < 0.12f, "she keeps the player's pace and the clip keeps hers", $"{pace:F2} m/s beside {bot.Motor.PlanarSpeed:F2} m/s, clip at {rate:F2} of its speed (made for 1.85 m/s)");
            report.Check(Mathf.Abs(steps - expected) < expected * 0.35f, "ten steps in a loop", $"{steps} steps in {span:F1} s, {expected:F1} expected");
            report.Check(toes[toes.Count / 2] < 0.25f && joints.Deepest > -0.03f, "the foot she stands on stays where it is", $"{toes[toes.Count / 2]:F2} m/s in the middle, {joints}");
            yield return Side("crouch-walk-side", model.transform, 80f); yield return Side("crouch-walk-back", model.transform, 200f); yield return Picture("crouch-walk-view");

            joints = new Joints(model); bot.Motor.ScriptedMove = null; float t1 = 0f;
            for (; t1 < 3f && !Has("CrouchIdle", 0.9f); t1 += Time.deltaTime) { yield return new WaitForEndOfFrame(); joints.Add(); }
            report.Check(t1 < 2f && joints.Worst < 45f, "Tony stops: crouched walk > crouching", $"after {t1:F2} s, {joints}");
            joints = new Joints(model); bot.Motor.ScriptedMove = Vector2.up;
            yield return Watch(joints, 2.2f, () => bot.Camera.SetLook(bot.Camera.Yaw + 70f * Time.deltaTime, 6f));
            report.Check(joints.Worst < 45f && Has("CrouchWalk", 0.5f), "crouched around a bend", $"{Playing(model)}, {joints}");
            joints = new Joints(model); yield return input.Tap(Key.C); yield return Watch(joints, 1.4f);
            report.Check(!model.GetBool("Crouch") && (Has("Walk", 0.3f) || Has("Run", 0.3f)) && joints.Worst < 45f, "Tony rises while walking: crouched walk > walk", $"{Playing(model)}, {joints}");
            joints = new Joints(model); bot.Motor.ScriptedSprint = true; yield return Watch(joints, 1.6f); bot.Motor.ScriptedSprint = false;
            report.Check(Has("Run", 0.3f) && joints.Worst < 60f, "Tony runs: she runs after", $"{Playing(model)}, gap {HerGap:F1} m, {joints}");
            Both(); yield return SheRests("back on the street", 9f);
            bot.Motor.ScriptedMove = Vector2.up; yield return WaitSeconds(1.6f);
            joints = new Joints(model); yield return input.Tap(Key.C); yield return Watch(joints, 1.4f);
            report.Check(Has("CrouchWalk", 0.5f) && joints.Worst < 45f, "walk > crouched walk", $"{Playing(model)}, {joints}");
            bot.Motor.ScriptedMove = null; yield return WaitSeconds(1.2f); joints = new Joints(model); yield return input.Tap(Key.C); yield return Watch(joints, 1.2f);
            report.Check(Has("Idle", 0.8f) && joints.Worst < 45f, "crouching > standing", $"{Playing(model)}, {joints}");
            SoundBus.Published -= Heard;
            report.Check(hers == 0, "nothing of hers can call a Listener", $"{hers} noises of hers in all of this, {voices} audio sources on her; the game has no step sound for Morgan");
        }

        /// <summary>The new walk of the opening: the foot that carries stays on its place, also while control changes hands.</summary>
        private IEnumerator OpeningFeet()
        {
            yield return OpeningStart();
            if (aborted) yield break;
            OpeningCinematic film = Opening; Animator tony = PlayerModel, morgan = HerModel;
            AnimationClip[] staged = tony.runtimeAnimatorController.animationClips.Concat(morgan.runtimeAnimatorController.animationClips).Where(c => c.name.Contains("_Open_O")).GroupBy(c => c.name).Select(g => g.First()).ToArray();
            report.Info("clips of the opening: " + string.Join(", ", staged.Select(c => $"{c.name} {c.length:F3}")));
            var feet = new[] { new Planted(tony), new Planted(morgan) }; var after = new[] { new Planted(tony), new Planted(morgan) };
            float handed = -1f; Vector3 tonyAt = default, morganAt = default; var trace = new List<string>();
            while (true)
            {
                yield return new WaitForEndOfFrame();
                if (Time.deltaTime <= 0f) continue;
                bool playing = film.Now == OpeningCinematic.Part.Playing; float s = film.Second;
                if (playing && (s < 5.7f || s > 23.05f)) foreach (Planted p in feet) p.Add();
                else if (playing) { foreach (Planted p in feet) p.Forget(); foreach (Planted p in after) p.Forget(); }
                if (playing) { foreach (Planted p in after) p.Forget(); continue; }
                if (handed < 0f) { handed = Time.time; tonyAt = tony.transform.position; morganAt = morgan.transform.position; }
                foreach (Planted p in after) p.Add();
                trace.Add(string.Format(CultureInfo.InvariantCulture, "{0:F2} T {1:F2} {2:F3} {3} | M {4:F2} {5:F3} {6}", Time.time - handed, Vector3.Distance(tony.transform.position, tonyAt), after[0].Skate, Playing(tony), Vector3.Distance(morgan.transform.position, morganAt), after[1].Skate, Playing(morgan)));
                if (Time.time - handed > 1f) break;
            }
            report.Check(feet[0].Longest < 0.06f && feet[1].Longest < 0.06f, "Tony and Morgan walk without gliding feet", $"longest slide of a standing foot: Tony {feet[0]}, Morgan {feet[1]}");
            report.Info("after the film (seconds, way, both feet): " + string.Join(" / ", trace.Where((_, i) => i % 6 == 0)));
            report.Info($"in the second after 25.0 s, while both come to a stop: Tony {after[0]}, Morgan {after[1]}");
            // Measured with 0.9 s for the walk-out as well: 28 cm. The shorter one stays.
            report.Check(after[0].Skate < 0.15f, "Tony comes to a stop without both feet gliding", after[0].ToString());
        }

        /// <summary>How far a toe is dragged over the ground while it carries.</summary>
        private sealed class Planted
        {
            private readonly Transform[] toes; private readonly Vector3[] was = new Vector3[2]; private readonly float[] way = new float[2]; private bool started;
            private readonly Transform root; private float lowest = 9f;
            public float Longest, Skate; public int Contacts;
            public Planted(Animator model) { root = model.transform; toes = new[] { model.GetBoneTransform(HumanBodyBones.LeftToes), model.GetBoneTransform(HumanBodyBones.RightToes) }; }
            public void Forget() { started = false; way[0] = way[1] = 0f; }
            public void Add()
            {
                if (started) Skate += toes.Select((t, i) => Vector3.ProjectOnPlane(t.position - was[i], Vector3.up).magnitude).Min();
                float[] high = toes.Select(t => t.position.y - root.position.y).ToArray();
                lowest = Mathf.Min(lowest, Mathf.Min(high[0], high[1]));
                for (int i = 0; i < 2; i++)
                {
                    Vector3 step = Vector3.ProjectOnPlane(toes[i].position - was[i], Vector3.up); was[i] = toes[i].position;
                    if (!started) continue;
                    if (high[i] > lowest + 0.012f) { if (way[i] > 0f) Contacts++; way[i] = 0f; continue; }
                    way[i] += step.magnitude; Longest = Mathf.Max(Longest, way[i]);
                }
                started = true;
            }
            public override string ToString() => $"{Longest * 100f:F1} cm in {Contacts} contacts, both feet together {Skate * 100f:F1} cm";
        }

        // ================================================================ scenario "camera-final"

        /// <summary>
        /// The same ten situations with the camera of before and the candidates: pictures, the size of the player in them and how
        /// much of Morgan and the street is left to see.
        /// </summary>
        private IEnumerator CameraFinalScenario()
        {
            report.Info($"=== scenario camera-final at {Screen.width}x{Screen.height}");
            string[] choices = CameraChoices.Where(c => c is not ("A" or "B")).ToArray();
            IEnumerator Shots(string name, Vector3 at, float yaw, WeaponSlot slot, Vector2? move, bool sprint, bool crouch, bool aim, float seconds)
            {
                foreach (string choice in choices)
                {
                    Put(at + Vector3.up * 0.04f, yaw); bot.Inventory.TryEquip(slot);
                    bot.Camera.UseProfile(Choice(choice)); bot.Camera.SetLook(yaw, 4f); bot.Camera.Settle();
                    if (crouch != bot.Motor.IsCrouching) yield return input.Tap(Key.C);
                    yield return WaitSeconds(0.9f);
                    if (aim) input.HoldAim(true);
                    bot.Motor.ScriptedMove = move; bot.Motor.ScriptedSprint = sprint;
                    yield return WaitSeconds(seconds);
                    Camera view = Camera.main; Animator body = PlayerModel;
                    float top = view.WorldToViewportPoint(body.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * 0.18f).y, low = view.WorldToViewportPoint(new Vector3(body.GetBoneTransform(HumanBodyBones.Hips).position.x, bot.Position.y, body.GetBoneTransform(HumanBodyBones.Hips).position.z)).y;
                    float x = view.WorldToViewportPoint(body.GetBoneTransform(HumanBodyBones.Chest).position).x;
                    Vector3 she = Her ? view.WorldToViewportPoint(Her.transform.position + Vector3.up) : Vector3.zero;
                    report.Info(string.Format(CultureInfo.InvariantCulture, "SHOT\t{0}\t{1}\tarm {2:F2}\tlens {3:F1}\tcamera over the floor {4:F2}\tplayer {5:P0} of the height ({6:P0} drawn)\tat x {7:P0}\thead at {8:P0}\tfeet at {9:P0}\tMorgan at {10:F2} {11:F2} {12:F1} m",
                        name, choice, Vector3.Dot(bot.Camera.CameraTarget.position - view.transform.position, view.transform.forward), view.fieldOfView, view.transform.position.y - bot.Position.y, top - low, Mathf.Min(top, 1f) - Mathf.Max(low, 0f), x, top, low, she.x, she.y, she.z));
                    yield return Picture($"final-{name}-{choice}");
                    bot.Motor.ScriptedMove = null; bot.Motor.ScriptedSprint = false; input.HoldAim(false);
                    yield return WaitSeconds(0.3f);
                }
                if (bot.Motor.IsCrouching) { yield return input.Tap(Key.C); yield return WaitSeconds(0.3f); }
                bot.Camera.UseProfile(shippedProfile);
            }

            yield return CameraChapter("ForgottenCity"); if (aborted) yield break;
            Vector3 street = OnGround(new Vector3(4f, 5f, -84f));
            yield return Shots("01-forest-walk", OnGround(new Vector3(-80f, 8f, -258f)), 50f, WeaponSlot.None, Vector2.up, false, false, false, 1f);
            yield return Shots("02-city", street, 0f, WeaponSlot.None, Vector2.up, false, false, false, 0.8f);
            yield return Shots("03-sprint", street, 0f, WeaponSlot.None, Vector2.up, true, false, false, 1.2f);
            yield return Shots("04-pistol-aim", street, 0f, WeaponSlot.Pistol, null, false, false, true, 0.8f);
            yield return Shots("05-axe", street, 0f, WeaponSlot.Axe, Vector2.up, false, false, false, 0.8f);
            yield return Shots("06-crouch", street, 0f, WeaponSlot.None, Vector2.up, false, true, false, 1f);
            yield return Shots("10-with-morgan", street, 0f, WeaponSlot.None, Vector2.up, false, false, false, 3f);

            yield return CameraChapter("SilentHospital"); if (aborted) yield break;
            GameObject corridor = GameObject.Find("Marker_Wander_Listener_01_Corridor");
            if (corridor) yield return Shots("07-corridor", OnGround(corridor.transform.position), 0f, WeaponSlot.Pistol, null, false, false, false, 0.5f); else report.Fail("hospital corridor", "no marker");

            yield return CameraChapter("Awakening"); if (aborted) yield break;
            if (StairPlace(new Vector3(20f, 8f, 43f), new Vector3(20f, 12f, 57f), out Vector3 step, out float climb)) yield return Shots("08-stairs", step, climb, WeaponSlot.Pistol, null, false, false, false, 0.5f); else report.Fail("stairs of Awakening", "no path");

            yield return CameraChapter("LastSignal"); if (aborted) yield break;
            yield return Shots("09-roof", OnGround(OpenRoof), 180f, WeaponSlot.Pistol, Vector2.up, false, false, false, 0.7f);
            yield return Shots("09-roof-aim", OnGround(OpenRoof), 180f, WeaponSlot.Pistol, null, false, false, true, 0.8f);
        }
    }
}
#endif
