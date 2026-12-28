#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        // 02 East stairhouse (cc1c5c5): the rear wall is 1.85 m north of the spawn and the partition 2.3 m east.
        // Facing south puts the rear wall behind the camera; facing east puts the partition in the line of fire.
        // The wave is idle.
        private IEnumerator CombatChecks()
        {
            report.Intervention(E2EEvidence.ApiProbe, "fresh LastSignal stairhouse, before radio activation");
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            yield return EnterChapter(null);
            if (aborted) yield break;
            var inventory = bot.Inventory;
            var weapon = bot.Weapon;
            var session = FindFirstObjectByType<GameSession>();
            var hud = FindFirstObjectByType<SandboxHud>();
            var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
            var feedback = weapon.GetComponent<WeaponFeedback>();
            var particles = weapon.GetComponentInChildren<ParticleSystem>();
            var view = Camera.main;
            string entry = lastPlayerState;
            yield return WaitReal(() => Sound && Sound.SfxReady, AudioTimeout);
            if (!hud || !follow || !feedback || !particles || !view || !Sound)
            {
                Abort("combat setup", "missing HUD, camera, effects or audio");
                yield break;
            }

            bool Split(int loaded, int reserve) => inventory.Loaded == loaded && inventory.Reserve == reserve &&
                inventory.Ammo == loaded + reserve && hud.AmmoDisplay == loaded.ToString() && hud.ReserveDisplay == $"/ {reserve}";
            report.Check(Split(8, 4) && !weapon.TryReload(), "fresh magazine and full reload refused", entry, E2EEvidence.ApiProbe);
            report.Intervention(E2EEvidence.InputBypass, "face stairhouse exit and right wall through SetLook");
            // The two headings have different rear clearance. Record both un-aimed lenses.
            bot.Camera.SetLook(90, 0);
            yield return WaitForTitle();
            float sideFov = view.fieldOfView;
            const float RearHeading = 180f; // rear wall behind the camera
            bot.Camera.SetLook(RearHeading, 0);
            yield return WaitSeconds(0.8f);
            var cross = hud.transform.Find("Cross_Right").GetComponent<UnityEngine.UI.Image>();
            float hipGap = cross.rectTransform.anchoredPosition.x;
            Vector3 eye = bot.Camera.CameraTarget.position;
            float hipFov = view.fieldOfView;
            float hipDistance = follow.CameraDistance;
            float shoulder = follow.ShoulderOffset.x;
            var obstacles = follow.AvoidObstacles;
            bool Clear() => !Physics.Linecast(eye, view.transform.position, obstacles.CollisionFilter, QueryTriggerInteraction.Ignore);
            Vector3 lookAxis = Quaternion.Euler(0f, RearHeading, 0f) * Vector3.forward;
            float Depth() => Vector3.Dot(eye - view.transform.position, lookAxis);
            float hipDepth = Depth();
            report.Check(obstacles.Enabled && Clear() && hipDepth > 0f && hipDepth < hipDistance - 0.5f,
                "hip camera pulled in by rear wall", $"depth {hipDepth:F2}, requested {hipDistance:F2}");
            CaptureCombat("hip");
            yield return input.Shoulder(true);
            float aimDepth = Depth();
            report.Check(view.fieldOfView < hipFov && follow.CameraDistance < hipDistance && follow.ShoulderOffset.x > shoulder &&
                follow.AvoidObstacles.Enabled && Clear() && aimDepth > 0f && aimDepth < follow.CameraDistance,
                "shoulder FOV, offset and rear wall collision", $"FOV {hipFov:F1}->{view.fieldOfView:F1}, depth {aimDepth:F2}/{follow.CameraDistance:F2}");
            float aimGap = cross.rectTransform.anchoredPosition.x;
            report.Check(cross.enabled && aimGap > 0 && aimGap < hipGap, "reticle tightens on aim", $"{hipGap}->{aimGap}");
            CaptureCombat("aim");
            yield return null;

            bot.Camera.SetLook(90, 0);
            yield return WaitSeconds(0.65f);
            int walls = 0;
            // East of the start stands the closed roof door the chapter is entered through. It is identified by an
            // independent probe ray, not only by its name, and must stop a shot like the wall around it.
            Physics.Raycast(eye, Vector3.right, out RaycastHit expectedWall, 6f, ~((1 << 2) | (1 << 6) | (1 << 9)), QueryTriggerInteraction.Ignore);
            var roofDoor = expectedWall.collider ? expectedWall.collider.GetComponentInParent<Interaction.PassageDoor>() : null;
            report.Check(roofDoor && roofDoor.name == "Roof door" && roofDoor.IsClosed, "closed roof door in the line of fire", expectedWall.collider ? $"{expectedWall.collider.name} at {expectedWall.distance:F2}m" : "nothing");
            void CountShot() => bot.Shots++;
            weapon.OnFired += CountShot;
            void Impact(RaycastHit hit, bool damaged)
            {
                if (!damaged && roofDoor && hit.collider == expectedWall.collider &&
                    hit.point.x > eye.x && Vector3.Dot(hit.normal, Vector3.left) > 0.99f) walls++;
            }
            weapon.Impact += Impact;
            yield return input.Click(true);
            weapon.Impact -= Impact;
            float recoil = bot.Camera.Recoil;
            Transform heldPistol = WiredInHand("pistol") ? WiredVisual("pistol") : null;
            float heldKick = heldPistol ? Mathf.DeltaAngle(0f, (Quaternion.Inverse(bot.Camera.CameraTarget.rotation) * heldPistol.rotation).eulerAngles.x) : 0f;
            CaptureCombat("wall");
            if (heldPistol) report.Check(heldKick < -1f, "the pistol model in the hand kicks with the shot", $"{heldKick:F1} degrees");
            report.Check(cross.rectTransform.anchoredPosition.x > aimGap && bot.Player.transform.Find("Muzzle light").GetComponent<Light>().enabled,
                "reticle opens and muzzle illuminates");
            report.Check(Split(7, 4) && walls == 1 && recoil > 0.5f && recoil < 2f &&
                Mathf.DeltaAngle(0f, view.transform.eulerAngles.x) < -0.5f &&
                Mathf.DeltaAngle(0f, feedback.WeaponPivot.localEulerAngles.x) < -1f &&
                particles.particleCount > 7 && !weapon.TryFire(), "wall shot, camera and weapon kick, cooldown",
                $"wall hits {walls}, recoil {recoil:F2}, particles {particles.particleCount}", E2EEvidence.VirtualAction);
            yield return WaitSeconds(0.6f);
            report.Check(bot.Camera.Recoil < 0.01f && Mathf.Abs(Mathf.DeltaAngle(0, view.transform.eulerAngles.x)) < 0.05f &&
                particles.particleCount == 0, "recovery without pitch drift and pool drained");
            yield return input.Shoulder(false);
            report.Check(follow.CameraDistance == hipDistance && follow.ShoulderOffset.x == shoulder &&
                bot.Camera.AimWeight == 0f && Clear(), "arm and shoulder restored on release",
                $"distance={follow.CameraDistance}, shoulder={follow.ShoulderOffset.x}, FOV={view.fieldOfView:F2}");
            yield return WaitSeconds(0.8f);
            report.Check(Mathf.Abs(view.fieldOfView - sideFov) < 0.01f && Clear(),
                "side framing restored", $"yaw 90, FOV {sideFov:F2} -> {view.fieldOfView:F2}, depth={eye.x - view.transform.position.x:F2}");
            bot.Camera.SetLook(RearHeading, 0);
            yield return WaitSeconds(0.8f);
            report.Check(Mathf.Abs(view.fieldOfView - hipFov) < 0.01f && follow.CameraDistance == hipDistance &&
                follow.ShoulderOffset.x == shoulder && Clear(), "hip framing restored",
                $"yaw {RearHeading}, FOV {hipFov:F2} -> {view.fieldOfView:F2}, depth={Depth():F2}");
            bot.Camera.SetLook(90, 0);

            int reloads = Sound.Played(SoundCue.Reload);
            yield return input.Reload();
            yield return WaitSeconds(0.4f);
            yield return input.Click();
            CaptureCombat("reload");
            if (heldPistol)
            {
                Vector3 held = bot.Camera.CameraTarget.InverseTransformPoint(heldPistol.position);
                report.Check(WiredInHand("pistol") && held.y < -0.35f, "the pistol model in the hand goes down for the reload", $"height {held.y:F2} m, progress {weapon.ReloadProgress:F2}");
            }
            report.Check(!cross.enabled && hud.transform.Find("Reload").gameObject.activeInHierarchy,
                "progress replaces reticle during reload");
            report.Check(weapon.IsReloading && !weapon.TryReload() && Split(7, 4) && Sound.Played(SoundCue.Reload) == reloads + 1,
                "R starts one audible reload, LMB blocked", $"progress {weapon.ReloadProgress:F2}");
            yield return input.Tap(Key.Escape);
            float frozen = weapon.ReloadProgress;
            yield return WaitSeconds(1.8f);
            report.Check(!session.IsPlaying && frozen > 0 && weapon.ReloadProgress == frozen && Split(7, 4) &&
                !weapon.TryFire() && !weapon.TryReload(), "pause freezes reload and blocks combat", $"progress {frozen:F2}");
            yield return input.Tap(Key.Escape);
            yield return WaitSeconds(1.2f);
            report.Check(session.IsPlaying && !weapon.IsReloading && Split(8, 3), "resume commits exactly one round");

            int shots = Sound.Played(SoundCue.Gunshot);
            for (int i = 0; i < 8; i++)
            {
                yield return input.Click();
                yield return WaitSeconds(0.26f);
            }
            int dry = Sound.Played(SoundCue.DryFire);
            int limited = Sound.Limited(SoundCue.DryFire);
            int attempts = 0;
            float dryAt = 0f;
            void RecordDryFire()
            {
                if (++attempts == 1)
                    dryAt = Time.unscaledTime;
            }
            weapon.OnDryFire += RecordDryFire;
            yield return input.Click();
            report.Check(Split(0, 3) && Sound.Played(SoundCue.DryFire) == dry + 1 && Sound.Played(SoundCue.Gunshot) == shots + 8 &&
                particles == weapon.GetComponentInChildren<ParticleSystem>() && particles.particleCount == 0,
                "eight shots, reused pool, dry click with reserve", $"ammo={inventory.Ammo}", E2EEvidence.VirtualAction);
            CaptureCombat("empty");
            yield return input.Reload();
            yield return WaitSeconds(1.48f);
            report.Check(weapon.IsReloading && Split(0, 3), "no early transfer");
            yield return WaitSeconds(0.14f);
            report.Check(!weapon.IsReloading && Split(3, 0) && !weapon.TryReload(), "partial refill and no reserve");
            for (int i = 0; i < 3; i++)
            {
                yield return input.Click();
                yield return WaitSeconds(0.26f);
            }
            weapon.OnFired -= CountShot;
            // AudioDirector uses unscaled seconds even when the test simulates at 50 Hz.
            // Keep both clicks and all ammo/sound assertions. Never replay a rejected click.
            float cooldown = SoundLibrary.Spec(SoundCue.DryFire).Cooldown;
            yield return WaitReal(() => Time.unscaledTime - dryAt >= cooldown, cooldown);
            yield return input.Click();
            weapon.OnDryFire -= RecordDryFire;
            report.Info($"Dry timing attempts={attempts}, elapsed={Time.unscaledTime - dryAt:F4}s, " +
                $"limited={Sound.Limited(SoundCue.DryFire) - limited}, played={Sound.Played(SoundCue.DryFire) - dry}, " +
                $"gunshots={Sound.Played(SoundCue.Gunshot) - shots}, ammo={inventory.Loaded}/{inventory.Reserve}");
            report.Check(attempts == 2 && Split(0, 0) && !weapon.TryReload() && Sound.Played(SoundCue.DryFire) == dry + 2 &&
                Sound.Played(SoundCue.Gunshot) == shots + 11, "zero total, dry fire and no negative ammo");
            report.Intervention(E2EEvidence.ApiProbe, "ammo grant at capacity, interrupted reload and lethal player damage");
            report.Check(inventory.TryAddAmmo(3) && Split(0, 3), "pickup leaves empty chamber", "", E2EEvidence.ApiProbe);
            yield return input.Reload();
            yield return WaitSeconds(1.64f);
            report.Check(inventory.TryAddAmmo(80) && Split(3, 57) && !inventory.TryAddAmmo(1), "total capacity, reserve only", "", E2EEvidence.ApiProbe);
            yield return input.Reload();
            var saved = PlayerSnapshot.Capture(bot.Health, inventory);
            bot.Health.ApplyDamage(bot.Health.Maximum);
            report.Check(session.State == GameState.Lost && !weapon.IsReloading && !weapon.TryFire() &&
                !weapon.TryReload() && Split(3, 57), "death cancels reload", "", E2EEvidence.ApiProbe);
            yield return WaitFrames(6);
            yield return RestartAndCheck(session, entry, "after interrupted reload");

            report.Intervention(E2EEvidence.ApiProbe, "load chapter with mid-reload snapshot");
            ChapterCarryOver.Store("LastSignal", saved);
            yield return LoadScene("LastSignal");
            if (!bot.Bind()) { Abort("carry-over", "missing player"); yield break; }
            inventory = bot.Inventory;
            hud = FindFirstObjectByType<SandboxHud>();
            session = FindFirstObjectByType<GameSession>();
            yield return WaitSeconds(1.7f);
            report.Check(Split(3, 57) && !bot.Weapon.IsReloading, "chapter preserves split without pending transfer");
            yield return input.Reload();
            yield return input.Tap(Key.Escape);
            yield return RestartAndCheck(session, E2EPlayerBot.Describe(saved), "R while paused mid-reload");
            ChapterCarryOver.Clear();
            if (!aborted) yield return CheckNpcImpact();
        }

        private IEnumerator WaitForTitle()
        {
            // UI time is unscaled, while the runner advances the simulation at a fixed timestep.
            // GAMEPLAY-QUALITY-03 removed the large chapter title, so only the fade from black is waited for.
            float waitStart = Time.unscaledTime;
            yield return WaitReal(() => Time.unscaledTime - waitStart >= 1.5f && ScreenFader.Alpha <= 0f, 8f);
            yield return WaitFrames(10);
            report.Check(ScreenFader.Alpha <= 0f && !GameObject.Find("TitleCard"), "picture clear, no chapter title over the view");
        }

        private IEnumerator CheckNpcImpact()
        {
            // Start a real wave with fresh resources. No spawned test doubles, damage calls or path shortcuts.
            yield return LoadScene("LastSignal");
            if (!bot.Bind() || !TryStartWave(out IEnumerator start))
            {
                Abort("NPC impact setup", "player or radio missing");
                yield break;
            }
            yield return WaitForTitle();
            yield return start;
            if (aborted) yield break;
            var hud = FindFirstObjectByType<SandboxHud>();
            var pulse = bot.Player.transform.Find("Hit light").GetComponent<Light>();
            yield return input.Shoulder(true);
            int before = hud.HitmarkersShown;
            int impacts = 0;
            int damage = 0;
            void Observe(RaycastHit hit, bool damaged)
            {
                if (!damaged || !hit.collider.GetComponentInParent<NpcBrain>()) return;
                Health hp = hit.collider.GetComponentInParent<Health>();
                if (++impacts != 1) return;
                damage = hp.Previous - hp.Current;
                CaptureCombat("npc");
            }
            bot.Weapon.Impact += Observe;
            float end = Time.time + 15f;
            while (bot.Alive && impacts == 0 && Time.time < end)
            {
                var threat = bot.FindThreat();
                if (threat)
                {
                    bot.AimAt(threat.GetComponent<Collider>().bounds.center);
                    yield return null;
                    if (bot.Weapon.TryFire()) bot.Shots++;
                }
                yield return null;
            }
            bot.Weapon.Impact -= Observe;
            report.Check(impacts == 1 && damage == 25 && hud.HitmarkersShown == before + 1 && pulse.enabled,
                "NPC shot, damage, marker and short pulse", $"impacts={impacts}, damage={damage}, pulse={pulse.enabled}", E2EEvidence.InputBypass);
            yield return WaitSeconds(0.2f);
            report.Check(!pulse.enabled, "NPC pulse released");
            yield return input.Shoulder(false);
        }

        private void CaptureCombat(string label)
        {
#if UNITY_EDITOR
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "COMBAT-POLISH-01A"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"{System.DateTime.Now:yyyyMMdd-HHmmss}-{label}.png");
            ScreenCapture.CaptureScreenshot(path);
            report.Info($"Game view capture requested: {path}");
#endif
        }
    }
}
#endif
