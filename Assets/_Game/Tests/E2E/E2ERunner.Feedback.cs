#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// INSTRUCTOR-FEEDBACK-PRODUCTION-01. "feedback": the small health line in the upper right, no health bars over
    /// enemies, no place names, and how fast the Listener really runs. "power": lamps of one chapter that follow the
    /// generator of another, over doors, sleep, restart and a new game.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static readonly string[] ChapterNames = { "CHAPTER ", "FORGOTTEN CITY", "SILENT HOSPITAL", "AWAKENING", "THE LAST SIGNAL" };

        /// <summary>Every text of the play screen that names a chapter or the place the player is in. Must be empty.</summary>
        private static string[] PlaceNames()
        {
            GameObject player = GameObject.FindWithTag("Player");
            string here = player && ChapterStreamer.Current != null ? WorldAreas.At(ChapterStreamer.Current, player.transform.position) : null;
            return FindObjectsByType<SessionHud>(FindObjectsSortMode.None).Cast<Component>()
                .Concat(FindObjectsByType<SandboxHud>(FindObjectsSortMode.None))
                .SelectMany(hud => hud.GetComponentsInChildren<Text>()).Where(t => t.isActiveAndEnabled).Select(t => t.text)
                .Where(t => ChapterNames.Any(n => t.Contains(n, StringComparison.Ordinal)) || t == here).ToArray();
        }

        private static int BarsInScene() => FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Count(c => c.renderMode == RenderMode.WorldSpace && c.name.StartsWith("HealthBar_", StringComparison.Ordinal));

        private IEnumerator FeedbackScenario()
        {
            report.Info($"=== scenario feedback: health line, health bars, place names and Listener speed at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            UnityEngine.Random.InitState(5);
            yield return LoadScene("LastSignal");
            if (!bot.Bind()) { Abort("player present", "LastSignal"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.Quiet = quietObservers = true;
            FindNpcPrefabs();
            yield return WaitForTitle();
            Put(OpenRoof, 180f);
            bot.Camera.SetLook(180f, 4f);
            yield return WaitSeconds(0.5f);

            // The health line.
            var hud = FindFirstObjectByType<SandboxHud>();
            Rect line = ScreenRect(hud.Vitals);
            report.Check(line.xMin > Screen.width * 0.75f && line.yMin > Screen.height * 0.88f && FitsScreen(hud.Vitals), "health stands in the upper right corner", $"{line} of {Screen.width}x{Screen.height}");
            report.Check(line.width < Screen.width * 0.15f && line.height < Screen.height * 0.04f, "and is small", $"{line.width / Screen.width:P1} x {line.height / Screen.height:P1} of the picture");
            var fill = (Image)Get(hud, "healthFill");
            var edge = (Image)Get(hud, "damageVignette");
            Color well = fill.color;
            report.Check(hud.HealthDisplay == "100" && edge.color.a < 0.01f, "unhurt: full line, clear picture", $"{hud.HealthDisplay}, red edge {edge.color.a:F2}");
            yield return Picture("feedback-health-full");
            bot.Health.ApplyDamage(45);
            yield return WaitFrames(3);
            report.Check(hud.HealthDisplay == "55" && Mathf.Abs(fill.rectTransform.anchorMax.x - 0.55f) < 0.01f && fill.color == well && edge.color.a > 0.2f, "a hit shortens the line and flashes the edge",
                $"{hud.HealthDisplay}, line {fill.rectTransform.anchorMax.x:P0}, red edge {edge.color.a:F2}");
            yield return Picture("feedback-health-hit");
            bot.Health.ApplyDamage(35);
            yield return WaitSeconds(1.2f);
            float least = 1f, most = 0f;
            for (int i = 0; i < 120; i++)
            {
                yield return null;
                least = Mathf.Min(least, edge.color.a);
                most = Mathf.Max(most, edge.color.a);
            }
            report.Check(hud.HealthDisplay == "20" && fill.color != well && fill.color.r > fill.color.g * 2f && least > 0.05f && most - least > 0.1f, "low health is red and beats",
                $"{hud.HealthDisplay}, colour {fill.color}, red edge {least:F2} to {most:F2}");
            yield return Picture("feedback-health-low");
            bot.Health.Heal(bot.Health.Maximum);
            yield return WaitSeconds(6f);
            report.Check(fill.color == well && edge.color.a < 0.01f && hud.Visible, "healed: calm again", $"red edge {edge.color.a:F2}");
            string[] places = PlaceNames();
            report.Check(places.Length == 0, "no chapter or place name on the play screen", string.Join(", ", places));

            // No bars, but the same damage as before.
            foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
            {
                NpcBrain npc = Place(prefab, OpenRoof + new Vector3(0.8f, 0f, -4.5f), 0f);
                yield return WaitFrames(12);
                Health body = npc.GetComponent<Health>();
                int before = body.Current;
                body.ApplyDamage(25);
                yield return WaitFrames(4);
                yield return Picture($"feedback-no-bar-{prefab.name}");
                bool hurt = body.Current == before - 25 && !npc.IsDead;
                body.ApplyDamage(body.Maximum);
                yield return WaitFrames(4);
                report.Check(BarsInScene() == 0 && hurt && npc.IsDead, "no health bar, health and death still work", $"{prefab.name}: bars {BarsInScene()}, {before} -> {before - 25}, dead {npc.IsDead}", E2EEvidence.ApiProbe);
                yield return ClearPlaced();
            }

            yield return ListenerPace();
            npcs.Quiet = quietObservers = false;
            bot.CombatEnabled = bot.UseKits = true;
        }

        /// <summary>Speeds as walked on the roof, not as written in the file.</summary>
        private IEnumerator ListenerPace()
        {
            float crouch = (float)Get(bot.Motor, "crouchSpeed"), walk = (float)Get(bot.Motor, "walkSpeed"), sprint = (float)Get(bot.Motor, "sprintSpeed");
            var top = new Dictionary<string, float>();
            foreach (NpcBrain prefab in new[] { runnerPrefab, listenerPrefab })
            {
                NpcConfig file = prefab.Config;
                // A noise far away: the way there is Investigate. The player stands out of sight.
                Put(BehindRelay);
                NpcBrain npc = Place(prefab, new Vector3(9f, 12f, 12.5f), 270f);
                yield return WaitFrames(10);
                SoundBus.Publish(new Vector3(-10f, 12f, 12.5f), 25f, SoundKind.BottleImpact, null);
                float investigated = 0f;
                for (int i = 0; i < 150; i++)
                {
                    yield return null;
                    if (npc.State == NpcState.Investigate) investigated = Mathf.Max(investigated, npc.GetComponent<NavMeshAgent>().velocity.magnitude);
                }
                yield return ClearPlaced();
                // The player in plain sight 6 m ahead who then runs away.
                Put(new Vector3(-1f, 12f, 12.5f));
                bot.Camera.SetLook(270f, 0f);
                npc = Place(prefab, new Vector3(5f, 12f, 12.5f), 270f);
                float chased = 0f, gap = 0f;
                for (int i = 0; i < 130; i++)
                {
                    yield return null;
                    if (npc.State != NpcState.Chase) continue;
                    bot.Motor.ScriptedMove = Vector2.up;
                    bot.Motor.ScriptedSprint = true;
                    chased = Mathf.Max(chased, npc.GetComponent<NavMeshAgent>().velocity.magnitude);
                    if (bot.Position.x < -13f) break;
                }
                gap = E2EPlayerBot.Flat(npc.transform.position - bot.Position);
                bot.Stop();
                bot.Motor.ScriptedSprint = false;
                yield return ClearPlaced();
                top[prefab.name + " investigate"] = investigated;
                top[prefab.name + " chase"] = chased;
                report.Info($"PACE\t{prefab.name}\tpatrol {file.PatrolSpeed:F2}\tinvestigate {file.InvestigateSpeed:F2}, walked {investigated:F2}\tchase {file.ChaseSpeed:F2}, walked {chased:F2}\tgap to a sprinting player at the end {gap:F1} m");
                report.Check(Mathf.Abs(investigated - file.InvestigateSpeed) < 0.15f && Mathf.Abs(chased - file.ChaseSpeed) < 0.15f, "it really moves at the speed of its file",
                    $"{prefab.name}: investigate {investigated:F2}, chase {chased:F2}", E2EEvidence.ApiProbe);
            }
            NpcConfig runner = runnerPrefab.Config, listener = listenerPrefab.Config;
            report.Check(listener.PatrolSpeed < runner.PatrolSpeed && listener.InvestigateSpeed < runner.InvestigateSpeed && listener.ChaseSpeed <= runner.ChaseSpeed - 1f,
                "the Listener stays the slower enemy in every state", $"{listener.PatrolSpeed}/{runner.PatrolSpeed}, {listener.InvestigateSpeed}/{runner.InvestigateSpeed}, {listener.ChaseSpeed}/{runner.ChaseSpeed}");
            report.Check(listener.PatrolSpeed < crouch && listener.InvestigateSpeed < walk && listener.ChaseSpeed <= sprint - 0.75f,
                "sneaking keeps up with its patrol, walking with its search, and sprinting escapes it", $"player crouch {crouch}, walk {walk}, sprint {sprint}");
        }

        /// <summary>
        /// The one place where the picture used to go dark: walking up to the shut door between hospital and city from the
        /// inside. The same measured walk is part of "passages"; here it takes half a minute and leaves pictures.
        /// </summary>
        private IEnumerator DoorwayScenario()
        {
            report.Info("=== scenario doorway: from the city into the hospital and back, brightness on every frame");
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = false;
            yield return WaitFrames(3);
            npcs.RemoveEnemies("nothing may move in the measured picture");
            passageImages = Path.Combine(PictureFolder, "doorway");
            CompleteUntilExit("ForgottenCity");
            yield return FirstWalk("ForgottenCity", 9f);
            passageLog = passageImages + "-back-frames.csv";
            bool walking = true;
            IEnumerator Walk()
            {
                yield return WalkKnownDoor(false);
                walking = false;
            }
            StartCoroutine(Walk());
            for (int i = 0; walking && i < 1200; i++)
            {
                if (i % 5 == 0 && ChapterStreamer.Current == "SilentHospital" && ChapterStreamer.IsStreaming)
                    ScreenCapture.CaptureScreenshot(Path.Combine(PictureFolder, $"doorway-{i:000}.png"));
                yield return null;
            }
            passageImages = passageLog = null;
            bot.CombatEnabled = true;
        }

        // ================================================================ scenario "power"

        private const string PowerScene = "SilentHospital";
        private PowerVisuals fixture;
        private Material fixtureGlow;

        // A stand-in for the hospital package: one model with a glowing material and one lamp per group, near the way to
        // Awakening. It is added whenever the hospital is loaded, before the chapter reads its lights, as authored parts are.
        private void AddPowerFixture(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != PowerScene) return;
            ChapterScene chapter = ChapterScene.Find(PowerScene);
            ChapterExit exit = chapter ? chapter.Exit : null;
            if (!exit) return;
            fixtureGlow = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(true)).SelectMany(r => r.sharedMaterials)
                .FirstOrDefault(m => m && m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") && m.GetColor("_EmissionColor").maxColorComponent > 0.1f);
            var root = new GameObject("HospitalPower (test)");
            root.SetActive(false);
            root.transform.SetParent(exit.transform.root, false);
            Vector3 side = Vector3.Cross(Vector3.up, exit.PassageForward);
            string[] groups = { "LIGHT_AlwaysOn", "LIGHT_GeneratorPowered", "LIGHT_Emergency", "LIGHT_Broken", "EMISSIVE_GeneratorPowered" };
            for (int i = 0; i < groups.Length; i++)
            {
                Transform group = new GameObject(groups[i]).transform;
                group.SetParent(root.transform, false);
                group.position = exit.PassageOrigin - exit.PassageForward * 1.2f + side * (0.5f * (i - 2)) + Vector3.up * 1.9f;
                GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(model.GetComponent<Collider>());
                model.name = "Model";
                model.transform.SetParent(group, false);
                model.transform.localScale = Vector3.one * 0.25f;
                if (fixtureGlow) model.GetComponent<Renderer>().sharedMaterial = fixtureGlow;
                if (groups[i].StartsWith("EMISSIVE")) continue;
                Light lamp = new GameObject("Lamp").AddComponent<Light>();
                lamp.transform.SetParent(group, false);
                lamp.intensity = 1.5f;
                lamp.range = 3f;
            }
            fixture = root.AddComponent<PowerVisuals>();
            root.SetActive(true);
        }

        private void CheckPower(bool on, string when)
        {
            if (!fixture || ChapterStreamer.Current != PowerScene) { report.Fail("power visuals present " + when, ChapterStreamer.Current); return; }
            Light Lamp(string group) => fixture.transform.Find(group + "/Lamp").GetComponent<Light>();
            Renderer Model(string group) => fixture.transform.Find(group + "/Model").GetComponent<Renderer>();
            bool Lit(string group) => Lamp(group).isActiveAndEnabled && Lamp(group).intensity > 1.4f;
            bool Out(string group) => !Lamp(group).isActiveAndEnabled;
            bool Dark(string group)
            {
                var block = new MaterialPropertyBlock();
                Model(group).GetPropertyBlock(block);
                return block.HasColor("_EmissionColor") && block.GetColor("_EmissionColor").maxColorComponent <= 0f;
            }
            string all = string.Join(", ", new[] { "LIGHT_AlwaysOn", "LIGHT_GeneratorPowered", "LIGHT_Emergency", "LIGHT_Broken" }
                .Select(g => $"{g} {(Lamp(g).isActiveAndEnabled ? Lamp(g).intensity.ToString("F1") : "off")}/{(Dark(g) ? "dark" : "glows")}"));
            bool lamps = Lit("LIGHT_AlwaysOn") && Out("LIGHT_Broken") && (on ? Lit("LIGHT_GeneratorPowered") && Lit("LIGHT_Emergency") : Out("LIGHT_GeneratorPowered") && Out("LIGHT_Emergency"));
            bool glow = !Dark("LIGHT_AlwaysOn") && Dark("LIGHT_Broken") && Dark("LIGHT_GeneratorPowered") == !on && Dark("LIGHT_Emergency") == !on && Dark("EMISSIVE_GeneratorPowered") == !on;
            bool models = fixture.GetComponentsInChildren<Renderer>().Count(r => r.enabled) == 5 &&
                fixture.GetComponentsInChildren<Renderer>().All(r => ReferenceEquals(r.sharedMaterial, fixtureGlow));
            report.Check(fixture.IsPowered == on && lamps && glow, $"hospital {(on ? "with" : "without")} power {when}", all);
            report.Check(models && fixtureGlow, "fixtures stay visible and no material was copied", $"{when}: {fixture.GetComponentsInChildren<Renderer>().Length} models");
        }

        private IEnumerator RestartChapter(string chapter)
        {
            report.Intervention(E2EEvidence.ApiProbe, $"restart {chapter}");
            int before = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++) yield return null;
            yield return WaitFrames(5);
            Unshield();
            bool bound = bot.Bind();
            if (bound) Shield();
            bot.CombatEnabled = false;
            report.Check(bound && ChapterStreamer.Current == chapter && ChapterScene.Loaded.Count == 1, "only the restarted chapter is loaded", ChapterStreamer.Current);
            yield return WaitReal(() => ScreenFader.Alpha <= 0f, 10f);
        }

        /// <summary>From somewhere in Awakening back into the hospital.</summary>
        private IEnumerator BackToHospital()
        {
            yield return StandAtDoor(false, 6.2f);
            yield return BackOff(9f);
            yield return WalkKnownDoor(false);
            yield return WaitReal(() => !ChapterStreamer.IsStreaming && !ChapterGradeFade.IsRunning, 15f);
            yield return WaitFrames(5);
        }

        private IEnumerator SwitchGeneratorOn()
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            ObjectiveSwitch generator = FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None).First(s => s.EventId == "aw_generator");
            while (objectives.Current is { } step && step.Id != generator.EventId)
                if (step.Kind == ObjectiveSequence.Kind.CollectItem) bot.Inventory.TryAddQuestItem(step.Id);
                else objectives.Report(step.Id);
            yield return StartGenerator(generator);
            report.Check(generator.IsActivated && WorldState.IsSet(WorldState.KeyOfEvent("Awakening", "aw_generator")), "the generator runs and its one state says so", generator.EventId);
            yield return WaitSeconds(1f);
        }

        private IEnumerator PowerScenario()
        {
            report.Info("=== scenario power: hospital lamps follow the generator of Awakening over doors, sleep, restart and a new game. The lamps are test parts");
            SceneManager.sceneLoaded += AddPowerFixture;
            ChapterCarryOver.Clear();
            yield return LoadScene(PowerScene);
            if (!bot.Bind()) { Abort("player present", PowerScene); yield break; }
            bot.CombatEnabled = false;
            Shield();
            yield return WaitForTitle();
            CheckPower(false, "at the start");

            CompleteWithDevices(PowerScene);
            CheckPower(false, "after the hospital's own fuse panel");
            yield return FirstWalk(PowerScene, 6.5f);
            yield return WalkKnownDoor(false);
            yield return WaitReal(() => !ChapterStreamer.IsStreaming && !ChapterGradeFade.IsRunning, 15f);
            yield return WaitFrames(5);
            CheckPower(false, "on the way back before the generator");
            yield return Picture("power-off");
            yield return WalkKnownDoor(true);

            yield return SwitchGeneratorOn();
            CheckAsleep(PowerScene);
            yield return BackToHospital();
            CheckPower(true, "after the generator, woken from sleep");
            yield return Picture("power-on");
            yield return WalkKnownDoor(true);
            CheckAsleep(PowerScene);

            yield return RestartChapter("Awakening");
            yield return BackToHospital();
            CheckPower(false, "after a restart that took the generator back");
            yield return WalkKnownDoor(true);

            yield return SwitchGeneratorOn();
            CompleteWithDevices("Awakening");
            yield return FirstWalk("Awakening", 5.9f);
            yield return RestartChapter("LastSignal");
            yield return StandAtDoor(false, 6.2f);
            yield return WalkKnownDoor(false);
            yield return BackToHospital();
            CheckPower(true, "loaded again after a restart on the roof");

            report.Intervention(E2EEvidence.ApiProbe, "new game");
            Unshield();
            ChapterCarryOver.Clear();
            yield return LoadScene(PowerScene);
            bot.Bind();
            yield return WaitForTitle();
            CheckPower(false, "in a new game");
            SceneManager.sceneLoaded -= AddPowerFixture;
            bot.CombatEnabled = true;
        }
    }
}
#endif
