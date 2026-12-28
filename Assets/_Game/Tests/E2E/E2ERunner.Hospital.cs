#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// HOSPITAL-RUNNER-PRODUCTION-INTEGRATION-01. "hospital-power": the lamps and glowing models of the Silent Hospital
    /// package themselves, on both circuits (fuse panel F1 and the generator of Awakening), over doors, sleep, restart
    /// and a new game. Scenario "power" stays as it is; it proves the same rules with its own test parts.
    /// </summary>
    public sealed partial class E2ERunner
    {
        // What the package's light list and glow list hold. Its broken lamps are places without a light component.
        private static readonly (string group, int lamps)[] HospitalLamps =
            { ("LIGHT_AlwaysOn", 22), ("LIGHT_Battery", 5), ("LIGHT_F1Powered", 9), ("LIGHT_GeneratorPowered", 17), ("LIGHT_Broken", 0) };
        private static readonly (string material, int models)[] HospitalGlow =
            { ("M_EMISSIVE_Battery_Lamp", 5), ("M_EMISSIVE_F1Powered_Red", 9), ("M_EMISSIVE_GeneratorPowered_Lamp", 14), ("M_EMISSIVE_GeneratorPowered_Screen", 26) };

        private static readonly (string name, Vector3 from, Vector3 to)[] HospitalViews =
        {
            ("reception", new Vector3(4f, 5.7f, 9f), new Vector3(4f, 5.5f, 20f)),
            ("reception-west", new Vector3(13f, 5.8f, 12f), new Vector3(-6f, 5.2f, 19f)),
            ("ground-corridor", new Vector3(4f, 5.7f, 24f), new Vector3(4f, 5.4f, 42f)),
            ("electrical", new Vector3(21.2f, 9.7f, 36.2f), new Vector3(25f, 9.2f, 38.8f)),
            ("clinic", new Vector3(4f, 9.7f, 42f), new Vector3(4f, 9.3f, 28f)),
            ("service-lobby", new Vector3(23f, 9.7f, 43.5f), new Vector3(24f, 9.4f, 50.6f))
        };

        private static string HospitalGroupOf(Transform lamp)
        {
            for (Transform t = lamp; t; t = t.parent)
                foreach ((string group, int _) in HospitalLamps)
                    if (t.name.StartsWith(group, StringComparison.Ordinal))
                        return group;
            return "";
        }

        private void CheckHospitalPower(bool panel, bool generator, string when)
        {
            ChapterScene chapter = ChapterScene.Find(PowerScene);
            PowerVisuals power = chapter && ChapterStreamer.Current == PowerScene
                ? chapter.gameObject.scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PowerVisuals>(true)).SingleOrDefault() : null;
            if (!power) { report.Fail("one hospital power " + when, ChapterStreamer.Current); return; }

            var shown = new List<string>();
            bool lampsRight = true;
            var lamps = power.GetComponentsInChildren<Light>(true).GroupBy(l => HospitalGroupOf(l.transform)).ToDictionary(g => g.Key, g => g.ToArray());
            foreach ((string group, int count) in HospitalLamps)
            {
                lamps.TryGetValue(group, out Light[] all);
                all ??= Array.Empty<Light>();
                int lit = all.Count(l => l.isActiveAndEnabled && l.intensity > 0.01f);
                int expected = group switch { "LIGHT_F1Powered" => panel ? count : 0, "LIGHT_GeneratorPowered" => generator ? count : 0, "LIGHT_Broken" => 0, _ => count };
                lampsRight &= all.Length == count && lit == expected;
                shown.Add($"{group} {lit}/{all.Length}");
            }

            var block = new MaterialPropertyBlock();
            var glowing = new Dictionary<string, HashSet<Transform>>();
            var dark = new Dictionary<string, HashSet<Transform>>();
            foreach (Renderer model in chapter.gameObject.scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true)))
            {
                Material[] slots = model.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (!slots[i] || !slots[i].name.StartsWith("M_EMISSIVE_", StringComparison.Ordinal)) continue;
                    model.GetPropertyBlock(block, i);
                    bool off = block.HasColor("_EmissionColor") && block.GetColor("_EmissionColor").maxColorComponent <= 0f;
                    bool lit = !off && slots[i].IsKeywordEnabled("_EMISSION") && slots[i].GetColor("_EmissionColor").maxColorComponent > 0.1f;
                    var set = lit ? glowing : dark;
                    if (!set.TryGetValue(slots[i].name, out HashSet<Transform> models)) set[slots[i].name] = models = new HashSet<Transform>();
                    LODGroup fixture = model.GetComponentInParent<LODGroup>();
                    models.Add(fixture ? fixture.transform : model.transform);
                }
            }
            bool glowRight = true;
            foreach ((string material, int count) in HospitalGlow)
            {
                int lit = glowing.TryGetValue(material, out HashSet<Transform> a) ? a.Count : 0, off = dark.TryGetValue(material, out HashSet<Transform> b) ? b.Count : 0;
                bool on = material.Contains("Battery") || (material.Contains("F1Powered") ? panel : generator);
                glowRight &= on ? lit >= count && off == 0 : lit == 0 && off >= count;
                shown.Add($"{material.Substring(11)} glows {lit}, dark {off}");
            }
            string all_ = string.Join(", ", shown);
            report.Check(power.IsPanelPowered == panel && power.IsPowered == generator && lampsRight, $"hospital lamps, F1 {(panel ? "on" : "off")}, generator {(generator ? "on" : "off")}: {when}", all_);
            report.Check(glowRight, $"hospital lamp housings and screens agree with the lamps: {when}", all_);
        }

        /// <summary>The same places for every state of the power, seen by the game's own camera.</summary>
        private IEnumerator HospitalPictures(string state)
        {
            Camera view = Camera.main;
            var brain = view.GetComponent<CinemachineBrain>();
            Vector3 at = view.transform.position;
            Quaternion facing = view.transform.rotation;
            brain.enabled = false;
            foreach ((string name, Vector3 from, Vector3 to) in HospitalViews)
            {
                view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
                yield return WaitFrames(8);
                yield return Picture($"hospital-{name}-{state}");
            }
            view.transform.SetPositionAndRotation(at, facing);
            brain.enabled = true;
            yield return WaitFrames(3);
        }

        // ================================================================ scenario "hospital-power"

        private IEnumerator HospitalPowerScenario()
        {
            report.Info("=== scenario hospital-power: the real lamps of the hospital follow its fuse panel and the generator of Awakening");
            ChapterCarryOver.Clear();
            yield return LoadScene(PowerScene);
            if (!bot.Bind()) { Abort("player present", PowerScene); yield break; }
            bot.CombatEnabled = false;
            Shield();
            yield return WaitForTitle();
            CheckHospitalPower(false, false, "at the start");
            yield return HospitalPictures("1-off");

            CompleteWithDevices(PowerScene);
            report.Check(WorldState.IsSet(WorldState.KeyOfEvent(PowerScene, "fh_panel")), "the fuse panel's one state says so", "fh_panel");
            CheckHospitalPower(true, false, "right after the fuse panel");
            yield return RestartChapter(PowerScene);
            CheckHospitalPower(false, false, "after a restart that took the fuse panel back");

            CompleteWithDevices(PowerScene);
            CheckHospitalPower(true, false, "after the fuse panel again");
            yield return HospitalPictures("2-F1");
            yield return FirstWalk(PowerScene, 6.5f);
            yield return WalkKnownDoor(false);
            yield return WaitReal(() => !ChapterStreamer.IsStreaming && !ChapterGradeFade.IsRunning, 15f);
            yield return WaitFrames(5);
            CheckHospitalPower(true, false, "on the way back before the generator");
            yield return WalkKnownDoor(true);

            yield return SwitchGeneratorOn();
            CheckAsleep(PowerScene);
            yield return BackToHospital();
            CheckHospitalPower(true, true, "after the generator, woken from sleep");
            yield return HospitalPictures("3-generator");
            yield return WalkKnownDoor(true);
            CheckAsleep(PowerScene);

            yield return RestartChapter("Awakening");
            yield return BackToHospital();
            CheckHospitalPower(true, false, "after a restart that took only the generator back");
            yield return WalkKnownDoor(true);

            yield return SwitchGeneratorOn();
            CompleteWithDevices("Awakening");
            yield return FirstWalk("Awakening", 5.9f);
            yield return RestartChapter("LastSignal");
            yield return StandAtDoor(false, 6.2f);
            yield return WalkKnownDoor(false);
            yield return BackToHospital();
            CheckHospitalPower(true, true, "loaded again after a restart on the roof");

            report.Intervention(E2EEvidence.ApiProbe, "new game");
            Unshield();
            ChapterCarryOver.Clear();
            yield return LoadScene(PowerScene);
            bot.Bind();
            yield return WaitForTitle();
            CheckHospitalPower(false, false, "in a new game");
            bot.CombatEnabled = true;
        }
    }
}
#endif
