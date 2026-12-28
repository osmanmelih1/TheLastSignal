#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Running costs breath. Measured on the running game with the values of the prefab: how long a run lasts, when and how fast
    /// breath returns, that nothing runs without it, and that everything else still works for an exhausted player.
    /// </summary>
    public sealed partial class E2ERunner
    {
        /// <summary>Runs along a whole game. Nothing may run without breath, and breath never comes from nowhere.</summary>
        private sealed class BreathWatch : MonoBehaviour
        {
            private PlayerMotor motor;
            private PlayerStamina stamina;
            private float last, spent;
            private bool wasExhausted;
            private readonly List<string> doors = new();
            public int TimesEmpty { get; private set; }
            public int Cheats { get; private set; }
            public int Gifts { get; private set; }
            public float Seconds { get; private set; }
            public float Lowest { get; private set; } = 1f;
            public string Text => $"{Seconds:F0} s of running, {TimesEmpty} times out of breath, lowest {Lowest * 100f:F0} %, runs without breath {Cheats}, breath from nowhere {Gifts}; new players: {string.Join(", ", doors)}";

            private void LateUpdate()
            {
                if (Time.deltaTime <= 0f) return;
                GameObject player = GameObject.FindWithTag("Player");
                PlayerStamina now = player ? player.GetComponent<PlayerStamina>() : null;
                if (now != stamina)
                {
                    if (now) doors.Add($"{now.gameObject.scene.name} {now.Ratio * 100f:F0} % (before {last * 100f:F0} %)");
                    stamina = now;
                    motor = now ? now.GetComponent<PlayerMotor>() : null;
                    last = now ? now.Ratio : 0f;
                    wasExhausted = now && now.IsExhausted;
                    return;
                }
                if (!stamina) return;
                if (motor.IsSprinting)
                {
                    Seconds += Time.deltaTime;
                    if (wasExhausted && stamina.IsExhausted) Cheats++;
                    if (stamina.Ratio >= last && last < 1f && stamina.RunCost > 0f) Cheats++;
                }
                else if (stamina.Ratio > last + (stamina.StandingRecovery * Time.deltaTime + 0.01f) / stamina.Maximum) Gifts++;
                if (stamina.IsExhausted && !wasExhausted) TimesEmpty++;
                wasExhausted = stamina.IsExhausted;
                last = stamina.Ratio;
                Lowest = Mathf.Min(Lowest, last);
            }
        }

        private void BodyAndBreath(BodyWatch bodies, BreathWatch breath)
        {
            report.Info("Morgan's body against solid things: " + bodies.Text);
            report.Check(bodies.Watched > 60f && bodies.Beside > 5f && bodies.LongestBone < 0.6f, "Morgan never walks through the middle of something solid",
                $"longest {bodies.LongestBone:F2} s, together {bodies.Bone:F2} s of {bodies.Watched:F0} s");
            report.Info("breath: " + breath.Text);
            report.Check(breath.Seconds > 20f && breath.Cheats == 0 && breath.Gifts == 0, "the test player runs on the same breath as everybody",
                $"{breath.Seconds:F0} s of running, {breath.TimesEmpty} times out of breath, cheats {breath.Cheats}, gifts {breath.Gifts}");
        }

        private IEnumerator BreathScenario()
        {
            report.Info("=== scenario breath: how long a run lasts and how breath comes back");
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = false;
            yield return WaitForTitle();
            Shield(); NobodyElse();
            PlayerMotor motor = bot.Motor;
            var breath = motor.GetComponent<PlayerStamina>();
            var hud = FindFirstObjectByType<SandboxHud>();
            AudioDirector audio = AudioDirector.Instance;
            report.Check(breath && breath.Maximum == 100f && hud && hud.Breath, "the player prefab has breath and the display its line", breath ? $"{breath.Maximum}" : "missing");
            if (!breath || !hud || !audio) yield break;

            // Room to run in a circle of six metres.
            Vector3 room = default;
            float wide = 0f;
            for (float x = -40f; x <= 40f; x += 4f) for (float z = -40f; z <= 40f; z += 4f)
                if (NavMesh.SamplePosition(bot.Position + new Vector3(x, 0f, z), out NavMeshHit at, 2f, NavMesh.AllAreas) && NavMesh.FindClosestEdge(at.position, out NavMeshHit edge, NavMesh.AllAreas) &&
                    edge.distance > wide && !Physics.CheckSphere(at.position + Vector3.up * 1.4f, 1f, Solid, QueryTriggerInteraction.Ignore)) { wide = edge.distance; room = at.position; }
            report.Check(wide > 4f, "open ground to run on", $"{wide:F1} m around {room:F1}");
            report.Intervention(E2EEvidence.ApiProbe, "player put on open ground, held movement keys through the scripted controls");
            float yaw = 0f, turn = Mathf.Rad2Deg * motor.SprintSpeed / Mathf.Max(2.5f, wide * 0.45f);
            motor.Teleport(room + Vector3.up * 0.05f + Vector3.left * Mathf.Max(2.5f, wide * 0.45f), 0f);
            yield return WaitSeconds(1f);
            void Steer(bool run, float pace)
            {
                yaw += turn * pace * Time.deltaTime;
                bot.Look(yaw, 10f);
                motor.ScriptedMove = Vector2.up;
                motor.ScriptedSprint = run;
            }
            float Walk() => motor.WalkSpeed / motor.SprintSpeed;

            // 1. Walking costs nothing.
            for (float t = 0f; t < 3f; t += Time.deltaTime) { Steer(false, Walk()); yield return null; }
            report.Check(breath.Ratio == 1f && hud.BreathShown == 0f && motor.PlanarSpeed > motor.WalkSpeed * 0.9f, "walking costs no breath, and the line stays away", $"{breath.Current:F1}, line {hud.BreathShown:F2}, {motor.PlanarSpeed:F1} m/s");

            // 2. One run until empty, the key held on.
            float seconds = 0f, far = 0f, shownAt = -1f;
            bool pictured = false;
            Vector3 before = bot.Position;
            while (!breath.IsExhausted && seconds < 30f)
            {
                Steer(true, 1f);
                yield return null;
                seconds += Time.deltaTime;
                far += Vector3.Distance(bot.Position, before);
                before = bot.Position;
                if (shownAt < 0f && hud.BreathShown > 0.95f) shownAt = seconds;
                if (!pictured && breath.Ratio < 0.55f) { pictured = true; yield return Picture("breath-half"); }
            }
            report.Check(seconds is >= 12f and <= 15f, "a full breath lasts 12 to 15 seconds of running", $"{seconds:F1} s, {far:F0} m, {far / seconds:F1} m/s");
            report.Check(shownAt is >= 0f and < 0.5f, "the line shows as soon as the player runs", $"after {shownAt:F2} s");

            // 3. The key stays down: a natural fall to a walk, then a second wind from 25 %, no flicker.
            float slowed = -1f, resumed = -1f, previous = motor.PlanarSpeed, hardest = 0f, shortestRun = 99f, run = 0f, atResume = 0f;
            int changes = 0;
            bool ran = true;
            for (float t = 0f; t < 14f; t += Time.deltaTime)
            {
                Steer(true, motor.IsSprinting ? 1f : Walk());
                yield return null;
                hardest = Mathf.Max(hardest, (previous - motor.PlanarSpeed) / Time.deltaTime);
                previous = motor.PlanarSpeed;
                if (slowed < 0f && motor.PlanarSpeed < motor.WalkSpeed * 1.05f) slowed = t;
                if (motor.IsSprinting != ran)
                {
                    changes++;
                    if (ran) { if (changes > 1) shortestRun = Mathf.Min(shortestRun, run); }
                    else if (resumed < 0f) { resumed = t; atResume = breath.Ratio; }
                    ran = motor.IsSprinting;
                    run = 0f;
                }
                run += Time.deltaTime;
                if (t is > 0.6f and < 0.65f) yield return Picture("breath-empty");
            }
            report.Check(slowed is >= 0.04f and < 0.6f, "out of breath the run falls to a walk, neither at once nor to a stop", $"walking after {slowed:F2} s, hardest braking {hardest:F0} m/s²");
            float wait = breath.RecoveryDelay + breath.SecondWind * breath.Maximum / breath.WalkingRecovery;
            report.Check(Mathf.Abs(resumed - wait) < 0.25f && atResume >= breath.SecondWind - 0.02f, "with the key held, running comes back at a quarter of the breath", $"after {resumed:F2} s at {atResume * 100f:F0} %, expected {wait:F2} s");
            report.Check(changes <= 6 && shortestRun > 1f, "no flicker between running and walking", $"{changes} changes in 14 s, shortest run {shortestRun:F1} s");

            // 4. Recovery while standing and while walking.
            while (breath.IsExhausted) { Steer(false, Walk()); yield return null; }
            while (!breath.IsExhausted) { Steer(true, 1f); yield return null; }
            bot.Stop();
            float wasAt = breath.Current, held = 0f;
            while (breath.Current <= wasAt && held < 5f) { yield return null; held += Time.deltaTime; }
            float began = breath.Current;
            for (int i = 0; i < 100; i++) yield return null;
            float standing = (breath.Current - began) / (100f * Time.deltaTime);
            report.Check(Mathf.Abs(held - breath.RecoveryDelay) < 0.1f, "breath waits a second before it returns", $"{held:F2} s");
            began = breath.Current;
            for (int i = 0; i < 100; i++) { Steer(false, Walk()); yield return null; }
            float walking = (breath.Current - began) / (100f * Time.deltaTime);
            report.Check(Mathf.Abs(standing - breath.StandingRecovery) < 0.5f && Mathf.Abs(walking - breath.WalkingRecovery) < 0.8f, "breath returns faster standing than walking", $"standing {standing:F1}, walking {walking:F1} per second");

            // 5. Crouched the run key does nothing.
            bot.Stop();
            yield return WaitSeconds(5f);
            float full = breath.Current;
            yield return input.Tap(Key.C);
            yield return WaitSeconds(0.6f);
            bool low = motor.IsCrouching, ranLow = false;
            for (int i = 0; i < 60; i++) { Steer(true, 1f); yield return null; ranLow |= motor.IsSprinting; }
            bot.Stop();
            report.Check(low && !ranLow && breath.Current >= full - 0.01f, "crouched the run key neither runs nor costs breath", $"crouched {low}, ran {ranLow}, {full:F1} then {breath.Current:F1}");
            yield return input.Tap(Key.C);
            yield return WaitSeconds(0.8f);

            // 6. An empty player still does everything else.
            while (!breath.IsExhausted) { Steer(true, 1f); yield return null; }
            bot.Stop();
            yield return null;
            motor.RequestScriptedJump();
            bool left = false;
            for (int i = 0; i < 30; i++) { yield return null; left |= !motor.IsGrounded; }
            report.Check(left && breath.Ratio < 0.3f, "an exhausted player still jumps", $"at {breath.Ratio * 100f:F0} %");
            yield return WaitSeconds(0.6f);

            // 7. The pause holds it.
            var session = FindFirstObjectByType<GameSession>();
            float atPause = breath.Current;
            session.Pause();
            for (int i = 0; i < 60; i++) yield return null;
            float duringPause = breath.Current;
            session.Resume();
            yield return null;
            report.Check(atPause == duringPause && atPause < breath.Maximum, "the pause holds breath still", $"{atPause:F2} before, {duringPause:F2} after 60 frames");

            // 8. Heard by the player, not by enemies.
            int hard = audio.Played(SoundCue.PlayerBreath), soft = audio.Played(SoundCue.PlayerRecover);
            report.Check(hard > 0 && soft > 0, "the player hears the own breath", $"hard {hard}, recovering {soft}");
            float quiet = 0f;
            while (breath.Ratio < 1f && quiet < 12f) { yield return null; quiet += Time.deltaTime; }
            yield return WaitSeconds(2.5f);
            int silent = audio.Played(SoundCue.PlayerBreath) + audio.Played(SoundCue.PlayerRecover);
            yield return WaitSeconds(3f);
            report.Check(breath.Ratio == 1f && hud.BreathShown == 0f && audio.Played(SoundCue.PlayerBreath) + audio.Played(SoundCue.PlayerRecover) == silent && full > 80f,
                "with full breath line and sound are gone", $"{breath.Current:F0}, line {hud.BreathShown:F2}");

            // 9. Restart and defeat begin with full breath.
            for (int round = 0; round < 2; round++)
            {
                bool defeat = round == 1;
                for (float t = 0f; t < 6f; t += Time.deltaTime) { Steer(true, 1f); yield return null; }
                bot.Stop();
                float used = breath.Current;
                if (defeat)
                {
                    Unshield();
                    motor.GetComponent<Health>().ApplyDamage(1000);
                    yield return null;
                    float dead = breath.Current;
                    for (int i = 0; i < 40; i++) yield return null;
                    report.Check(Mathf.Approximately(dead, breath.Current) || Time.timeScale == 0f, "a defeated player does not recover", $"{dead:F1} then {breath.Current:F1}");
                }
                int loads = sceneLoads;
                FindFirstObjectByType<GameSession>().Restart();
                for (int i = 0; i < 900 && sceneLoads == loads; i++) yield return null;
                yield return WaitFrames(5);
                bot.Bind();
                bot.CombatEnabled = false;
                motor = bot.Motor;
                breath = motor.GetComponent<PlayerStamina>();
                report.Check(sceneLoads != loads && breath && breath.Ratio == 1f && !breath.IsExhausted && used < 60f, defeat ? "after a defeat the chapter begins with full breath" : "a restart begins with full breath", $"{used:F0} before, {breath.Current:F0} after");
                yield return WaitForTitle();
                Shield(); NobodyElse();
                hud = FindFirstObjectByType<SandboxHud>();
                if (NavMesh.SamplePosition(room, out NavMeshHit again, 2f, NavMesh.AllAreas)) motor.Teleport(again.position + Vector3.up * 0.05f, 0f);
                yield return WaitSeconds(0.5f);
            }
            Unshield();
        }
    }
}
#endif
