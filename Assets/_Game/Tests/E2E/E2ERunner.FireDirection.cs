#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TheLastSignal.Combat;
using TheLastSignal.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// COMPANION-PRODUCTION-INTEGRATION-01. "fire-direction": a shot goes to the crosshair, so the body and the pistol have to
    /// come round to it, wherever the feet run. The first part switches the rule off to show the reported fault, the rest
    /// measures every way of moving with it, and that camera, movement, ammunition and rate of fire stay as they were.
    /// </summary>
    public sealed partial class E2ERunner
    {
        /// <summary>Looks once per frame when every pose is final, as the picture shows it.</summary>
        [DefaultExecutionOrder(1000)]
        private sealed class LateLook : MonoBehaviour
        {
            public Action Look;
            private void LateUpdate() => Look?.Invoke();
        }

        /// <summary>The first frame a muzzle flash is lit after a shot: how late, how far from the muzzle, how far beside the view.</summary>
        private sealed class FlashRecord
        {
            public float After = -1f, Gap = 99f, Off = 180f;
            public bool Good => After >= 0f && After <= 0.18f && Gap < 0.02f && Off < 26f;
            public string Text => $"{After:F2} s, {Gap * 100f:F1} cm, {Off:F0} deg";
        }

        private LateLook WatchFlash(FlashRecord record, Transform muzzle)
        {
            Light light = bot.Player.GetComponentsInChildren<Light>(true).First(l => l.name == "Muzzle light");
            float fired = -1f;
            void Fired() { if (fired < 0f) fired = Time.time; }
            bot.Weapon.OnFired += Fired;
            var look = new GameObject("late look").AddComponent<LateLook>();
            look.Look = () =>
            {
                if (fired < 0f || record.After >= 0f || !light.enabled) return;
                record.After = Time.time - fired;
                record.Gap = Vector3.Distance(light.transform.position, muzzle.position);
                record.Off = Vector3.Angle(muzzle.forward, bot.Camera.CameraTarget.forward);
                bot.Weapon.OnFired -= Fired;
            };
            return look;
        }

        private sealed class ShotRecord
        {
            public readonly FlashRecord Flash = new();
            public string Name;
            public bool Fired;
            public float OffBefore, OffAtShot, BarrelAtShot, BodyAfter = -1f, BarrelAfter = -1f, OffLate, BarrelLate, BarrelAtSecond = 180f, Turn, SpeedChange, Speed, LineOff;
            public float Distance, Fov, Shoulder; // largest change of the camera
            public int Rounds;
            public bool Sprinted, Zoomed;
        }

        private static readonly (string name, Vector2 way)[] ShotWays =
        {
            ("forward", Vector2.up), ("back", Vector2.down), ("left", Vector2.left), ("right", Vector2.right),
            ("forward left", new Vector2(-0.7f, 0.7f)), ("forward right", new Vector2(0.7f, 0.7f)), ("back left", new Vector2(-0.7f, -0.7f)), ("back right", new Vector2(0.7f, -0.7f))
        };

        private Vector3 shotFrom;
        private float shotHeading;

        private IEnumerator FireDirectionScenario()
        {
            report.Info("=== scenario fire-direction: body and pistol follow the shot in every way of moving");
            yield return RoofWithoutEnemies("this scenario watches the player's body while it fires");
            if (aborted) yield break;
            if (!LongestWay(out shotFrom, out Vector3 to)) { report.Fail("a straight way on the roof", "none"); yield break; }
            shotHeading = Mathf.Atan2(to.x - shotFrom.x, to.z - shotFrom.z) * Mathf.Rad2Deg;
            float room = Vector3.Distance(shotFrom, to);
            report.Info($"way of {room:F1} m from {shotFrom:F1}");
            PlayerMotor motor = bot.Motor;
            Transform visual = motor.Visual;
            Animator body = visual.GetComponentInChildren<Animator>();
            FieldInfo seconds = typeof(PlayerMotor).GetField("shotFacingSeconds", BindingFlags.Instance | BindingFlags.NonPublic);
            float approved = (float)seconds.GetValue(motor);

            // ---------- the reported fault, with the rule switched off
            seconds.SetValue(motor, 0f);
            var old = new List<ShotRecord>();
            foreach ((string name, Vector2 way, bool sprint) in new[] { ("back", Vector2.down, false), ("left", Vector2.left, false), ("sprint back", Vector2.down, true) })
            {
                var shot = new ShotRecord { Name = name };
                yield return MovingShot(shot, way, sprint, false, false, null);
                old.Add(shot);
            }
            seconds.SetValue(motor, approved);
            report.Check(old.All(s => s.Fired && s.OffLate > 80f), "without the rule the reported fault is there: the body faces the feet while the shot goes to the crosshair",
                string.Join("; ", old.Select(s => $"{s.Name}: body {s.OffLate:F0}, barrel {s.BarrelLate:F0} deg beside the view")), E2EEvidence.VirtualAction);

            // ---------- every way of moving, from the hip
            foreach ((string pace, bool sprint, bool crouch) in new[] { ("walk", false, false), ("sprint", true, false), ("crouch", false, true) })
            {
                var shots = new List<ShotRecord>();
                var plain = new List<float>();
                foreach ((string name, Vector2 way) in ShotWays)
                {
                    var shot = new ShotRecord { Name = $"{pace} {name}" };
                    yield return MovingShot(shot, way, sprint, crouch, false, name is "back" or "left" ? $"fire-{pace}-{name}" : null);
                    shots.Add(shot);
                    yield return SettleStance();
                    yield return PlainLens(way, sprint, crouch, plain);
                    yield return SettleStance();
                }
                Judge(pace, shots, sprint, plain);
            }

            // ---------- the same with the shoulder camera
            var aimed = new List<ShotRecord>();
            foreach ((string name, Vector2 way) in ShotWays.Take(4))
            {
                var shot = new ShotRecord { Name = $"aim {name}" };
                yield return MovingShot(shot, way, false, false, true, null);
                aimed.Add(shot);
                yield return SettleStance();
            }
            report.Check(aimed.All(s => s.Fired && s.OffBefore < 2f && s.OffLate < 2f && s.BarrelAtSecond < 8f), "aiming: body and pistol stay on the view, as before",
                $"body at most {aimed.Max(s => s.OffLate):F1}, barrel at most {aimed.Max(s => s.BarrelAtSecond):F1} deg off", E2EEvidence.VirtualAction);

            // ---------- standing with the back to the crosshair
            foreach (float turned in new[] { 180f, -120f, 60f, 0f })
            {
                Refill();
                Put(OpenRoof, 0f);
                bot.Camera.SetLook(turned, 0f);
                yield return WaitSeconds(0.4f);
                float before = motor.OffView;
                Vector3 stood = bot.Position;
                var shot = new ShotRecord { Name = $"standing {turned:F0}" };
                yield return Watch(shot, false);
                report.Check(shot.Fired && Mathf.Abs(before - Mathf.Abs(turned)) < 2f && shot.OffLate < 2f && shot.BarrelLate < 8f && Vector3.Distance(stood, bot.Position) < 0.02f,
                    $"standing, crosshair {turned:F0} deg beside the body: the body comes round", $"{before:F0} -> {shot.OffLate:F1} deg after {shot.BodyAfter:F2} s, barrel on it after {shot.BarrelAfter:F2} s, moved {Vector3.Distance(stood, bot.Position):F3} m", E2EEvidence.VirtualAction);
                report.Check(shot.Flash.Good, $"standing {turned:F0}: the first flash starts at the muzzle and along the shot, at most 0.16 s late", shot.Flash.Text, E2EEvidence.VirtualAction);
                if (turned == 180f) yield return Picture("fire-standing-back");
                yield return WaitSeconds(1.8f);
                report.Check(motor.ShotWeight == 0f && motor.OffView < 2f, $"standing {turned:F0}: afterwards the pistol goes down and the body stays where it looked", $"weight {motor.ShotWeight:F2}, {motor.OffView:F1} deg");
            }

            // ---------- soft way back to the feet
            Refill();
            StartWay(Vector2.down, false);
            yield return WaitSeconds(0.5f);
            yield return input.Click();
            yield return WaitSeconds(0.5f);
            float held = motor.OffView, fastest = 0f, dropAt = -1f, last = visual.eulerAngles.y;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                yield return null;
                float step = Mathf.Abs(Mathf.DeltaAngle(last, visual.eulerAngles.y)) / Time.deltaTime; last = visual.eulerAngles.y;
                fastest = Mathf.Max(fastest, step);
                if (dropAt < 0f && motor.OffView > 5f) dropAt = t + 0.5f;
            }
            report.Check(held < 2f && dropAt > 0.7f && dropAt < 1.4f && Mathf.Abs(motor.OffView - 180f) < 3f && fastest <= 725f && motor.ShotWeight == 0f,
                "a second after the last shot the body goes back to the feet", $"after {dropAt:F2} s, at most {fastest:F0} deg/s, {motor.OffView:F0} deg", E2EEvidence.VirtualAction);
            bot.Stop();

            // ---------- a series while the view turns: no flapping between feet and view
            Refill();
            StartWay(Vector2.down, false);
            yield return WaitSeconds(0.4f);
            int rounds = bot.Inventory.Loaded, fired = 0; float worst = 0f, yaw = bot.Camera.Yaw;
            void Count() => fired++;
            bot.Weapon.OnFired += Count;
            for (int i = 0; i < 100; i++)
            {
                if (i % 20 == 0) input.MoveMouse(Vector2.zero, true); else input.MoveMouse(Vector2.zero);
                bot.Camera.SetLook(yaw + i * 1.8f, 0f); // 90 degrees per second
                yield return null;
                if (i > 14) worst = Mathf.Max(worst, motor.OffView);
            }
            bot.Weapon.OnFired -= Count;
            report.Check(fired == 5 && bot.Inventory.Loaded == rounds - 5 && worst < 4f, "five shots in a row over a turning view: the body stays with the view", $"{fired} shots, {rounds} -> {bot.Inventory.Loaded} rounds, body at most {worst:F1} deg behind", E2EEvidence.VirtualAction);
            bot.Stop();
            yield return WaitSeconds(0.4f);

            // ---------- rate of fire
            Refill(); fired = 0;
            bot.Weapon.OnFired += Count;
            for (int i = 0; i < 40; i++) { input.MoveMouse(Vector2.zero, i % 2 == 0); yield return null; }
            input.MoveMouse(Vector2.zero);
            bot.Weapon.OnFired -= Count;
            float interval = ((Config.WeaponConfig)Get(bot.Weapon, "config")).ShotInterval;
            report.Check(fired >= 3 && fired <= Mathf.CeilToInt(0.8f / interval) + 1, "rate of fire unchanged", $"{fired} shots from 20 clicks in 0.8 s, interval {interval:F2} s", E2EEvidence.VirtualAction);
            yield return WaitSeconds(1.6f);

            // ---------- what ends it
            foreach (string end in new[] { "reload", "axe", "free look" })
            {
                Refill();
                StartWay(Vector2.down, false);
                yield return WaitSeconds(0.4f);
                yield return input.Click();
                yield return WaitSeconds(0.3f);
                float on = motor.ShotWeight, heading = bot.Camera.Yaw;
                if (end == "reload") bot.Weapon.TryReload();
                else if (end == "axe") bot.Inventory.TryEquip(WeaponSlot.Axe);
                else for (int i = 0; i < 12; i++) { input.Hold(Key.LeftCtrl); input.MoveMouse(new Vector2(40f, 0f)); yield return null; }
                yield return WaitSeconds(0.45f);
                bool looking = bot.Camera.FreeLooking;
                report.Check(on > 0.95f && motor.ShotWeight == 0f && motor.OffView > 150f && Mathf.Abs(Mathf.DeltaAngle(heading, bot.Camera.Yaw)) < 0.01f && (end != "free look" || looking),
                    $"{end} gives the body back to the feet", $"weight {on:F2} -> {motor.ShotWeight:F2}, body {motor.OffView:F0} deg", E2EEvidence.VirtualAction);
                input.Hold(); input.MoveMouse(Vector2.zero);
                bot.Stop();
                yield return WaitSeconds(0.6f);
                for (int i = 0; i < 200 && bot.Weapon.IsReloading; i++) yield return null;
            }

            // ---------- plain exploration never notices the rule
            float strayed = 0f;
            foreach (bool sprint in new[] { false, true })
                foreach ((string name, Vector2 way) in ShotWays)
                {
                    StartWay(way, sprint);
                    yield return WaitSeconds(0.45f);
                    strayed = Mathf.Max(strayed, Vector3.Angle(Vector3.ProjectOnPlane(visual.forward, Vector3.up), motor.PlanarVelocity));
                    if (motor.ShotWeight != 0f) strayed = 999f;
                }
            bot.Stop();
            report.Check(strayed < 2f, "without a shot the body follows the feet in every direction, walking and sprinting", $"at most {strayed:F1} deg", E2EEvidence.InputBypass);
            if (sideCamera) Destroy(sideCamera.gameObject);
            _ = body;
        }

        private void Refill() => bot.Inventory.RestoreState(40, 7, 0, 0, true, null, true, WeaponSlot.Pistol);

        // The view is turned so that every way of moving uses the same long strip of the roof.
        private void StartWay(Vector2 way, bool sprint)
        {
            float yaw = shotHeading - Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg;
            Put(shotFrom + Vector3.up * 0.05f, yaw);
            bot.Camera.SetLook(yaw, 2f);
            bot.Motor.ScriptedMove = way;
            bot.Motor.ScriptedSprint = sprint;
        }

        private IEnumerator SettleStance()
        {
            bot.Stop();
            input.HoldAim(false);
            if (bot.Motor.IsCrouching) yield return input.Tap(Key.C);
            yield return WaitSeconds(0.45f);
        }

        private IEnumerator MovingShot(ShotRecord shot, Vector2 way, bool sprint, bool crouch, bool aim, string picture)
        {
            Refill();
            yield return CatchBreath(sprint);
            StartWay(way, sprint);
            if (crouch != bot.Motor.IsCrouching) yield return input.Tap(Key.C);
            if (aim) input.HoldAim(true);
            yield return WaitSeconds(0.55f);
            yield return Watch(shot, aim);
            if (picture != null) { yield return input.Click(); yield return WaitFrames(3); yield return Side(picture, bot.Motor.Visual, 70f); yield return Picture(picture + "-player"); }
            if (aim) input.HoldAim(false);
            bot.Stop();
        }

        /// <summary>Sprinting costs breath since TLS-FINAL-HUMAN-PLAYTEST-POLISH-01. The test player stands and rests like anybody, nothing is given.</summary>
        private IEnumerator CatchBreath(bool sprint)
        {
            var breath = bot.Player.GetComponent<PlayerStamina>();
            if (!sprint || !breath || breath.Current > 40f) yield break;
            bot.Stop();
            for (float t = 0f; t < 12f && breath.Current < breath.Maximum * 0.95f; t += Time.deltaTime) yield return null;
        }

        /// <summary>The lens on the same way without a shot: walls and sprinting change it a little by themselves.</summary>
        private IEnumerator PlainLens(Vector2 way, bool sprint, bool crouch, List<float> changes)
        {
            Refill();
            yield return CatchBreath(sprint);
            StartWay(way, sprint);
            if (crouch != bot.Motor.IsCrouching) yield return input.Tap(Key.C);
            yield return WaitSeconds(0.55f);
            var rig = FindFirstObjectByType<CinemachineThirdPersonFollow>().GetComponent<CinemachineCamera>();
            float fov = rig.Lens.FieldOfView, most = 0f;
            for (float t = 0f; t < 0.34f; t += Time.deltaTime) { yield return null; most = Mathf.Max(most, Mathf.Abs(rig.Lens.FieldOfView - fov)); }
            changes.Add(most);
        }

        /// <summary>One click, 0.3 s of watching, and a second click: by then the barrel must be where the shot goes.</summary>
        private IEnumerator Watch(ShotRecord shot, bool aim)
        {
            PlayerMotor motor = bot.Motor;
            Camera lens = Camera.main;
            var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
            var rig = follow.GetComponent<CinemachineCamera>();
            Transform pistol = WiredVisual("pistol");
            float Barrel() => Vector3.Angle(pistol.forward, bot.Camera.CameraTarget.forward);
            float distance = follow.CameraDistance, fov = rig.Lens.FieldOfView, shoulder = follow.ShoulderOffset.x;
            Vector3 speed = motor.PlanarVelocity;
            shot.Speed = speed.magnitude;
            shot.OffBefore = motor.OffView;
            int rounds = bot.Inventory.Loaded, shots = 0;
            float firedAt = -1f, last = float.NaN;
            void Fired()
            {
                if (shots++ == 0) { firedAt = Time.time; shot.OffAtShot = motor.OffView; shot.BarrelAtShot = Barrel(); }
                else if (shots == 2) shot.BarrelAtSecond = Barrel();
            }
            void Hit(RaycastHit hit, bool damaged) => shot.LineOff = Mathf.Max(shot.LineOff, Vector3.Angle(hit.point - lens.transform.position, lens.transform.forward));
            bot.Weapon.OnFired += Fired; bot.Weapon.Impact += Hit;
            LateLook late = WatchFlash(shot.Flash, bot.Player.GetComponent<WeaponSocketRig>().MuzzleInHand);
            yield return input.Click(aim);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                float faces = motor.Visual.eulerAngles.y;
                if (!float.IsNaN(last)) shot.Turn = Mathf.Max(shot.Turn, Mathf.Abs(Mathf.DeltaAngle(last, faces)) / Time.deltaTime);
                last = faces;
                shot.Zoomed |= !aim && bot.Camera.AimWeight != 0f;
                if (firedAt >= 0f && shot.BodyAfter < 0f && motor.OffView < 10f) shot.BodyAfter = Time.time - firedAt;
                if (firedAt >= 0f && shot.BarrelAfter < 0f && Barrel() < 12f) shot.BarrelAfter = Time.time - firedAt;
                shot.Distance = Mathf.Max(shot.Distance, Mathf.Abs(follow.CameraDistance - distance));
                shot.Fov = Mathf.Max(shot.Fov, Mathf.Abs(rig.Lens.FieldOfView - bot.Camera.Recoil * 0.35f - fov));
                shot.Shoulder = Mathf.Max(shot.Shoulder, Mathf.Abs(follow.ShoulderOffset.x - shoulder));
                shot.SpeedChange = Mathf.Max(shot.SpeedChange, (motor.PlanarVelocity - speed).magnitude);
                shot.Sprinted |= motor.IsSprinting;
                yield return null;
            }
            shot.OffLate = motor.OffView; shot.BarrelLate = Barrel();
            yield return input.Click(aim);
            yield return null;
            bot.Weapon.OnFired -= Fired; bot.Weapon.Impact -= Hit;
            Destroy(late.gameObject);
            shot.Rounds = rounds - bot.Inventory.Loaded;
            shot.Fired = shots == 2 && shot.Rounds == 2;
        }

        private void Judge(string pace, List<ShotRecord> shots, bool sprint, List<float> plain)
        {
            string All(Func<ShotRecord, string> value) => string.Join(", ", shots.Select(s => $"{s.Name[(pace.Length + 1)..]} {value(s)}"));
            report.Check(shots.All(s => s.Fired), $"{pace}: two clicks, two shots, two rounds", All(s => s.Rounds.ToString()), E2EEvidence.VirtualAction);
            report.Check(shots.All(s => s.OffLate < 3f && s.BodyAfter >= 0f && s.BodyAfter <= 0.2f), $"{pace}: the body faces the crosshair within 0.2 s of the first shot",
                All(s => $"{s.OffBefore:F0}->{s.OffLate:F0} in {s.BodyAfter:F2}"), E2EEvidence.VirtualAction);
            report.Check(shots.All(s => s.BarrelAtSecond < 10f), $"{pace}: the barrel points along the second shot", All(s => $"{s.BarrelAtShot:F0}->{s.BarrelAtSecond:F1}"), E2EEvidence.VirtualAction);
            report.Check(shots.All(s => s.Flash.Good), $"{pace}: the first flash starts at the muzzle and along the shot, at most 0.16 s late", All(s => s.Flash.Text), E2EEvidence.VirtualAction);
            report.Check(shots.Max(s => s.LineOff) < 0.6f, $"{pace}: the shot still goes to the crosshair", $"at most {shots.Max(s => s.LineOff):F2} deg", E2EEvidence.VirtualAction);
            report.Check(shots.All(s => s.Speed > 1f && s.SpeedChange < 0.35f) && (!sprint || shots.All(s => s.Sprinted)), $"{pace}: movement goes on unchanged", All(s => $"{s.Speed:F1}~{s.SpeedChange:F2}"));
            report.Check(shots.All(s => s.Distance < 0.02f && s.Shoulder < 0.01f && !s.Zoomed) && shots.Select((s, i) => s.Fov - plain[i]).Max() < 0.3f, $"{pace}: distance, shoulder and lens of the camera stay as approved",
                $"changes at most {shots.Max(s => s.Distance):F3} m, {shots.Max(s => s.Shoulder):F3} m; lens with and without a shot: {string.Join(", ", shots.Select((s, i) => $"{s.Fov:F2}/{plain[i]:F2}"))} deg");
            report.Check(shots.Max(s => s.Turn) <= 1085f, $"{pace}: the body turns, it does not jump", $"at most {shots.Max(s => s.Turn):F0} deg/s");
        }
    }
}
#endif
