#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>Scenario "free-look": holding CTRL turns only the camera. Virtual keyboard and mouse, real player actions.</summary>
        private IEnumerator FreeLookScenario()
        {
            report.Info("=== scenario free-look: the camera looks around while the player keeps the heading");
            yield return RoofWithoutEnemies("this scenario watches the camera");
            if (aborted) yield break;
            Camera view = Camera.main;
            float ViewOff() => Mathf.Abs(Mathf.DeltaAngle(view.transform.eulerAngles.y, bot.Camera.Yaw));
            bot.Inventory.RestoreState(20, 5, 0, 3, true, null, true, WeaponSlot.None);
            bot.Inventory.TryEquip(WeaponSlot.Pistol);
            Transform held = bot.Camera.CameraTarget.Find("WeaponPivot");
            var hud = FindFirstObjectByType<SandboxHud>();
            bool Cross() => hud.GetComponentsInChildren<UnityEngine.UI.Image>(true).Any(i => i.name == "Cross_Up" && i.isActiveAndEnabled);

            IEnumerator Look(int frames, float perFrame, params Key[] keys)
            {
                for (int i = 0; i < frames; i++)
                {
                    input.Hold(keys);
                    input.MoveMouse(new Vector2(perFrame, 0f));
                    yield return null;
                }
                input.MoveMouse(Vector2.zero);
            }

            // ---------- walking straight on while looking to the side
            Put(OpenRoof, 0f);
            bot.Camera.SetLook(0f, 5f);
            yield return WaitFrames(30);
            report.Check(!bot.Camera.FreeLooking && ViewOff() < 1f && Cross(), "without the key the camera is on the heading", $"{ViewOff():F2} deg off", E2EEvidence.VirtualAction);
            bot.Motor.ScriptedMove = null;
            input.Hold(Key.W);
            yield return WaitFrames(25);
            Vector3 walked = bot.Motor.PlanarVelocity;
            Quaternion heldTurn = held ? held.localRotation : Quaternion.identity;
            float yaw = bot.Camera.Yaw, turned = 0f, drift = 0f, change = 0f;
            for (int i = 0; i < 40; i++)
            {
                input.Hold(Key.W, Key.LeftCtrl);
                input.MoveMouse(new Vector2(40f, 0f));
                yield return null;
                turned = Mathf.Max(turned, ViewOff());
                drift = Mathf.Max(drift, Vector3.Angle(walked, bot.Motor.PlanarVelocity));
                change = Mathf.Max(change, Mathf.Abs(Mathf.DeltaAngle(yaw, bot.Camera.Yaw)));
            }
            input.MoveMouse(Vector2.zero);
            yield return WaitFrames(3);
            report.Check(walked.magnitude > 2f && turned > 60f, "holding CTRL turns the camera", $"up to {turned:F0} deg beside the heading, walking {walked.magnitude:F1} m/s", E2EEvidence.VirtualAction);
            report.Check(drift < 2f && change < 0.01f, "the player walks straight on", $"direction changed {drift:F2} deg, heading {change:F3} deg", E2EEvidence.VirtualAction);
            report.Check(!held || Quaternion.Angle(heldTurn, held.localRotation) < 6f, "the pistol stays with the player", held ? $"{Quaternion.Angle(heldTurn, held.localRotation):F1} deg" : "no pivot");
            report.Check(bot.Interactor.GetTarget() == null && !Cross(), "no crosshair and no interaction meanwhile");
            yield return Picture("free-look");
            input.Hold(Key.W);
            yield return WaitSeconds(0.6f);
            report.Check(!bot.Camera.FreeLooking && ViewOff() < 1f && Mathf.Abs(Mathf.DeltaAngle(yaw, bot.Camera.Yaw)) < 0.01f && Cross(),
                "letting go brings the camera back to the heading", $"{ViewOff():F2} deg off", E2EEvidence.VirtualAction);
            input.Hold();
            yield return WaitFrames(20);

            // ---------- attacking and aiming end it
            Put(OpenRoof, 0f);
            bot.Camera.SetLook(0f, 5f);
            yield return WaitFrames(10);
            yield return Look(30, 45f, Key.LeftCtrl);
            int rounds = bot.Inventory.Ammo;
            float before = ViewOff();
            input.MoveMouse(Vector2.zero, true);
            yield return null;
            input.MoveMouse(Vector2.zero);
            yield return WaitFrames(3);
            report.Check(before > 45f && bot.Inventory.Ammo == rounds, "a click while looking elsewhere fires nothing", $"camera {before:F0} deg beside the heading, {rounds} -> {bot.Inventory.Ammo} rounds", E2EEvidence.VirtualAction);
            yield return WaitSeconds(0.6f);
            report.Check(!bot.Camera.FreeLooking && ViewOff() < 1f, "it brings the view back although CTRL is still down", $"{ViewOff():F2} deg off", E2EEvidence.VirtualAction);
            input.MoveMouse(Vector2.zero, true);
            yield return null;
            input.MoveMouse(Vector2.zero);
            yield return WaitFrames(5);
            report.Check(bot.Inventory.Ammo == rounds - 1, "the next click fires", $"{rounds} -> {bot.Inventory.Ammo}", E2EEvidence.VirtualAction);
            input.Hold();
            yield return WaitSeconds(0.6f);

            yield return Look(30, -45f, Key.LeftCtrl);
            before = ViewOff();
            input.HoldAim(true);
            yield return WaitSeconds(0.6f);
            report.Check(before > 45f && bot.Camera.IsAiming && !bot.Camera.FreeLooking && ViewOff() < 1f, "aiming brings the view back", $"{before:F0} -> {ViewOff():F2} deg", E2EEvidence.VirtualAction);
            input.HoldAim(false);
            input.Hold();
            yield return WaitSeconds(0.4f);

            // ---------- crouch, sprint and the developer keys are separate from it
            Put(OpenRoof, 0f);
            bot.Motor.ScriptedMove = null; // Put stops the scripted feet, and those would overrule the keys
            input.Hold(Key.W, Key.LeftShift, Key.LeftCtrl);
            yield return WaitFrames(25);
            report.Check(bot.Motor.IsSprinting, "sprinting works while the key is down", $"{bot.Motor.PlanarSpeed:F1} m/s", E2EEvidence.VirtualAction);
            input.Hold();
            yield return WaitFrames(20);

            // ---------- rounds in plain sight carry a mark, those out of sight do not
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital" })
            {
                yield return LoadScene(chapter);
                if (!bot.Bind()) continue;
                yield return WaitForTitle();
                bot.CombatEnabled = false;
                npcs.RemoveEnemies("this scenario looks for rounds");
                var session = FindFirstObjectByType<SessionHud>();
                Pickup box = ChapterPickups().Where(p => p.isActiveAndEnabled && p.HoldsAmmo && !OpenableContainer.Of(p)).OrderBy(p => PathOf(p)).FirstOrDefault();
                if (!box || !session) { report.Fail("ammo box present", chapter); continue; }
                bool seen = false;
                int stood = 0;
                for (int way = 0; way < 36 && !seen; way++)
                {
                    Vector3 from = box.transform.position + Quaternion.Euler(0f, way * 30f, 0f) * Vector3.forward * (way < 12 ? 5f : way < 24 ? 3f : 2f);
                    // The box may lie on a counter: the floor is looked for below it, but still not more than 1 m to the side.
                    if (!UnityEngine.AI.NavMesh.SamplePosition(from, out var place, 1f, UnityEngine.AI.NavMesh.AllAreas) &&
                        (!UnityEngine.AI.NavMesh.SamplePosition(from + Vector3.down * 1.5f, out place, 1f, UnityEngine.AI.NavMesh.AllAreas) || place.position.y > from.y)) continue;
                    if (Physics.Linecast(place.position + Vector3.up * 1.6f, box.transform.position + Vector3.up * 0.2f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    stood++;
                    bot.Motor.Teleport(place.position + Vector3.up * 0.05f, 0f);
                    bot.Inventory.RestoreState(5, 5, 0, 0, false, null, true, WeaponSlot.None);
                    for (int i = 0; i < 40; i++) { bot.AimAt(box.transform.position); yield return null; }
                    bool early = session.MarkedAmmo;
                    bot.Inventory.RestoreState(5, 5, 0, 0, true, null, true, WeaponSlot.None);
                    for (int i = 0; i < 100 && !seen; i++) { bot.AimAt(box.transform.position); yield return null; seen = session.MarkedAmmo == box; }
                    if (seen) report.Check(!early, $"{chapter}: rounds are marked only once the pistol is found", box.name);
                }
                report.Check(seen, $"{chapter}: rounds in sight are marked", $"{box.name}, {stood} places with a free line", E2EEvidence.InputBypass);
                yield return Picture("ammo-mark-" + chapter);
                bot.Camera.SetLook(bot.Camera.Yaw + 180f, 0f);
                yield return WaitSeconds(0.6f);
                report.Check(session.MarkedAmmo != box, $"{chapter}: no mark for rounds behind the camera");
            }
        }
    }
}
#endif
