#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// PRE-ASSET-PRODUCTION-POLISH-01: what has to hold before real characters replace the placeholders. The models built
    /// here are plain boxes with the structure of a delivered character. They prove the rules, not the look of real art.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static readonly Vector3 OpenRoof = new(0f, 12f, 35f);

        private IEnumerator RoofWithoutEnemies(string why)
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            if (!bot.Bind())
            {
                Abort("player present", "LastSignal");
                yield break;
            }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.RemoveEnemies(why);
            yield return WaitForTitle();
        }

        // ================================================================ scenario "aim-body"

        /// <summary>While the pistol or the bottle is aimed the body looks where the camera looks, and nothing else changes.</summary>
        private IEnumerator AimBodyScenario()
        {
            report.Info("=== scenario aim-body: the body faces the view while aiming; movement, camera and root stay as they are");
            yield return RoofWithoutEnemies("this scenario watches the player's body");
            if (aborted) yield break;
            Transform root = bot.Player.transform, visual = root.Find("Visual");
            Quaternion rootTurn = root.rotation;
            float Off() => Vector3.Angle(Vector3.ProjectOnPlane(visual.forward, Vector3.up), Quaternion.Euler(0f, bot.Camera.Yaw, 0f) * Vector3.forward);
            float Lean() => Vector3.Angle(visual.up, Vector3.up);

            foreach (WeaponSlot slot in new[] { WeaponSlot.Pistol, WeaponSlot.Bottle })
            {
                bot.Inventory.RestoreState(20, 5, 0, 3, true, null, true, WeaponSlot.None);
                bot.Inventory.TryEquip(slot);
                float least = 180f, worst = 0f, drift = 0f;
                foreach (float turn in new[] { 90f, 180f, -135f })
                {
                    Put(OpenRoof, 0f);
                    bot.Camera.SetLook(turn, 0f);
                    yield return WaitFrames(12);
                    least = Mathf.Min(least, Off());
                    Vector3 stood = bot.Position;
                    input.HoldAim(true);
                    yield return WaitSeconds(0.45f);
                    worst = Mathf.Max(worst, Off());
                    drift = Mathf.Max(drift, Vector3.Distance(stood, bot.Position));
                    if (turn == 180f) yield return Picture($"aim-body-{slot}");
                    input.HoldAim(false);
                    yield return WaitSeconds(0.35f);
                }
                report.Check(least > 60f && worst < 2f, $"{slot}: aiming turns a body that looked elsewhere to the view",
                    $"before at least {least:F0} deg off, while aiming at most {worst:F1} deg", E2EEvidence.VirtualAction);
                report.Check(drift < 0.02f, $"{slot}: turning does not move the player", $"{drift:F3} m");

                // Walking in every direction: the feet go where they went before, only the body stays on the view.
                worst = 0f;
                var ways = new List<string>();
                bool same = true;
                foreach (Vector2 way in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right, new Vector2(0.7f, -0.7f) })
                {
                    Vector3 plain = Vector3.zero, aimed = Vector3.zero;
                    foreach (bool aiming in new[] { false, true })
                    {
                        Put(OpenRoof, 180f);
                        bot.Camera.SetLook(180f, 0f);
                        input.HoldAim(aiming);
                        yield return WaitSeconds(0.4f);
                        bot.Motor.ScriptedMove = way;
                        yield return WaitSeconds(0.4f);
                        Vector3 speed = Quaternion.Euler(0f, -bot.Camera.Yaw, 0f) * bot.Motor.PlanarVelocity;
                        if (aiming) aimed = speed;
                        else plain = speed;
                        if (aiming) worst = Mathf.Max(worst, Off());
                        bot.Motor.ScriptedMove = Vector2.zero;
                        input.HoldAim(false);
                        yield return WaitSeconds(0.35f);
                    }
                    same &= plain.magnitude > 1f && Vector3.Distance(plain, aimed) < 0.05f;
                    ways.Add($"({way.x:F1} {way.y:F1}) {plain.x:F1} {plain.z:F1} / {aimed.x:F1} {aimed.z:F1}");
                }
                report.Check(worst < 2f, $"{slot}: the body stays on the view while walking in any direction", $"at most {worst:F1} deg off", E2EEvidence.InputBypass);
                report.Check(same, $"{slot}: speed and direction of walking are the same with and without aim", string.Join(", ", ways), E2EEvidence.InputBypass);

                // Turning the view and looking up and down.
                Put(OpenRoof, 180f);
                bot.Camera.SetLook(180f, 0f);
                input.HoldAim(true);
                yield return WaitSeconds(0.45f);
                worst = 0f;
                float lean = 0f;
                for (int i = 0; i < 60; i++)
                {
                    bot.Camera.SetLook(180f + i * 6f, Mathf.Sin(i * 0.2f) * 45f + 12f);
                    yield return null;
                    worst = Mathf.Max(worst, Off());
                    lean = Mathf.Max(lean, Lean());
                }
                report.Check(worst < 2f && lean < 0.1f, $"{slot}: the body follows a turning view and never leans with its pitch",
                    $"behind by {worst:F1} deg, leaning {lean:F2} deg", E2EEvidence.InputBypass);

                // Letting go gives the body back to the feet.
                bot.Camera.SetLook(180f, 0f);
                yield return WaitFrames(5);
                input.HoldAim(false);
                bot.Motor.ScriptedMove = Vector2.left;
                yield return WaitSeconds(0.5f);
                float side = Off();
                bot.Stop();
                report.Check(Mathf.Abs(side - 90f) < 3f, $"{slot}: after releasing the button the body follows the feet again", $"{side:F0} deg", E2EEvidence.VirtualAction);
                yield return WaitSeconds(0.3f);
            }

            // Hands that cannot aim do not turn the body.
            foreach (WeaponSlot slot in new[] { WeaponSlot.Axe, WeaponSlot.Medkit, WeaponSlot.None })
            {
                bot.Inventory.RestoreState(20, 5, 1, 0, true, null, true, WeaponSlot.None);
                bot.Inventory.TryEquip(slot);
                Put(OpenRoof, 0f);
                bot.Camera.SetLook(90f, 0f);
                input.HoldAim(true);
                yield return WaitSeconds(0.4f);
                float off = Off();
                input.HoldAim(false);
                yield return WaitSeconds(0.2f);
                report.Check(Mathf.Abs(off - 90f) < 1f, $"{slot}: the right button turns nothing", $"{off:F0} deg", E2EEvidence.VirtualAction);
            }

            // Reload, pause and death in the middle of aiming.
            var session = FindFirstObjectByType<GameSession>();
            bot.Inventory.RestoreState(20, 2, 0, 0, true, null, true, WeaponSlot.Pistol);
            Put(OpenRoof, 0f);
            bot.Camera.SetLook(180f, 0f);
            input.HoldAim(true);
            yield return WaitSeconds(0.45f);
            bool reloading = bot.Weapon.TryReload();
            float jump = 0f;
            for (int i = 0; i < 300 && bot.Weapon.IsReloading; i++)
            {
                yield return null;
                jump = Mathf.Max(jump, Off());
            }
            yield return WaitSeconds(0.4f);
            report.Check(reloading && jump < 2f && Off() < 2f && bot.Camera.AimWeight == 1f, "standing still, the body keeps its direction through a reload", $"{jump:F1} deg", E2EEvidence.VirtualAction);
            session.Pause();
            Quaternion held = visual.rotation;
            yield return WaitFrames(5);
            bool still = Quaternion.Angle(held, visual.rotation) < 0.01f;
            session.Resume();
            yield return WaitSeconds(0.4f);
            report.Check(still && Off() < 2f, "pause freezes the body and resuming goes on aiming", $"{Off():F1} deg");
            held = visual.rotation;
            bot.Health.ApplyDamage(bot.Health.Maximum);
            input.HoldAim(false);
            yield return WaitFrames(20);
            report.Check(session.State == GameState.Lost && Quaternion.Angle(held, visual.rotation) < 0.01f && Quaternion.Angle(rootTurn, root.rotation) < 0.01f,
                "death ends it; the player's root never turned", $"{session.State}, root {Quaternion.Angle(rootTurn, root.rotation):F2} deg");
            bot.CombatEnabled = bot.UseKits = true;
        }

        // ================================================================ scenario "close-camera"

        private GameObject BackWall()
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Test wall";
            wall.layer = 8;
            wall.transform.localScale = new Vector3(3f, 3f, 0.2f);
            wall.transform.position = bot.Position + new Vector3(0f, 1.5f, 0.62f); // behind a player who looks south
            return wall;
        }

        /// <summary>The structure of a delivered character: Animator, a skinned body and a loose part, below the Visual.</summary>
        private static Transform BuildBody(Transform visual, Material material)
        {
            Transform root = new GameObject("TLS_Model").transform;
            root.SetParent(visual, false);
            root.localPosition = Vector3.down;
            root.localScale = new Vector3(1f / visual.localScale.x, 1f, 1f / visual.localScale.z);
            root.gameObject.AddComponent<Animator>();
            Transform bone = new GameObject("Hips").transform;
            bone.SetParent(root, false);
            var mesh = new Mesh { name = "Test skin" };
            var at = new Vector3[8];
            for (int i = 0; i < 8; i++) at[i] = new Vector3((i & 1) == 0 ? -0.25f : 0.25f, (i & 2) == 0 ? 0f : 1.8f, (i & 4) == 0 ? -0.15f : 0.15f);
            mesh.vertices = at;
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7 };
            mesh.RecalculateNormals();
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1f }, 8).ToArray();
            mesh.bindposes = new[] { Matrix4x4.identity };
            var skin = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root, false);
            skin.sharedMesh = mesh;
            skin.bones = new[] { bone };
            skin.rootBone = bone;
            skin.localBounds = mesh.bounds;
            skin.sharedMaterial = material;
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(head.GetComponent<Collider>());
            head.name = "Hair";
            head.transform.SetParent(bone, false);
            head.transform.localPosition = Vector3.up * 1.75f;
            head.transform.localScale = Vector3.one * 0.3f;
            head.GetComponent<Renderer>().sharedMaterial = material;
            return root;
        }

        /// <summary>A character model must not fill the picture when the camera is pushed into it, and must always come back.</summary>
        private IEnumerator CloseCameraScenario()
        {
            report.Info("=== scenario close-camera: the body steps out of the picture when the camera is inside it, and comes back");
            yield return RoofWithoutEnemies("this scenario watches the player's body");
            if (aborted) yield break;
            Transform visual = bot.Player.transform.Find("Visual");
            var capsule = visual.GetComponent<MeshRenderer>();
            bool delivered = !capsule || !capsule.enabled;
            bot.Inventory.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Pistol);
            Put(OpenRoof, 180f);
            bot.Camera.SetLook(180f, 0f);
            yield return WaitSeconds(0.8f);
            GameObject wall;
            Transform body = visual;
            HandModel hands = null;
            if (delivered)
                report.Info("a real model stands below Visual: the same checks run on it, without the placeholder and the test shapes");
            else
            {
                bool drawn = !capsule.forceRenderingOff;
                wall = BackWall();
                yield return WaitSeconds(0.4f);
                bool gone = capsule.forceRenderingOff;
                Destroy(wall);
                yield return WaitSeconds(1f);
                report.Check(drawn && gone && !capsule.forceRenderingOff && capsule.enabled, "the placeholder still hides only while the camera is inside it",
                    $"open {drawn}, at the wall hidden {gone}, open again {!capsule.forceRenderingOff}");

                // From here on the player looks like a delivered character.
                report.Intervention(E2EEvidence.ApiProbe, "attach a boxy skinned model below Visual and switch the capsule off; real art NOT RUN");
                capsule.enabled = false;
                typeof(PlayerMotor).GetProperty("CapsuleRenderer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(bot.Motor, null);
                body = BuildBody(visual, capsule.sharedMaterial);
                hands = BuildModel();
                hands.Root.SetParent(body, false);
            }
            GameObject extra = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(extra.GetComponent<Collider>());
            extra.name = "Part that something else keeps hidden";
            extra.transform.SetParent(body, false);
            var kept = extra.GetComponent<Renderer>();
            kept.forceRenderingOff = true;
            yield return WaitFrames(5);
            Renderer[] parts = body.GetComponentsInChildren<Renderer>(true).Where(r => r != kept && r.enabled && r is MeshRenderer or SkinnedMeshRenderer).ToArray();
            int Hidden() => parts.Count(r => r.forceRenderingOff);
            bool Whole() => Hidden() == 0 && kept.forceRenderingOff && parts.All(r => r.enabled);
            string Behaviours() => string.Join(",", bot.Player.GetComponents<Component>().Select(c => $"{c.GetType().Name}={(c is Behaviour b ? b.enabled : c is not Collider x || x.enabled)}"));
            string before = Behaviours();
            report.Check(parts.OfType<SkinnedMeshRenderer>().Any() && (delivered || parts.Length >= 6) && Whole(), "the model is drawn with the camera at its normal distance", $"{parts.Length} renderers");

            wall = BackWall();
            yield return WaitSeconds(0.4f);
            yield return Picture("close-camera-model");
            float near = Vector3.Distance(Camera.main.transform.position, bot.Camera.CameraTarget.position);
            report.Check(Hidden() == parts.Length, "with the camera inside, skinned body, loose parts and weapons all step aside",
                $"{Hidden()} of {parts.Length} hidden, camera {near:F2} m from the head");
            report.Check(Behaviours() == before && bot.Player.activeInHierarchy && visual.gameObject.activeInHierarchy && parts.All(r => r.enabled),
                "nothing but the drawing is switched off", Behaviours());
            int shown = 0;
            foreach (WeaponSlot slot in new[] { WeaponSlot.Axe, WeaponSlot.Medkit, WeaponSlot.Bottle, WeaponSlot.None, WeaponSlot.Pistol })
            {
                bot.Inventory.TryEquip(slot);
                for (int i = 0; i < 6; i++)
                {
                    yield return null;
                    shown += parts.Length - Hidden();
                }
            }
            report.Check(shown == 0, "changing what is in the hand brings nothing back into the lens", $"{shown} parts seen");
            Destroy(wall);
            yield return WaitSeconds(1f);
            string hand = InHand(hands, out int[] count);
            report.Check(Whole() && count[(int)WeaponSlot.Pistol] == 1 && count.Sum() == 1, "away from the wall everything is drawn again, also what changed meanwhile",
                $"{Hidden()} still hidden, {hand}");

            // Standing at the edge must not flicker.
            wall = BackWall();
            int flips = 0;
            float worst = 0f;
            foreach (float gap in new[] { 0.7f, 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f })
            {
                wall.transform.position = bot.Position + new Vector3(0f, 1.5f, gap + 0.1f);
                yield return WaitSeconds(0.7f);
                int last = Hidden(), changes = 0;
                for (int i = 0; i < 45; i++)
                {
                    bot.Camera.SetLook(180f + Mathf.Sin(i) * 0.6f, 0f);
                    yield return null;
                    if (Hidden() != last) changes++;
                    last = Hidden();
                    if (last != 0 && last != parts.Length) worst++;
                }
                flips = Mathf.Max(flips, changes);
            }
            report.Check(flips <= 1 && worst == 0f, "a trembling hand near the limit does not make the body flicker", $"at most {flips} changes per second and a half, {worst} half-hidden frames");

            // Everything that takes the camera away from the player must give the body back.
            wall.transform.position = bot.Position + new Vector3(0f, 1.5f, 0.62f);
            bot.Camera.SetLook(180f, 0f);
            yield return WaitSeconds(0.5f);
            bool hidden = Hidden() == parts.Length;
            bot.Camera.enabled = false;
            report.Check(hidden && Whole(), "switching the player camera off gives the body back at once", $"{Hidden()} hidden");
            bot.Camera.enabled = true;
            yield return WaitSeconds(0.4f);
            var shot = FindFirstObjectByType<RescueShot>();
            hidden = Hidden() == parts.Length;
            if (shot) shot.Bind(bot.Health);
            if (!shot || !shot.CanStart(bot.Health))
                report.Fail("rescue shot can start for the test", shot ? "refused" : "none in the scene");
            else
            {
                shot.Begin(bot.Health);
                bool visible = Hidden() == 0;
                yield return WaitFrames(5);
                visible &= Hidden() == 0;
                shot.Release();
                yield return WaitSeconds(0.4f);
                report.Check(hidden && visible && Hidden() == parts.Length, "the rescue shot shows the character, cancelling it returns to the hidden state at the wall",
                    $"hidden before {hidden}, visible in the shot {visible}, hidden after {Hidden()}/{parts.Length}");
            }
            yield return input.Tap(UnityEngine.InputSystem.Key.C);
            yield return WaitSeconds(0.4f);
            hidden = bot.Motor.IsCrouching && Hidden() == parts.Length;
            yield return input.Tap(UnityEngine.InputSystem.Key.C);
            yield return WaitSeconds(0.4f);
            report.Check(hidden && !bot.Motor.IsCrouching, "the same while crouching", $"{Hidden()} hidden", E2EEvidence.VirtualKey);

            var session = FindFirstObjectByType<GameSession>();
            bot.Health.ApplyDamage(bot.Health.Maximum);
            yield return WaitFrames(10);
            bool lost = session.State == GameState.Lost;
            int loads = sceneLoads;
            session.Restart();
            for (int i = 0; i < 900 && sceneLoads == loads; i++) yield return null;
            yield return WaitFrames(10);
            bool bound = bot.Bind();
            capsule = bound ? bot.Player.transform.Find("Visual").GetComponent<MeshRenderer>() : null;
            yield return WaitSeconds(1f);
            report.Check(lost && bound && (delivered || capsule && capsule.enabled) && FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).All(r => !r.forceRenderingOff),
                "after death at the wall and a restart nothing is left hidden", $"lost {lost}, bound {bound}, hidden {string.Join(", ", FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(r => r.forceRenderingOff).Select(r => r.transform.root.name + "/" + r.name).Take(4))}" +
                (Her ? $", companion {Her.transform.position:F2}, player {bot.Position:F2}, camera {Camera.main.transform.position:F2}" : ""));
            bot.CombatEnabled = bot.UseKits = true;
        }

        // ================================================================ scenario "door-return"

        /// <summary>
        /// A player who turns round in the first doorway, before its door has closed. Finding G01 of the release audit: the
        /// record of the used passage stayed and no later chapter could load.
        /// </summary>
        private IEnumerator DoorReturnScenario()
        {
            report.Info("=== scenario door-return: back through the door that is still open, on again, and into the chapter after that");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                npcs.RemoveEnemies("this scenario walks through doors");
                yield return WaitForTitle();
                ChapterExit exit = ActiveExit();
                string next = exit.NextScene;
                CompleteUntilExit(chapter);
                ChapterStreamer.Preload(next);
                yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                // The landing in front of the roof door is short.
                float room = chapter == "ForgottenCity" ? 9f : chapter == "SilentHospital" ? 6.5f : 5.9f;
                StandBefore(exit, room);
                yield return SettleView();
                Vector3 origin = exit.PassageOrigin, forward = exit.PassageForward;
                int before = sceneLoads;
                float deadline = Time.realtimeSinceStartup + 40f;
                bot.Motor.ScriptedMove = Vector2.up;
                while (sceneLoads == before && Time.realtimeSinceStartup < deadline && bot.Alive)
                {
                    SteerAlong(origin, forward, 2.5f);
                    yield return null;
                }
                bool entered = ChapterStreamer.Current == next && ChapterStreamer.IsStreaming;
                // Step back at once without turning (S): the camera is only 0.6 m past the door, so this reaches the
                // doorway while the leaf still closes and holds it open.
                float backed = 0f;
                bool reopened = false;
                bot.Camera.SetLook(exit.PassageYaw, 6f);
                deadline = Time.realtimeSinceStartup + 30f;
                while (Time.realtimeSinceStartup < deadline && bot.Alive && ChapterStreamer.IsStreaming)
                {
                    backed = Mathf.Min(backed, Vector3.Dot(bot.Position - origin, forward));
                    bot.Motor.ScriptedMove = backed > -4.5f ? Vector2.down : Vector2.zero;
                    reopened |= ChapterStreamer.Current == chapter;
                    yield return null;
                }
                bot.Stop();
                yield return WaitSeconds(1f);
                report.Check(entered && ChapterStreamer.Current == chapter && ChapterStreamer.Frontier == next, "went in and straight back through the open door",
                    $"entered {entered}, back out {reopened}, now in {ChapterStreamer.Current}, frontier {ChapterStreamer.Frontier}, {-backed:F1} m before the door", E2EEvidence.InputBypass);
                report.Check(OnlyAwake(chapter) && ChapterStreamer.PreloadingScene == null, "the chapter behind the door sleeps and its first passage is settled",
                    $"{string.Join(" ", ChapterScene.Loaded.Select(c => $"{c.Name}={(c.IsAwake ? "awake" : "asleep")}"))}, waiting for {ChapterStreamer.PreloadingScene ?? "nothing"}");
                watch = null;
                if (ChapterStreamer.Current != chapter) continue;

                yield return StandAtDoor(true, room);
                bot.Health.RestoreCurrent(bot.Health.Maximum);
                yield return WalkKnownDoor(true);
                report.Check(ChapterStreamer.Current == next, "walked on again", ChapterStreamer.Current);
                if (next == "LastSignal" || ChapterStreamer.Current != next) continue;

                exit = ActiveExit();
                CompleteUntilExit(next);
                yield return WaitFrames(3);
                bot.Health.RestoreCurrent(bot.Health.Maximum);
                StandBefore(exit, next == "SilentHospital" ? 6.5f : 5.9f);
                bot.Stop();
                yield return WaitReal(() => ChapterStreamer.PreloadingScene == exit.NextScene && ChapterStreamer.IsPreloadReady, 20f);
                bool ready = ChapterStreamer.PreloadingScene == exit.NextScene && ChapterStreamer.IsPreloadReady || ChapterStreamer.IsOpen(exit);
                report.Check(ready, "the chapter after that loads when its door is reached", $"wanted {exit.NextScene}, streamer holds {ChapterStreamer.PreloadingScene ?? "nothing"}");
                if (!ready) continue;
                before = sceneLoads;
                string after = exit.NextScene;
                bot.Health.RestoreCurrent(bot.Health.Maximum);
                yield return WalkThrough(exit);
                report.Check(ChapterStreamer.Current == after && sceneLoads == before + 1, "and its door leads on", ChapterStreamer.Current, E2EEvidence.InputBypass);
                watch = null;
            }
            bot.CombatEnabled = true;
        }

        /// <summary>Turns the view along the middle line of a doorway. Returns the metres past the door.</summary>
        private float SteerAlong(Vector3 origin, Vector3 forward, float ahead)
        {
            float depth = Vector3.Dot(bot.Position - origin, forward);
            Vector3 goal = origin + forward * (depth + ahead) - bot.Position;
            bot.Camera.SetLook(Mathf.MoveTowardsAngle(bot.Camera.Yaw, Mathf.Atan2(goal.x, goal.z) * Mathf.Rad2Deg, 200f * Time.deltaTime), 6f);
            return depth;
        }

        // ================================================================ scenario "double-load"

        /// <summary>Finding L01 of the release audit: a second click while the picture fades to the main menu.</summary>
        private IEnumerator DoubleLoadScenario()
        {
            report.Info("=== scenario double-load: Restart Chapter clicked while the game already leaves for the main menu");
            foreach (bool afterDeath in new[] { false, true })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene("SilentHospital");
                if (!bot.Bind()) { Abort("player present", "SilentHospital"); yield break; }
                bot.CombatEnabled = false;
                npcs.RemoveEnemies("this scenario clicks buttons");
                yield return WaitForTitle();
                var session = FindFirstObjectByType<GameSession>();
                var hud = FindFirstObjectByType<SessionHud>();
                if (afterDeath) bot.Health.ApplyDamage(bot.Health.Maximum);
                else session.Pause();
                yield return WaitReal(() => afterDeath ? hud.EndScreenOpen : hud.PauseMenuOpen, 5f);
                yield return WaitFrames(20);
                int before = sceneLoads;
                report.Intervention(E2EEvidence.ApiProbe, "click Main Menu, then Restart Chapter within the fade, through the buttons' own events");
                (afterDeath ? hud.EndMainMenuButton : hud.MainMenuButton).onClick.Invoke();
                yield return WaitFrames(4);
                bool fading = SceneFlow.IsTransitioning && sceneLoads == before;
                (afterDeath ? hud.EndRestartButton : hud.RestartButton).onClick.Invoke();
                yield return WaitReal(() => !SceneFlow.IsTransitioning, 20f);
                yield return WaitFrames(30);
                report.Check(fading && sceneLoads == before + 1 && SceneManager.GetActiveScene().name == SceneFlow.MainMenuScene && !SceneFlow.IsTransitioning &&
                    Time.timeScale == 1f && !AudioListener.pause, afterDeath ? "end screen: one click, one load" : "pause menu: one click, one load",
                    $"{sceneLoads - before} loads, now in {SceneManager.GetActiveScene().name}", E2EEvidence.ApiProbe);
            }
            ChapterCarryOver.Clear();
            yield return LoadScene("SilentHospital");
            bool again = bot.Bind();
            var fresh = FindFirstObjectByType<GameSession>();
            yield return WaitForTitle();
            int loads = sceneLoads;
            fresh.Restart();
            for (int i = 0; i < 900 && sceneLoads == loads; i++) yield return null;
            yield return WaitFrames(5);
            report.Check(again && sceneLoads == loads + 1 && bot.Bind() && FindFirstObjectByType<GameSession>().IsPlaying, "a normal restart works as before", $"{sceneLoads - loads} loads");
            bot.CombatEnabled = true;
        }

        // ================================================================ scenario "lamps"

        /// <summary>The lamp that turns green belongs to the thing the player has just used.</summary>
        private IEnumerator LampScenario()
        {
            report.Info("=== scenario lamps: every switch with an indicator lamp shows it where the player stands");
            int seen = 0;
            foreach (string chapter in ChapterOrder)
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var lamp = (Renderer)Get(device, "indicator");
                    if (!lamp) continue;
                    seen++;
                    float away = Mathf.Sqrt(lamp.bounds.SqrDistance(device.GetComponent<Collider>().bounds.center));
                    report.Check(away < 1.5f && lamp.enabled && lamp.gameObject.activeInHierarchy, "the lamp is at its switch", $"{chapter} {device.name}: {away:F1} m");
                }
            }
            report.Check(seen > 0, "switches with a lamp found", seen.ToString());
        }
    }
}
#endif
