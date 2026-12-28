#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Companion;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// TLS-FINAL-INTEGRATION-AND-SUBMISSION-01: the recorded enemy voices, the footsteps that follow the feet, the new loops,
    /// the one low passage of the game and the ammunition that lies about. What it sounds like is for people to judge; here it
    /// is counted what plays, when, how often and how many at once.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static readonly SoundCue[] NpcVoices =
        {
            SoundCue.RunnerIdle, SoundCue.RunnerInvestigate, SoundCue.RunnerDetect, SoundCue.RunnerChase, SoundCue.RunnerAttack, SoundCue.RunnerDeath, SoundCue.RunnerHurt,
            SoundCue.ListenerIdle, SoundCue.ListenerInvestigate, SoundCue.ListenerNotice, SoundCue.ListenerDetect, SoundCue.ListenerChase, SoundCue.ListenerAttack, SoundCue.ListenerDeath, SoundCue.ListenerHurt
        };
        private static readonly SoundCue[] RetiredVoices = { SoundCue.RunnerBreath, SoundCue.ListenerRattle };
        private static readonly SoundCue[] MorganCues =
        {
            SoundCue.MorganStepWalk, SoundCue.MorganStepRun, SoundCue.MorganStepSprint, SoundCue.MorganStepCrouch, SoundCue.MorganStepGrassWalk,
            SoundCue.MorganStepGrassRun, SoundCue.MorganStepDirtWalk, SoundCue.MorganStepDirtRun, SoundCue.MorganStepMetalWalk, SoundCue.MorganStepMetalRun
        };

        private static int PlayedOf(params SoundCue[] cues) => cues.Sum(c => Sound.Played(c));
        private static int SourcesInGame => FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        private static string Heard(IEnumerable<SoundCue> cues) => string.Join(", ", cues.Where(c => Sound.Played(c) > 0).Select(c => $"{c} {Sound.Played(c)}"));

        // ================================================================ scenario "npc-audio"

        private IEnumerator NpcAudioScenario()
        {
            report.Info("=== scenario npc-audio: recorded voices of Runner and Listener in real time on the roof");
            ChapterCarryOver.Clear();
            Random.InitState(11);
            yield return LoadScene("LastSignal");
            if (!bot.Bind()) { Abort("player present", "LastSignal"); yield break; }
            AudioDirector audio = Sound;
            bot.CombatEnabled = bot.UseKits = false;
            npcs.Quiet = quietObservers = true;
            FindNpcPrefabs();
            report.Intervention(E2EEvidence.ApiProbe, "place enemies on the roof, publish noises and damage directly");
            yield return WaitReal(ScreenFader_Clear, 8f);
            yield return WaitReal(() => audio.SfxReady, AudioTimeout);

            string[] missing = NpcVoices.Where(c => !audio.IsRecorded(c)).Select(c => c.ToString()).ToArray();
            report.Check(missing.Length == 0, "all 15 enemy voices are recordings", missing.Length == 0 ? "" : string.Join(", ", missing));
            report.Check(RetiredVoices.All(c => SoundLibrary.Spec(c).Volume == 0f), "the old breath and rattle are silent in the table");
            int sources = SourcesInGame, voices = audio.VoiceCount;

            // The limits of the table run on the real clock, so this scenario does as well.
            float capture = Time.captureDeltaTime;
            Time.captureDeltaTime = 0f;
            try
            {
                yield return Quiet("one Runner", 1, 0);
                yield return Quiet("one Listener", 0, 1);
                yield return Quiet("three enemies", 2, 1);
                yield return Quiet("five enemies", 3, 2);
                yield return Notices();
                yield return AllAtOnce();
                yield return HitsAndDeath();
            }
            finally { Time.captureDeltaTime = capture; }

            report.Check(PlayedOf(RetiredVoices) == 0, "no old breath or rattle was played in the whole scenario");
            report.Check(audio.VoiceCount == voices && SourcesInGame == sources, "no sound source was added or left behind", $"{sources} before, {SourcesInGame} after, pool {audio.VoiceCount}");
            report.Check(!audio.Play(SoundCue.RunnerDetect, bot.Position + Vector3.right * 60f, null), "a cry 60 m away is not played at all", $"range {SoundLibrary.Spec(SoundCue.RunnerDetect).MaxDistance} m", E2EEvidence.ApiProbe);
            NpcBrain last = Place(runnerPrefab, StripEast, 270f);
            yield return WaitReal(() => last.GetComponent<NpcAudio>(), 2f);
            audio.Play(SoundCue.RunnerChase, last.transform.position + Vector3.up, last.transform);
            int before = audio.ActiveNpcVoices;
            placed.Clear();
            yield return LoadScene("LastSignal");
            report.Check(before > 0 && audio.ActiveNpcVoices == 0 && audio.VoiceCount == voices, "a new scene starts without the voices of the old one", $"{before} before, {audio.ActiveNpcVoices} after");
            bot.Bind();
            bot.CombatEnabled = bot.UseKits = true;
            npcs.Quiet = quietObservers = false;
        }

        /// <summary>Half a minute beside enemies that do not know of the player.</summary>
        private IEnumerator Quiet(string who, int runners, int listeners)
        {
            Put(BehindRelay);
            for (int i = 0; i < runners + listeners; i++)
                Place(i < runners ? runnerPrefab : listenerPrefab, StripWest + new Vector3(i * 1.7f, 0f, i % 2 * 0.8f), 90f);
            yield return WaitReal(() => placed.All(n => n.GetComponent<NpcAudio>()), 2f);
            yield return WaitReal(() => Sound.ActiveNpcVoices == 0, 5f); // the last cries of the enemies before
            Sound.ResetStats();
            var starts = new List<float>();
            int most = 0, count = 0, seen = 0;
            for (float t = 0f; t < 30f; t += Time.deltaTime)
            {
                KeepAlive();
                most = Mathf.Max(most, Sound.ActiveNpcVoices);
                int now = PlayedOf(SoundCue.RunnerIdle, SoundCue.ListenerIdle);
                if (now > count) { starts.Add(t); count = now; }
                seen += placed.Count(n => n.State is NpcState.Chase or NpcState.Attack);
                yield return null;
            }
            float closest = starts.Count < 2 ? 99f : starts.Zip(starts.Skip(1), (a, b) => b - a).Min();
            int other = PlayedOf(NpcVoices) - count;
            report.Check(seen == 0 && other == 0 && most <= 1 && count <= 5 && closest > 4.9f, $"30 s beside {who}: seldom a voice, never two at once",
                $"{count} quiet voices at {string.Join(" ", starts.Select(s => $"{s:F1}"))} s, most at once {most}, other voices {other}, steps {PlayedOf(SoundCue.RunnerStep, SoundCue.ListenerStep)}, out of range {Sound.Culled(SoundCue.RunnerIdle) + Sound.Culled(SoundCue.ListenerIdle)}, frames in which one hunted {seen}");
            yield return ClearPlaced();
        }

        /// <summary>A Listener that hears something for the first time gives one sign of it, and the search sounds come later.</summary>
        private IEnumerator Notices()
        {
            Put(BehindRelay);
            NpcBrain listener = Place(listenerPrefab, StripWest, 90f);
            yield return WaitReal(() => listener.GetComponent<NpcAudio>(), 2f);
            yield return WaitReal(() => false, 1f);
            Sound.ResetStats();
            SoundBus.Publish(StripWest + Vector3.right * 6f, 12f, SoundKind.Walk, null);
            yield return WaitReal(() => PlayedOf(SoundCue.ListenerNotice) > 0, 2f);
            int first = PlayedOf(SoundCue.ListenerNotice), together = PlayedOf(SoundCue.ListenerInvestigate);
            yield return WaitReal(() => false, 0.6f);
            together += PlayedOf(SoundCue.ListenerInvestigate);
            for (int i = 0; i < 3; i++) { SoundBus.Publish(StripWest + Vector3.right * (5f - i), 12f, SoundKind.Walk, null); yield return WaitReal(() => false, 1.4f); }
            report.Check(first == 1 && together == 0 && PlayedOf(SoundCue.ListenerNotice) == 1, "a Listener notices a noise once, without a second voice over it",
                $"notice {PlayedOf(SoundCue.ListenerNotice)}, search voices {PlayedOf(SoundCue.ListenerInvestigate)}, state {listener.State}", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
        }

        /// <summary>Five enemies see or hear the player in the same moment and hunt for twenty seconds.</summary>
        private IEnumerator AllAtOnce()
        {
            Put(StripWest);
            Sound.ResetStats();
            int attacks = 0, mostDetect = 0, mostChase = 0, mostAttack = 0, most = 0;
            for (int i = 0; i < 5; i++)
            {
                NpcBrain npc = Place(i < 3 ? runnerPrefab : listenerPrefab, StripWest + new Vector3(8f + i * 1.2f, 0f, i % 2 * 0.8f), 270f);
                npc.AttackStarted += () => attacks++;
            }
            yield return WaitReal(() => placed.All(n => n.GetComponent<NpcAudio>()), 2f);
            SoundBus.Publish(bot.Position, 25f, SoundKind.Gunshot, bot.Player);
            for (float t = 0f; t < 20f; t += Time.deltaTime)
            {
                KeepAlive();
                if (Time.frameCount % 60 == 0) SoundBus.Publish(bot.Position, 10f, SoundKind.Run, bot.Player);
                mostDetect = Mathf.Max(mostDetect, Sound.InstancesOf(SoundCue.RunnerDetect), Sound.InstancesOf(SoundCue.ListenerDetect));
                mostChase = Mathf.Max(mostChase, Sound.InstancesOf(SoundCue.RunnerChase) + Sound.InstancesOf(SoundCue.ListenerChase));
                mostAttack = Mathf.Max(mostAttack, Sound.InstancesOf(SoundCue.RunnerAttack) + Sound.InstancesOf(SoundCue.ListenerAttack));
                most = Mathf.Max(most, Sound.ActiveNpcVoices);
                yield return null;
            }
            int cries = PlayedOf(SoundCue.RunnerAttack, SoundCue.ListenerAttack), held = Sound.Limited(SoundCue.RunnerAttack) + Sound.Limited(SoundCue.ListenerAttack);
            report.Check(PlayedOf(SoundCue.RunnerDetect) >= 1 && mostDetect <= 1 && mostChase <= 3 && mostAttack <= 4 && most <= 6, "five enemies at once do not become a choir",
                $"detected {PlayedOf(SoundCue.RunnerDetect)}+{PlayedOf(SoundCue.ListenerDetect)}, hunting voices {PlayedOf(SoundCue.RunnerChase)}+{PlayedOf(SoundCue.ListenerChase)}, at once at most: detect {mostDetect}, hunt {mostChase}, attack {mostAttack}, all {most}");
            report.Check(attacks > 3 && cries > 0 && cries + held >= attacks, "every attack asks for its voice", $"{attacks} attacks, {cries} heard, {held} held back by the limit");
            report.Info("heard in 20 s with five: " + Heard(NpcVoices));
            yield return ClearPlaced();
        }

        private IEnumerator HitsAndDeath()
        {
            foreach (bool runner in new[] { true, false })
            {
                Put(BehindRelay);
                SoundCue hurt = runner ? SoundCue.RunnerHurt : SoundCue.ListenerHurt, death = runner ? SoundCue.RunnerDeath : SoundCue.ListenerDeath;
                int hits = 0;
                Sound.ResetStats();
                for (int n = 0; n < 5; n++)
                {
                    NpcBrain npc = Place(runner ? runnerPrefab : listenerPrefab, StripWest, 90f);
                    yield return WaitReal(() => npc.GetComponent<NpcAudio>(), 2f);
                    var body = npc.GetComponent<Health>();
                    for (int i = 0; i < 4; i++) { body.ApplyDamage(1); hits++; yield return WaitReal(() => false, 0.9f); }
                    body.ApplyDamage(body.Maximum * 2);
                    yield return WaitReal(() => false, 0.7f);
                }
                int flesh = Sound.Played(SoundCue.HitFlesh), cries = Sound.Played(hurt), deaths = Sound.Played(death);
                report.Check(flesh == hits && cries > 2 && cries < hits - 2 && deaths == 5, $"{(runner ? "Runner" : "Listener")}: every hit is heard, about every second one has a voice, one cry for a death",
                    $"{hits} hits, {flesh} impacts, {cries} voices, 5 deaths, {deaths} cries", E2EEvidence.ApiProbe);
                yield return ClearPlaced();
            }
        }

        // ================================================================ scenario "steps"

        /// <summary>Counts the steps of the animation by its own clock: two of them in every cycle of a clip.</summary>
        private IEnumerator StepsScenario()
        {
            report.Info("=== scenario steps: the sound of a step comes when the foot comes down, for the player and for Morgan");
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            NobodyElse();
            CompleteUntilExit("ForgottenCity");
            AudioDirector audio = Sound;
            yield return WaitReal(() => audio.SfxReady, AudioTimeout);
            PlayerMotor motor = bot.Motor;
            Animator model = PlayerModel;
            var breath = motor.GetComponent<PlayerStamina>();
            Vector3 street = OnGround(new Vector3(4f, 5f, -84f)) + Vector3.up * 0.05f;
            bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.None);
            var noises = new List<SoundEvent>();
            int hers = 0;
            void Listen(SoundEvent e)
            {
                if (e.Source == bot.Player) noises.Add(e);
                else if (e.Source && Her && e.Source.transform.root == Her.transform.root) hers++;
            }
            SoundBus.Published += Listen;

            Transform[] feet = { model.GetBoneTransform(HumanBodyBones.LeftFoot), model.GetBoneTransform(HumanBodyBones.LeftToes), model.GetBoneTransform(HumanBodyBones.RightFoot), model.GetBoneTransform(HumanBodyBones.RightToes) };
            float Lowest(Animator who, Transform[] f, float ankle, float toe) => f.Select((b, i) => b.position.y - who.transform.position.y - (i % 2 == 0 ? ankle : toe)).Min();

            var ways = new (string name, WeaponSlot slot, Vector2 move, bool sprint, bool crouch, bool aim, float radius, float every)[]
            {
                ("walk", WeaponSlot.None, Vector2.up, false, false, false, 4f, 0.5f), ("walk back", WeaponSlot.None, Vector2.down, false, false, false, 4f, 0.5f),
                ("walk left", WeaponSlot.None, Vector2.left, false, false, false, 4f, 0.5f), ("walk right", WeaponSlot.None, Vector2.right, false, false, false, 4f, 0.5f),
                ("walk diagonal", WeaponSlot.None, new Vector2(0.7f, 0.7f), false, false, false, 4f, 0.5f), ("run", WeaponSlot.None, Vector2.up, true, false, false, 10f, 0.33f),
                ("walk with pistol", WeaponSlot.Pistol, Vector2.up, false, false, false, 4f, 0.5f), ("run with pistol", WeaponSlot.Pistol, Vector2.up, true, false, false, 10f, 0.33f),
                ("walk aiming", WeaponSlot.Pistol, Vector2.up, false, false, true, 4f, 0.5f), ("aiming back", WeaponSlot.Pistol, Vector2.down, false, false, true, 4f, 0.5f),
                ("walk with axe", WeaponSlot.Axe, Vector2.up, false, false, false, 4f, 0.5f), ("run with axe", WeaponSlot.Axe, Vector2.up, true, false, false, 10f, 0.33f),
                ("crouch", WeaponSlot.None, Vector2.up, false, true, false, 1.5f, 0.7f), ("crouch back", WeaponSlot.None, Vector2.down, false, true, false, 1.5f, 0.7f),
                ("crouch left", WeaponSlot.None, Vector2.left, false, true, false, 1.5f, 0.7f), ("crouch aiming", WeaponSlot.Pistol, Vector2.up, false, true, true, 1.5f, 0.7f),
                ("crouch with axe", WeaponSlot.Axe, Vector2.up, false, true, false, 1.5f, 0.7f)
            };
            float capture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            foreach (var w in ways)
            {
                Put(w.move.y < 0f ? OnGround(street + Vector3.forward * 14f) + Vector3.up * 0.05f : street);
                bot.Camera.SetLook(0f, 4f);
                bot.Inventory.TryEquip(w.slot);
                breath.Refill();
                if (motor.IsCrouching != w.crouch) yield return input.Tap(Key.C);
                yield return WaitSeconds(0.7f);
                input.HoldAim(w.aim);
                motor.ScriptedMove = w.move;
                motor.ScriptedSprint = w.sprint;
                yield return WaitSeconds(0.9f);
                int before = PlayedOf(SoundCue.StepWalk, SoundCue.StepRun) + Sound.Limited(SoundCue.StepWalk) + Sound.Limited(SoundCue.StepRun), was = before;
                noises.Clear();
                float cycles = 0f, clock = model.GetCurrentAnimatorStateInfo(0).normalizedTime, worst = 0f, last = -1f, shortest = 9f, longest = 0f, t = 0f, pace = 0f;
                int state = model.GetCurrentAnimatorStateInfo(0).fullPathHash;
                for (; t < 3f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    AnimatorStateInfo now = model.GetCurrentAnimatorStateInfo(0);
                    if (now.fullPathHash == state) cycles += Mathf.Max(0f, now.normalizedTime - clock);
                    state = now.fullPathHash;
                    clock = now.normalizedTime;
                    pace = Mathf.Max(pace, motor.PlanarSpeed);
                    int steps = PlayedOf(SoundCue.StepWalk, SoundCue.StepRun) + Sound.Limited(SoundCue.StepWalk) + Sound.Limited(SoundCue.StepRun);
                    if (steps == was) continue;
                    was = steps;
                    worst = Mathf.Max(worst, Lowest(model, feet, 0.11f, 0.009f));
                    if (last >= 0f) { shortest = Mathf.Min(shortest, t - last); longest = Mathf.Max(longest, t - last); }
                    last = t;
                }
                int heard = was - before;
                float expected = cycles * 2f;
                report.Check(expected > 4f && Mathf.Abs(heard - expected) <= 1.6f && worst < 0.03f, $"{w.name}: one sound for every step of the body",
                    $"{heard} sounds, {expected:F1} steps in {t:F1} s at {pace:F1} m/s, gaps {shortest:F2}-{longest:F2} s, a foot at most {worst * 100f:F1} cm over the ground when it sounds");
                float[] gaps = noises.Zip(noises.Skip(1), (a, b) => b.Time - a.Time).ToArray();
                report.Check(noises.Count >= 3 && noises.All(n => Mathf.Approximately(n.Radius, w.radius)) && gaps.All(g => Mathf.Abs(g - w.every) < 0.035f), $"{w.name}: enemies hear exactly what they heard before",
                    $"{noises.Count} noises, radius {string.Join("/", noises.Select(n => n.Radius).Distinct())} m, every {(gaps.Length > 0 ? gaps.Average() : 0f):F3} s, wanted {w.radius} m and {w.every} s");
                motor.ScriptedMove = null;
                motor.ScriptedSprint = false;
                input.HoldAim(false);
                yield return WaitSeconds(0.6f);
                int still = PlayedOf(SoundCue.StepWalk, SoundCue.StepRun);
                yield return WaitSeconds(1.2f);
                if (PlayedOf(SoundCue.StepWalk, SoundCue.StepRun) != still) report.Fail($"{w.name}: silent while standing", $"{PlayedOf(SoundCue.StepWalk, SoundCue.StepRun) - still} steps");
            }
            report.Check(true, "standing still after each of them makes no step");
            if (motor.IsCrouching) yield return input.Tap(Key.C);

            // In the air there is nothing to step on.
            Put(street);
            yield return WaitSeconds(0.6f);
            motor.ScriptedMove = Vector2.up;
            yield return WaitSeconds(0.8f);
            int air = 0, jumps = 0;
            for (int i = 0; i < 4; i++)
            {
                int landed = PlayedOf(SoundCue.StepWalk, SoundCue.StepRun);
                yield return input.Tap(Key.Space);
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    int now = PlayedOf(SoundCue.StepWalk, SoundCue.StepRun);
                    if (!motor.IsGrounded && t > 0.12f && now > landed) air += now - landed;
                    if (!motor.IsGrounded && t is > 0.12f and < 0.15f) jumps++;
                    landed = now;
                }
            }
            motor.ScriptedMove = null;
            report.Check(jumps > 0 && air == 0, "no steps in the air", $"{air} in 4 jumps");

            // Morgan beside a walking, running and crouching player.
            Animator she = Her.GetComponentInChildren<Animator>();
            Transform[] herFeet = { she.GetBoneTransform(HumanBodyBones.LeftFoot), she.GetBoneTransform(HumanBodyBones.LeftToes), she.GetBoneTransform(HumanBodyBones.RightFoot), she.GetBoneTransform(HumanBodyBones.RightToes) };
            report.Check(MorganCues.All(audio.IsRecorded), "all steps of Morgan are recordings", $"{MorganCues.Length} kinds");
            var heardOnGrass = 0;
            foreach ((string name, Vector3 at, float yaw, bool sprint, bool crouch) in new[]
                     { ("walk", street, 0f, false, false), ("run", street, 0f, true, false), ("crouch", street, 0f, false, true), ("walk on grass", new Vector3(-80f, 8f, -258f), 50f, false, false) })
            {
                Vector3 from = OnGround(at) + Vector3.up * 0.05f;
                Put(from, yaw); bot.Camera.SetLook(yaw, 4f); breath.Refill();
                Her.SetCinematic(true); Her.MoveForShot(new Pose(OnGround(from + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-1.2f, 0.5f, -1.6f)), Quaternion.Euler(0f, yaw, 0f)), false); Her.SetCinematic(false);
                if (motor.IsCrouching != crouch) yield return input.Tap(Key.C);
                yield return WaitSeconds(1f);
                motor.ScriptedMove = Vector2.up; motor.ScriptedSprint = sprint;
                yield return WaitSeconds(1.2f);
                audio.ResetStats();
                float worst = 0f, t = 0f, fastest = 0f, cycles = 0f, last = -1f, shortest = 9f; int was = 0; AnimatorStateInfo clock = she.GetCurrentAnimatorStateInfo(0);
                for (; t < 3f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    AnimatorStateInfo now = she.GetCurrentAnimatorStateInfo(0);
                    if (now.fullPathHash == clock.fullPathHash) cycles += Mathf.Max(0f, now.normalizedTime - clock.normalizedTime);
                    clock = now; fastest = Mathf.Max(fastest, Her.Pace);
                    int steps = MorganCues.Sum(c => audio.Played(c) + audio.Limited(c) + audio.Culled(c));
                    if (steps == was) continue;
                    was = steps;
                    worst = Mathf.Max(worst, Lowest(she, herFeet, 0.09f, 0.048f));
                    if (last >= 0f) shortest = Mathf.Min(shortest, t - last);
                    last = t;
                }
                float expected = cycles * (crouch ? 10f : 2f); // her crouched walk holds five double steps
                if (name.Contains("grass")) heardOnGrass = PlayedOf(SoundCue.MorganStepGrassWalk, SoundCue.MorganStepGrassRun);
                report.Check(was > 3 && Mathf.Abs(was - expected) <= Mathf.Max(1.6f, expected * 0.15f) && worst < 0.03f, $"Morgan, {name}: one sound for every step of her body",
                    $"{was} sounds, {expected:F1} steps in {t:F1} s at up to {fastest:F1} m/s, shortest gap {shortest:F2} s, a foot at most {worst * 100f:F1} cm over the ground, {Heard(MorganCues)}");
                motor.ScriptedMove = null; motor.ScriptedSprint = false;
                yield return WaitSeconds(2.5f);
                int rest = MorganCues.Sum(c => audio.Played(c)), standing = 0; float stood = 0f;
                for (float s = 0f; s < 2.5f; s += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    int now = MorganCues.Sum(c => audio.Played(c));
                    // She may still take a step to her place beside the player.
                    stood = Her.Pace < 0.1f ? stood + Time.deltaTime : 0f;
                    if (now > rest && stood > 0.1f) standing += now - rest;
                    rest = now;
                }
                report.Check(standing == 0, $"Morgan, {name}: silent when she stands", $"{standing} steps, {Her.Pace:F1} m/s");
            }
            if (motor.IsCrouching) yield return input.Tap(Key.C);
            report.Check(heardOnGrass > 0, "on grass she sounds like grass", $"{heardOnGrass} steps");
            audio.ResetStats();
            Her.SetCinematic(true);
            for (float t = 0f; t < 2f; t += Time.deltaTime) { Her.MoveForShot(new Pose(OnGround(street + Vector3.forward * t * 1.5f), Quaternion.identity), false); yield return null; }
            report.Check(PlayedOf(MorganCues) == 0, "Morgan is silent while a director leads her", $"{PlayedOf(MorganCues)} steps", E2EEvidence.ApiProbe);
            Her.SetCinematic(false);
            report.Check(hers == 0, "enemies hear nothing of Morgan", $"{hers} noises");
            SoundBus.Published -= Listen;
            Time.captureDeltaTime = capture;
        }

        // ================================================================ scenario "beds"

        /// <summary>The loops of the four chapters, the levels both owners agreed on and what lies about to shoot with.</summary>
        private IEnumerator BedsScenario()
        {
            report.Info("=== scenario beds: loops, agreed levels, the low shutter and the ammunition of all chapters");
            (SoundCue cue, float volume)[] agreed =
            {
                (SoundCue.PlayerBreath, 0.325f), (SoundCue.PlayerRecover, 0.234f), (SoundCue.StepWalk, 0.42f), (SoundCue.StepRun, 0.5f), (SoundCue.DryFire, 0.45f), (SoundCue.BottleBreak, 0.8f),
                (SoundCue.PhasesLive, 0.55f), (SoundCue.PlayerHurt, 0.95f), (SoundCue.RunnerIdle, 0.5f), (SoundCue.ListenerIdle, 0.52f), (SoundCue.RunnerDetect, 0.62f), (SoundCue.ListenerDetect, 0.6f),
                (SoundCue.RunnerChase, 0.52f), (SoundCue.ListenerChase, 0.52f), (SoundCue.RunnerAttack, 0.7f), (SoundCue.ListenerAttack, 0.7f), (SoundCue.RunnerDeath, 0.55f), (SoundCue.ListenerDeath, 0.55f),
                (SoundCue.RunnerHurt, 0.45f), (SoundCue.ListenerHurt, 0.45f), (SoundCue.RunnerInvestigate, 0.5f), (SoundCue.ListenerInvestigate, 0.55f), (SoundCue.ListenerNotice, 0.55f),
                (SoundCue.MorganStepWalk, 0.38f), (SoundCue.MorganStepRun, 0.48f), (SoundCue.MorganStepSprint, 0.52f), (SoundCue.MorganStepCrouch, 0.18f)
            };
            string wrong = string.Join(", ", agreed.Where(a => !Mathf.Approximately(SoundLibrary.Spec(a.cue).Volume, a.volume)).Select(a => $"{a.cue} {SoundLibrary.Spec(a.cue).Volume}"));
            report.Check(wrong == "", "levels as agreed", wrong == "" ? $"{agreed.Length} cues, breath 0.325 and 0.234" : wrong);
            int all = 0, sources = 0;
            foreach (string chapter in ChapterOrder)
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                AudioDirector audio = Sound;
                yield return WaitReal(() => audio.SfxReady && audio.CalmClip == chapter + "Calm" && audio.AmbienceClip == chapter + "Ambience" && audio.MusicPlaying && audio.AmbiencePlaying, AudioTimeout);
                AudioSource[] beds = audio.GetComponentsInChildren<AudioSource>(true).Where(s => s.isPlaying && s.loop && s.clip && s.clip.length > 20f).ToArray();
                var calmTrack = (MusicTrack)Enum.Parse(typeof(MusicTrack), chapter + "Calm"); var bedTrack = (MusicTrack)Enum.Parse(typeof(MusicTrack), chapter + "Ambience");
                report.Check(audio.IsRecorded(calmTrack) && audio.IsRecorded(bedTrack) && beds.Count(s => s.clip.name.Contains("Calm")) == 1 && beds.Count(s => s.clip.name.Contains("Ambience")) == 1,
                    $"{chapter}: one new calm loop and one new ambience, nothing twice", string.Join(", ", beds.Select(s => $"{s.clip.name} {s.clip.length:F0} s {s.volume:F2}")));
                if (sources == 0) sources = SourcesInGame;

                int here = 0; var parts = new List<string>();
                foreach (Pickup p in ChapterPickups().Where(p => p.Config).OrderBy(p => p.name))
                {
                    if (p.Config.ItemKind is not (PickupConfig.Kind.Ammo or PickupConfig.Kind.Weapon)) continue;
                    here += p.Config.AmmoAmount; parts.Add($"{p.name} {p.Config.AmmoAmount}");
                }
                all += here;
                report.Info($"AMMO\t{chapter}\t{here}\t{string.Join(", ", parts)}");
            }
            report.Check(all is >= 118 and <= 134, "ammunition in the whole game", $"{all} rounds");
        }

        // ================================================================ scenario "low-gate"

        /// <summary>The hanging shutter of the freight yard is the only place where one has to crouch. The skin of both, not only the capsule, stays below it.</summary>
        private IEnumerator LowGateScenario()
        {
            report.Info("=== scenario low-gate: crouched below the hanging shutter, measured on the drawn body");
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            NobodyElse();
            CompleteUntilExit("ForgottenCity");
            Vector3 south = OnGround(new Vector3(-35.3f, 5f, -143f)) + Vector3.up * 0.05f;
            PlayerMotor motor = bot.Motor;
            bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.None);
            var baked = new Mesh();
            float Top(Animator who)
            {
                float top = 0f;
                foreach (SkinnedMeshRenderer s in who.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!s.isVisible && s.name.Contains("LOD")) continue;
                    s.BakeMesh(baked, true);
                    foreach (Vector3 v in baked.vertices) top = Mathf.Max(top, s.transform.TransformPoint(v).y);
                }
                return top;
            }
            foreach ((string name, WeaponSlot slot, bool aim) in new[] { ("empty hands", WeaponSlot.None, false), ("pistol raised", WeaponSlot.Pistol, true), ("axe", WeaponSlot.Axe, false) })
            {
                Put(south, 0f); bot.Camera.SetLook(0f, 4f); bot.Inventory.TryEquip(slot);
                if (!motor.IsCrouching) yield return input.Tap(Key.C);
                yield return WaitSeconds(1f);
                input.HoldAim(aim);
                motor.ScriptedMove = Vector2.up;
                float room = 9f, height = 0f; int below = 0; bool pictured = false; Animator model = PlayerModel;
                for (float t = 0f; t < 7f && bot.Position.z < -135.5f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    Vector3 head = model.GetBoneTransform(HumanBodyBones.Head).position;
                    if (!Physics.Raycast(new Vector3(head.x, bot.Position.y + 0.3f, head.z), Vector3.up, out RaycastHit roof, 2f, Solid, QueryTriggerInteraction.Ignore)) continue;
                    below++;
                    float top = Top(model);
                    height = Mathf.Max(height, top - bot.Position.y); room = Mathf.Min(room, roof.point.y - top);
                    if (!pictured) { pictured = true; yield return Picture($"low-gate-{slot}"); }
                }
                motor.ScriptedMove = null; input.HoldAim(false);
                report.Check(below > 5 && room > 0.05f && motor.IsCrouching && bot.Position.z > -138f, $"{name}: through the low gate without the head in it",
                    $"{below} frames below it, drawn body {height:F2} m, least room {room * 100f:F0} cm, arrived at {bot.Position:F1}");
                yield return WaitSeconds(0.5f);
            }
            // Morgan follows through the same gate.
            Put(south, 0f); bot.Camera.SetLook(0f, 4f);
            Her.SetCinematic(true); Her.MoveForShot(new Pose(OnGround(south + new Vector3(0f, 0.5f, -1.8f)), Quaternion.identity), false); Her.SetCinematic(false);
            if (!motor.IsCrouching) yield return input.Tap(Key.C);
            yield return WaitSeconds(1f);
            motor.ScriptedMove = Vector2.up;
            Animator she = Her.GetComponentInChildren<Animator>(); float hers = 9f, tall = 0f; int frames = 0;
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                if (bot.Position.z > -134f) motor.ScriptedMove = null;
                yield return new WaitForEndOfFrame();
                Vector3 head = she.GetBoneTransform(HumanBodyBones.Head).position;
                if (!Physics.Raycast(new Vector3(head.x, Her.transform.position.y + 0.3f, head.z), Vector3.up, out RaycastHit roof, 1.6f, Solid, QueryTriggerInteraction.Ignore) || roof.collider.transform.IsChildOf(Her.transform)) continue;
                frames++; float top = Top(she); tall = Mathf.Max(tall, top - Her.transform.position.y); hers = Mathf.Min(hers, roof.point.y - top);
                if (frames == 4) yield return Picture("low-gate-morgan");
            }
            motor.ScriptedMove = null;
            // Out of the picture she takes her place behind the player instead of walking there.
            report.Check(HerGap < 5f && (frames == 0 || hers > 0.05f), "Morgan comes along through the low gate, never with her head in it", $"{frames} frames below it, drawn body {tall:F2} m, least room {hers * 100f:F0} cm, gap at the end {HerGap:F1} m");
            Destroy(baked);
        }

        // ================================================================ scenario "defense-low"

        /// <summary>
        /// The ninety seconds for someone who arrives nearly empty and overlooks things: 8 loaded and 6 more, one kit, and only
        /// every second pack on the roof found before the radio call. The rest may be fetched during the fight, as always.
        /// </summary>
        private IEnumerator DefenseLowScenario()
        {
            var outcome = new List<string>(); int won = 0, dry = 0;
            foreach ((string label, float miss, float reaction, float interval, int seed) in new[] { ("careful", 0.25f, 0.3f, 0.35f, 5), ("careful", 0.25f, 0.3f, 0.35f, 6), ("average", 0.4f, 0.45f, 0.45f, 5), ("average", 0.4f, 0.45f, 0.45f, 6), ("average", 0.4f, 0.45f, 0.45f, 7) })
            {
                report.Info($"=== scenario defense-low: {label} player with 14 rounds, one kit and half of the packs");
                ChapterCarryOver.Clear(); Random.InitState(seed);
                yield return LoadScene("LastSignal");
                if (!bot.Bind()) { Abort("player present", "LastSignal"); yield break; }
                report.Intervention(E2EEvidence.ApiProbe, "14 rounds, one kit and no bottle instead of the usual start of the chapter");
                bot.Inventory.RestoreState(14, 8, 1, 0, true, null, true, WeaponSlot.Pistol);
                var session = FindFirstObjectByType<GameSession>(); var objectives = FindFirstObjectByType<ObjectiveSystem>();
                yield return WaitReal(ScreenFader_Clear, 8f);
                Pickup[] packs = ChapterPickups().Where(p => p.Config && p.isActiveAndEnabled && p.Config.ItemKind == PickupConfig.Kind.Ammo).OrderBy(p => p.name, StringComparer.Ordinal).ToArray();
                var step = new E2EResult();
                for (int i = 0; i < packs.Length; i += 2) if (packs[i].isActiveAndEnabled) yield return bot.Interact(packs[i], packs[i].GetComponent<Collider>(), step, false);
                int start = bot.Inventory.Ammo;
                var result = new E2EResult();
                yield return Transmit(objectives, result);
                if (!result.Ok) { Abort("radio before the defense", result.Reason); yield break; }
                bot.MissRate = miss; bot.BackAway = bot.NeverTeleport = true; bot.ReactionSeconds = reaction; bot.ShotInterval = interval;
                int lowest = 99; bool watching = true;
                IEnumerator Count() { while (watching && bot.Inventory) { lowest = Mathf.Min(lowest, bot.Inventory.Ammo); yield return null; } }
                StartCoroutine(Count());
                try
                {
                    yield return DefendRoof(FindFirstObjectByType<EnemyWaveSpawner>().RallyPoint.position, () => session.IsOver || IsEvacuating(objectives));
                    yield return WaitFrames(2);
                    if (session.IsPlaying) yield return BoardUnaided(session);
                }
                finally { watching = false; bot.MissRate = bot.ReactionSeconds = bot.ShotInterval = 0f; bot.BackAway = bot.NeverTeleport = false; }
                if (session.State == GameState.Won) won++;
                if (lowest == 0) dry++;
                outcome.Add($"{label} {session.State} hp {bot.Health.Current} rounds {start}->{bot.Inventory.Ammo} lowest {lowest}");
                report.Info("DEFENSE LOW " + outcome[^1]);
                yield return WaitFrames(5);
            }
            report.Check(won >= 4, "the defense can be won by someone who arrives nearly empty and misses packs", $"{won} of 5, without a round at some moment {dry}: {string.Join(" | ", outcome)}", E2EEvidence.InputBypass);
        }
    }
}
#endif
