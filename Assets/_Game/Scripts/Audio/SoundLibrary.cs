using System;
using static TheLastSignal.Audio.Synth;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Original procedural sound design for THE LAST SIGNAL, and the one table with the level, range and limits of every
    /// cue. Effects, ambience beds and music are synthesised here from seeded noise and oscillators, except those that
    /// <see cref="RecordedSounds"/> replaces: enemy voices, Morgan's steps and the calm and ambience loops.
    /// Generators return raw sample buffers (no Unity API), safe for a worker thread.
    /// </summary>
    public static class SoundLibrary
    {
        public const int SfxRate = 44100;
        public const int MusicRate = 22050;
        public const float MusicLoopSeconds = 16f;
        /// <summary>Highest sample peak any generated buffer may have, leaving mix headroom.</summary>
        public const float MaxClipPeak = 0.9f;

        private static readonly CueSpec[] specs = BuildSpecs();

        public static CueSpec Spec(SoundCue cue) => specs[(int)cue];
        public static int CueCount => specs.Length;

        private static CueSpec[] BuildSpecs()
        {
            var s = new CueSpec[Enum.GetValues(typeof(SoundCue)).Length];
            //                                 var  vol   pitch  3D     range inst steal  cool  prio
            s[(int)SoundCue.Gunshot] = new(3, 0.75f, 0.04f, false, 0f, 3, true, 0f, 90);
            s[(int)SoundCue.DryFire] = new(1, 0.45f, 0.03f, false, 0f, 2, true, 0.08f, 60);
            s[(int)SoundCue.Hitmarker] = new(1, 0.4f, 0.02f, false, 0f, 2, true, 0.03f, 70);
            s[(int)SoundCue.HitFlesh] = new(3, 0.6f, 0.08f, true, 30f, 4, true, 0.03f, 65);
            s[(int)SoundCue.PlayerHurt] = new(3, 0.95f, 0.05f, false, 0f, 1, true, 0.25f, 85);
            s[(int)SoundCue.PlayerDeath] = new(1, 0.8f, 0f, false, 0f, 1, false, 1f, 95);
            s[(int)SoundCue.StepWalk] = new(4, 0.42f, 0.07f, false, 0f, 2, true, 0.1f, 30);
            s[(int)SoundCue.StepRun] = new(4, 0.5f, 0.07f, false, 0f, 2, true, 0.1f, 30);
            s[(int)SoundCue.Jump] = new(2, 0.4f, 0.05f, false, 0f, 1, true, 0.2f, 40);
            s[(int)SoundCue.Land] = new(2, 0.6f, 0.05f, false, 0f, 1, true, 0.2f, 45);
            // Enemy voices: levels and limits of Hayrunisa's guide (SES_REHBERI.md). The cooldown is shared by all enemies and
            // is what keeps them from becoming a choir. Nothing else may turn them down a second time.
            s[(int)SoundCue.RunnerIdle] = new(3, 0.5f, 0.045f, true, 20f, 1, false, 6f, 35);
            s[(int)SoundCue.RunnerDetect] = new(3, 0.62f, 0.045f, true, 32f, 1, false, 2.5f, 80);
            s[(int)SoundCue.RunnerChase] = new(3, 0.52f, 0.045f, true, 28f, 2, false, 1.8f, 55);
            s[(int)SoundCue.RunnerAttack] = new(3, 0.7f, 0.045f, true, 20f, 2, true, 0.35f, 75);
            s[(int)SoundCue.RunnerDeath] = new(3, 0.55f, 0.05f, true, 28f, 2, true, 0.3f, 80);
            s[(int)SoundCue.RunnerStep] = new(3, 0.5f, 0.1f, true, 18f, 4, true, 0.05f, 25);
            s[(int)SoundCue.ListenerIdle] = new(3, 0.52f, 0.045f, true, 24f, 1, false, 6f, 35);
            s[(int)SoundCue.ListenerDetect] = new(3, 0.6f, 0.05f, true, 32f, 1, false, 2.5f, 80);
            s[(int)SoundCue.ListenerChase] = new(3, 0.52f, 0.045f, true, 28f, 1, false, 2.5f, 55);
            s[(int)SoundCue.ListenerAttack] = new(3, 0.7f, 0.05f, true, 20f, 2, true, 0.35f, 75);
            s[(int)SoundCue.ListenerDeath] = new(3, 0.55f, 0.05f, true, 28f, 2, true, 0.3f, 80);
            s[(int)SoundCue.ListenerStep] = new(3, 0.4f, 0.1f, true, 14f, 4, true, 0.05f, 25);
            s[(int)SoundCue.BottleThrow] = new(1, 0.45f, 0.06f, false, 0f, 1, true, 0.1f, 50);
            s[(int)SoundCue.BottleBreak] = new(3, 0.8f, 0.05f, true, 50f, 2, true, 0f, 75);
            s[(int)SoundCue.PickupItem] = new(1, 0.5f, 0f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupAmmo] = new(2, 0.55f, 0.03f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupKit] = new(1, 0.55f, 0.02f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupWeapon] = new(1, 0.6f, 0f, false, 0f, 1, true, 0.05f, 65);
            s[(int)SoundCue.KitUse] = new(1, 0.6f, 0f, false, 0f, 1, true, 0.2f, 65);
            s[(int)SoundCue.DoorOpen] = new(2, 0.7f, 0.05f, true, 25f, 2, true, 0.2f, 60);
            s[(int)SoundCue.SwitchClunk] = new(1, 0.7f, 0.03f, true, 20f, 2, true, 0.1f, 55);
            s[(int)SoundCue.GeneratorStart] = new(1, 0.7f, 0f, true, 35f, 1, false, 1f, 70);
            s[(int)SoundCue.GeneratorHum] = new(1, 0.45f, 0f, true, 22f, 1, false, 0f, 50, loop: true);
            s[(int)SoundCue.Alarm] = new(1, 0.55f, 0f, true, 70f, 1, false, 8f, 60);
            s[(int)SoundCue.Radio] = new(1, 0.75f, 0f, true, 22f, 1, false, 1f, 70);
            s[(int)SoundCue.ChapterSting] = new(1, 0.55f, 0f, false, 0f, 1, true, 0f, 60, music: true);
            s[(int)SoundCue.Transition] = new(1, 0.45f, 0f, false, 0f, 1, true, 0.3f, 50, music: true);
            s[(int)SoundCue.Reload] = new(2, 0.6f, 0.01f, false, 0f, 1, true, 0f, 70);
            s[(int)SoundCue.RunnerInvestigate] = new(3, 0.5f, 0.045f, true, 24f, 1, false, 4f, 48);
            s[(int)SoundCue.ListenerInvestigate] = new(3, 0.55f, 0.045f, true, 26f, 1, false, 4f, 48);
            s[(int)SoundCue.AxeSwing] = new(2, 0.5f, 0.05f, false, 0f, 1, true, 0.05f, 55);
            s[(int)SoundCue.WireConnect] = new(2, 0.55f, 0.03f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.WireReject] = new(2, 0.5f, 0.04f, false, 0f, 1, true, 0.1f, 60);
            s[(int)SoundCue.RunnerHurt] = new(4, 0.45f, 0.06f, true, 18f, 1, true, 0.8f, 72);
            s[(int)SoundCue.RunnerBreath] = new(1, 0f, 0.06f, true, 15f, 2, false, 0.12f, 28); // retired, in RunnerIdle now
            s[(int)SoundCue.ListenerHurt] = new(4, 0.45f, 0.05f, true, 18f, 1, true, 0.8f, 72);
            s[(int)SoundCue.ListenerRattle] = new(1, 0f, 0.05f, true, 17f, 2, false, 0.12f, 28); // retired, in ListenerIdle now
            s[(int)SoundCue.AxeHit] = new(4, 0.8f, 0.05f, true, 25f, 2, true, 0.03f, 74);
            s[(int)SoundCue.AxeBlocked] = new(3, 0.6f, 0.06f, true, 25f, 1, true, 0.1f, 66);
            s[(int)SoundCue.BulletImpact] = new(4, 0.5f, 0.09f, true, 35f, 3, true, 0.02f, 52);
            // 65 % of 0.5 and 0.36: the owners' final decision, so do not turn them down again.
            s[(int)SoundCue.PlayerBreath] = new(4, 0.325f, 0.03f, false, 0f, 1, false, 0.5f, 58);
            s[(int)SoundCue.PlayerRecover] = new(3, 0.234f, 0.03f, false, 0f, 1, false, 0.6f, 42);
            s[(int)SoundCue.PhasesLive] = new(1, 0.55f, 0f, false, 0f, 1, true, 0.5f, 76);
            s[(int)SoundCue.RadioStatic] = new(1, 0.4f, 0f, false, 0f, 1, false, 0f, 68, loop: true);
            s[(int)SoundCue.RadioCarrier] = new(1, 0.22f, 0f, false, 0f, 1, false, 0f, 68, loop: true);
            s[(int)SoundCue.RadioDial] = new(3, 0.4f, 0.03f, false, 0f, 2, true, 0.03f, 66);
            s[(int)SoundCue.RadioLock] = new(1, 0.5f, 0f, false, 0f, 1, true, 0.3f, 72);
            s[(int)SoundCue.ListenerNotice] = new(3, 0.55f, 0.045f, true, 26f, 1, false, 4f, 48);
            s[(int)SoundCue.MorganStepWalk] = new(3, 0.38f, 0.05f, true, 16f, 2, true, 0.12f, 28);
            s[(int)SoundCue.MorganStepRun] = new(3, 0.48f, 0.05f, true, 16f, 2, true, 0.12f, 28);
            s[(int)SoundCue.MorganStepSprint] = new(3, 0.52f, 0.05f, true, 16f, 2, true, 0.12f, 28);
            s[(int)SoundCue.MorganStepCrouch] = new(3, 0.18f, 0.05f, true, 16f, 2, true, 0.12f, 28);
            s[(int)SoundCue.MorganStepGrassWalk] = s[(int)SoundCue.MorganStepDirtWalk] = s[(int)SoundCue.MorganStepMetalWalk] = s[(int)SoundCue.MorganStepWalk];
            s[(int)SoundCue.MorganStepGrassRun] = s[(int)SoundCue.MorganStepDirtRun] = s[(int)SoundCue.MorganStepMetalRun] = s[(int)SoundCue.MorganStepRun];
            return s;
        }

        // ================================================================ effects

        /// <summary>Mono buffer at <see cref="SfxRate"/> for one variant of a cue, normalised below <see cref="MaxClipPeak"/>.</summary>
        public static float[] Generate(SoundCue cue, int variant)
        {
            int seed = (int)cue * 7919 + variant * 104729 + 17;
            float[] d = cue switch
            {
                SoundCue.Gunshot => Gunshot(seed, variant),
                SoundCue.DryFire => DryFire(seed),
                SoundCue.Reload => Reload(seed, variant),
                SoundCue.Hitmarker => Tick(2400f, 0.06f, 0.35f),
                SoundCue.HitFlesh => HitFlesh(seed, variant),
                SoundCue.PlayerHurt => Grunt(seed, 0.35f, 118f - variant * 6f, 82f, 0.6f),
                SoundCue.PlayerDeath => PlayerDeath(seed),
                SoundCue.StepWalk or SoundCue.MorganStepWalk or SoundCue.MorganStepCrouch or SoundCue.MorganStepGrassWalk or
                    SoundCue.MorganStepDirtWalk or SoundCue.MorganStepMetalWalk => Step(seed, 850f + variant * 70f, 0.03f, 0.45f),
                SoundCue.StepRun or SoundCue.MorganStepRun or SoundCue.MorganStepSprint or SoundCue.MorganStepGrassRun or
                    SoundCue.MorganStepDirtRun or SoundCue.MorganStepMetalRun => Step(seed, 1500f + variant * 90f, 0.04f, 0.55f),
                SoundCue.Jump => Whoosh(seed, 0.25f, 400f, 1300f, 0.35f),
                SoundCue.Land => Land(seed),
                SoundCue.RunnerIdle or SoundCue.RunnerInvestigate or SoundCue.RunnerDetect or
                SoundCue.RunnerChase or SoundCue.RunnerAttack or SoundCue.RunnerDeath or SoundCue.RunnerHurt => Creature(seed, cue, false),
                SoundCue.ListenerIdle or SoundCue.ListenerInvestigate or SoundCue.ListenerDetect or
                SoundCue.ListenerChase or SoundCue.ListenerAttack or SoundCue.ListenerDeath or SoundCue.ListenerHurt or SoundCue.ListenerNotice => Creature(seed, cue, true),
                SoundCue.RunnerBreath => Rasp(seed),
                SoundCue.ListenerRattle => Rattle(seed),
                SoundCue.AxeHit => AxeHit(seed, variant),
                SoundCue.AxeBlocked => AxeBlocked(seed, variant),
                SoundCue.BulletImpact => BulletImpact(seed, variant),
                SoundCue.PlayerBreath => Breath(seed, 0.36f, 0.5f, 1f),
                SoundCue.PlayerRecover => Breath(seed, 0.62f, 0.85f, 0.35f),
                SoundCue.PhasesLive => PhasesLive(seed),
                SoundCue.RadioStatic => RadioStatic(seed),
                SoundCue.RadioCarrier => RadioCarrier(),
                SoundCue.RadioDial => RadioDial(seed, variant),
                SoundCue.RadioLock => RadioLock(seed),
                SoundCue.RunnerStep => Step(seed, 1100f + variant * 120f, 0.035f, 0.5f, 78f),
                SoundCue.ListenerStep => Drag(seed, variant),
                SoundCue.BottleThrow => Whoosh(seed, 0.3f, 600f, 2200f, 0.45f),
                SoundCue.AxeSwing => Whoosh(seed, 0.32f, 260f, 1550f, 0.6f),
                SoundCue.WireConnect => WireConnect(seed),
                SoundCue.WireReject => WireReject(seed),
                SoundCue.BottleBreak => Glass(seed, variant),
                SoundCue.PickupItem => Chime(new[] { 880f, 1318.5f }, 0.45f, 0.4f),
                SoundCue.PickupAmmo => AmmoClack(seed, variant),
                SoundCue.PickupKit => KitPickup(seed),
                SoundCue.PickupWeapon => WeaponRack(seed),
                SoundCue.KitUse => KitUse(seed),
                SoundCue.DoorOpen => DoorCreak(seed, variant),
                SoundCue.SwitchClunk => Clunk(seed),
                SoundCue.GeneratorStart => GeneratorStart(seed),
                SoundCue.GeneratorHum => GeneratorHum(seed),
                SoundCue.Alarm => Alarm(seed),
                SoundCue.Radio => Radio(seed),
                SoundCue.ChapterSting => ChapterSting(seed),
                SoundCue.Transition => Whoosh(seed, 1.1f, 150f, 2400f, 0.5f, reverse: true),
                _ => new float[64]
            };
            if (!Spec(cue).Loop)
                Declick(d, 1, SfxRate);
            float target = cue switch
            {
                SoundCue.StepWalk or SoundCue.StepRun or SoundCue.ListenerStep or SoundCue.RadioDial => 0.5f,
                SoundCue.Hitmarker or SoundCue.PickupItem => 0.45f,
                _ => 0.85f
            };
            Normalize(d, MathF.Min(target, MaxClipPeak));
            return d;
        }

        private static float[] Gunshot(int seed, int variant)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(1.05f, SfxRate)];
            LowPass crack = default, air = default;
            BandPass body = default, slide = default;
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                // Leave the library's anti-click fade before the attack. Stagger blast, slide and reflections.
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                float noise = rng.Signed();
                float snap = crack.Process(noise, 1800f + 9800f * MathF.Exp(-t / 0.011f), SfxRate);
                float punch = body.Process(noise, 290f + 320f * MathF.Exp(-t / 0.028f), 0.85f, SfxRate);
                phase += Tau * (83f + 4f * variant + 118f * MathF.Exp(-t / 0.014f)) / SfxRate;
                float mechanism = slide.Process(noise, 3100f, 2f, SfxRate);
                float reflection = air.Process(rng.Signed(), 1100f, SfxRate);
                float blast = snap * Env(t, 0.00035f, 0.021f) * 1.18f
                    + (punch * 3.2f + MathF.Sin(phase) * 0.67f) * Env(t, 0.002f, 0.062f);
                float action = t > 0.074f ? mechanism * Env(t - 0.074f, 0.001f, 0.009f) * 0.65f : 0f;
                d[i] = SoftClip(blast + action + reflection * Env(t, 0.03f, 0.19f) * 0.78f);
            }
            Echo(d, 1, SfxRate, 0.097f + 0.006f * variant, 0.22f, 0.13f);
            Room(d, SfxRate, 1.1f, 0.21f);
            return d;
        }

        private static float[] Reload(int seed, int variant)
        {
            var d = new float[Frames(1.6f, SfxRate)];
            void Layer(float seconds, float[] sound, float gain)
            {
                int start = Frames(seconds, SfxRate);
                for (int i = 0; i < sound.Length && start + i < d.Length; i++)
                    d[start + i] += sound[i] * gain;
            }

            Layer(0.04f, AmmoClack(seed, variant), 0.56f);
            Layer(0.17f, Whoosh(seed + 1, 0.32f, 650f, 1800f, 0.42f), 1f);
            Layer(0.68f, Whoosh(seed + 2, 0.33f, 1600f, 750f, 0.48f), 1f);
            Layer(0.96f, Clunk(seed + 3), 0.48f);
            Layer(0.97f, AmmoClack(seed + 4, variant), 0.68f);
            Layer(1.19f, WeaponRack(seed + 5), 0.82f);
            return d;
        }

        /// <summary>Empty chamber: hammer clack plus the trigger spring, with a mid-band body small speakers keep.</summary>
        private static float[] DryFire(int seed)
        {
            var rng = new Rng(seed);
            const float pre = 0.006f, reset = 0.06f; // pre-roll keeps the transient clear of the de-click fade
            int n = Frames(0.3f, SfxRate);
            var d = new float[n];
            BandPass body = default, metal = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate - pre;
                if (t < 0f) continue;
                float hammer = Env(t, 0.0004f, 0.007f);
                float back = t > reset ? 0.65f * Env(t - reset, 0.0004f, 0.006f) : 0f;
                float exc = rng.Signed() * (hammer + back);
                float b = body.Process(exc, 1700f, 2.5f, SfxRate) * 6f;
                float m = metal.Process(exc, 4300f, 6f, SfxRate) * 4f;
                float ring = MathF.Sin(Tau * 2650f * t) * Env(t, 0.0005f, 0.03f) * 0.35f +
                             MathF.Sin(Tau * 3900f * t) * Env(t, 0.0005f, 0.02f) * 0.2f;
                float spring = t > reset ? MathF.Sin(Tau * 1150f * (t - reset)) * Env(t - reset, 0.001f, 0.04f) * 0.3f : 0f;
                d[i] = SoftClip((b + m + ring + spring) * 1.4f);
            }
            Room(d, SfxRate, 0.5f, 0.12f);
            return d;
        }
        /// <summary>A lug pushed home: a dry snap, then the soft mains hum of a live phase that dies away.</summary>
        private static float[] WireConnect(int seed)
        {
            float[] d = new float[Frames(0.5f, SfxRate)];
            float[] snap = Clunk(seed);
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                float hum = (MathF.Sin(Tau * 100f * t) + 0.5f * MathF.Sin(Tau * 200f * t) + 0.25f * MathF.Sin(Tau * 300f * t)) *
                            Env(t - 0.03f, 0.03f, 0.13f) * 0.22f;
                d[i] = SoftClip((i < snap.Length ? snap[i] * 0.8f : 0f) + (t > 0.03f ? hum : 0f));
            }
            return d;
        }

        /// <summary>A short arc: crackling sparks over a harsh buzz.</summary>
        private static float[] WireReject(int seed)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(0.34f, SfxRate)];
            BandPass arc = default;
            float gate = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                if (rng.Signed() > 0.9965f) gate = 1f;
                gate *= 0.9975f;
                float spark = arc.Process(rng.Signed(), 3600f, 1.1f, SfxRate) * (0.35f + gate * 2f);
                float buzz = Saw(Tau * 100f * t, 14) * 0.35f;
                d[i] = SoftClip((spark + buzz) * Env(t, 0.002f, 0.085f) * 1.3f);
            }
            Room(d, SfxRate, 0.5f, 0.12f);
            return d;
        }

        private static float[] Tick(float frequency, float seconds, float gain)
        {
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                d[i] = gain * Env(t, 0.0005f, 0.012f) * (MathF.Sin(Tau * frequency * t) + 0.5f * MathF.Sin(Tau * frequency * 1.5f * t));
            }
            return d;
        }

        private static float[] HitFlesh(int seed, int variant)
        {
            var rng = new Rng(seed);
            int n = Frames(0.28f, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float wet = lp.Process(rng.Signed(), 1300f - variant * 150f, SfxRate) * Env(t, 0.001f, 0.04f) * 2f;
                phase += Tau * (150f - 60f * MathF.Min(1f, t / 0.08f)) / SfxRate;
                d[i] = SoftClip(wet + MathF.Sin(phase) * Env(t, 0.002f, 0.06f));
            }
            return d;
        }

        private static float[] Grunt(int seed, float seconds, float startHz, float endHz, float breath)
        {
            var rng = new Rng(seed);
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass f1 = default, f2 = default, air = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                float hz = startHz + (endHz - startHz) * k + rng.Signed() * 3f;
                phase += Tau * hz / SfxRate;
                float src = Saw(phase, 18);
                float voice = f1.Process(src, 650f, 2.5f, SfxRate) + 0.6f * f2.Process(src, 1150f, 3f, SfxRate);
                float b = air.Process(rng.Signed(), 1600f, 1.2f, SfxRate) * breath;
                d[i] = (voice * 2f + b) * Env(t, 0.02f, seconds * 0.35f);
            }
            return d;
        }

        private static float[] PlayerDeath(int seed)
        {
            float[] g = Grunt(seed, 1.2f, 125f, 60f, 0.8f);
            var rng = new Rng(seed + 1);
            LowPass lp = default;
            for (int i = 0; i < g.Length; i++)
            {
                float t = (float)i / SfxRate - 0.85f;
                if (t > 0f)
                    g[i] += (MathF.Sin(Tau * 55f * t) * 0.8f + lp.Process(rng.Signed(), 500f, SfxRate) * 1.5f) * Env(t, 0.002f, 0.08f);
            }
            Room(g, SfxRate, 1f, 0.3f);
            return g;
        }

        private static float[] Step(int seed, float cutoff, float decay, float grit, float knockHz = 95f)
        {
            var rng = new Rng(seed);
            int n = Frames(0.2f, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float noise = rng.Signed();
                float scuff = lp.Process(noise, cutoff, SfxRate) * Env(t, 0.002f, decay) * 2.2f;
                float knock = MathF.Sin(Tau * knockHz * t) * Env(t, 0.001f, 0.025f) * 0.9f;
                float sand = noise * Env(t, 0.004f, 0.015f) * grit * 0.25f;
                d[i] = scuff + knock + sand;
            }
            return d;
        }

        private static float[] Whoosh(int seed, float seconds, float fromHz, float toHz, float q, bool reverse = false)
        {
            var rng = new Rng(seed);
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass bp = default;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                float shape = reverse ? k * k : MathF.Sin(MathF.PI * k);
                float hz = fromHz * MathF.Pow(toHz / fromHz, k);
                d[i] = bp.Process(rng.Signed(), hz, MathF.Max(0.3f, q), SfxRate) * shape;
            }
            return d;
        }

        private static float[] Land(int seed)
        {
            float[] d = Step(seed, 600f, 0.06f, 0.6f, 60f);
            Array.Resize(ref d, Frames(0.35f, SfxRate));
            Room(d, SfxRate, 0.8f, 0.2f);
            return d;
        }

        // A held-in growl: slow, irregular throat pulses behind closed teeth plus one long breath. The throat keeps one
        // shape for the whole sound and only sinks a little. Nothing rises and falls in a rhythm, because a pitch that
        // wobbles up and down reads as a siren, however noisy it is.
        private static float[] Creature(int seed, SoundCue cue, bool listener)
        {
            var rng = new Rng(seed);
            bool dying = cue is SoundCue.RunnerDeath or SoundCue.ListenerDeath;
            bool striking = cue is SoundCue.RunnerAttack or SoundCue.ListenerAttack;
            bool searching = cue is SoundCue.RunnerInvestigate or SoundCue.ListenerInvestigate;
            bool idle = cue is SoundCue.RunnerIdle or SoundCue.ListenerIdle;
            // seconds, attack, growl level, breath level
            (float duration, float attack, float growl, float breath) = cue switch
            {
                SoundCue.RunnerIdle or SoundCue.ListenerIdle => (1.7f, 0.42f, 0.35f, 1f),
                SoundCue.RunnerInvestigate or SoundCue.ListenerInvestigate => (0.95f, 0.16f, 0.5f, 0.9f),
                SoundCue.RunnerChase or SoundCue.ListenerChase => (1.05f, 0.1f, 1f, 0.6f),
                SoundCue.RunnerAttack or SoundCue.ListenerAttack => (0.55f, 0.02f, 1.5f, 0.45f),
                SoundCue.RunnerDeath or SoundCue.ListenerDeath => (1.6f, 0.05f, 1.1f, 0.9f),
                SoundCue.RunnerHurt or SoundCue.ListenerHurt => (0.46f, 0.008f, 1.7f, 0.7f),
                _ => (1.2f, 0.09f, 1.3f, 0.5f)
            };
            float seconds = duration * rng.Range(0.9f, 1.12f) * (listener ? 1.2f : 1f);
            float pulseHz = (listener ? 34f : 52f) * rng.Range(0.92f, 1.08f);
            float chestHz = (listener ? 150f : 215f) * rng.Range(0.94f, 1.06f);
            float mouthHz = (listener ? 430f : 610f) * rng.Range(0.94f, 1.06f);
            float airHz = listener ? 620f : 900f;
            // A Runner's voice is open and raw, a Listener's stays behind skin. That is what tells them apart in the dark.
            float muffle = listener ? striking ? 1350f : 1050f
                : striking || cue is SoundCue.RunnerDetect or SoundCue.RunnerHurt ? 2350f : 1800f;
            var d = new float[Frames(seconds, SfxRate)];
            BandPass chest = default, mouth = default, wind = default, tongue = default;
            LowPass lipA = default, lipB = default, lungs = default;
            float next = 0f, pulse = 0f, strength = 1f, click = 0f, nextClick = seconds * rng.Range(0.3f, 0.5f);
            int clicks = searching ? 2 : 1;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate, k = t / seconds;
                float sink = 1f - (dying ? 0.3f : 0.12f) * k;
                if (t >= next)
                {
                    // Uneven spacing keeps the pulses a rattle instead of a note.
                    next = t + rng.Range(0.72f, 1.34f) / (pulseHz * sink);
                    strength = rng.Range(0.55f, 1f);
                    pulse = strength;
                }
                pulse *= listener ? 0.9972f : 0.9962f;
                float noise = rng.Signed();
                float throat = pulse * (0.55f + 0.45f * noise);
                float voice = chest.Process(throat, chestHz * sink, 1.1f, SfxRate) * 4.2f +
                              mouth.Process(throat, mouthHz * sink, 1.6f, SfxRate) * 2.4f;
                float air = wind.Process(rng.Signed(), airHz * sink, 0.7f, SfxRate) + lungs.Process(rng.Signed(), 260f, SfxRate) * 0.8f;
                // One swell that opens and then lets go.
                float env = MathF.Min(1f, t / attack) * MathF.Pow(1f - k, striking ? 0.9f : 1.25f);
                float breathEnv = idle ? MathF.Pow(MathF.Sin(MathF.PI * k), 1.5f) : MathF.Sqrt(env) * (1f - 0.5f * k);
                float signal = voice * growl * env + air * breath * breathEnv;
                if (listener && clicks > 0 && t >= nextClick && !striking && !dying)
                {
                    clicks--;
                    nextClick = t + rng.Range(0.17f, 0.3f);
                    click = searching ? 1.1f : 0.5f;
                }
                click *= 0.994f;
                signal = lipB.Process(lipA.Process(SoftClip(signal * 0.8f), muffle, SfxRate), muffle, SfxRate) * 1.5f;
                d[i] = signal + tongue.Process(click * rng.Signed(), 1900f, 3f, SfxRate) * 1.2f;
            }
            if (striking)
            {
                float[] swipe = Whoosh(seed + 3, seconds, 900f, 380f, 0.5f);
                for (int i = 0; i < d.Length; i++) d[i] += swipe[i] * 0.4f;
            }
            Room(d, SfxRate, 1.12f, 0.16f);
            return d;
        }

        /// <summary>A Runner between its growls: one short breath in and a longer one out, dry in the throat.</summary>
        private static float[] Rasp(int seed)
        {
            var rng = new Rng(seed);
            float inhale = rng.Range(0.2f, 0.27f), exhale = rng.Range(0.32f, 0.44f), gap = 0.05f;
            var d = new float[Frames(inhale + gap + exhale + 0.05f, SfxRate)];
            BandPass throat = default, mouth = default;
            LowPass soft = default;
            float next = 0f, crackle = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate, u = t - inhale - gap;
                bool draws = t < inhale;
                float level = draws ? 0.7f * Window(t, 0f, inhale, 0.07f) : 1.1f * Window(u, 0f, exhale, 0.12f);
                if (level <= 0f) continue;
                if (t >= next)
                {
                    next = t + rng.Range(0.006f, 0.019f);
                    crackle = rng.Range(0.4f, 1f);
                }
                crackle *= 0.991f;
                float noise = rng.Signed() * (0.45f + crackle);
                float sink = draws ? 1.2f : 1f - 0.25f * u / exhale;
                float s = throat.Process(noise, 760f * sink, 1.3f, SfxRate) * 2.2f + mouth.Process(noise, 1900f * sink, 1.1f, SfxRate) * 1.1f;
                d[i] = soft.Process(SoftClip(s), 3000f, SfxRate) * level;
            }
            Room(d, SfxRate, 1f, 0.12f);
            return d;
        }

        /// <summary>A Listener that listens: slow, uneven clicks deep in a closed throat. No breath at all.</summary>
        private static float[] Rattle(int seed)
        {
            var rng = new Rng(seed);
            float seconds = rng.Range(0.75f, 1.1f);
            var d = new float[Frames(seconds, SfxRate)];
            BandPass skull = default, teeth = default;
            LowPass skin = default;
            float next = 0.02f, click = 0f, pace = rng.Range(0.045f, 0.06f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate, k = t / seconds;
                if (t >= next)
                {
                    // The clicks run together and fall apart again.
                    next = t + pace * (0.7f + 1.5f * MathF.Abs(k - 0.45f)) * rng.Range(0.8f, 1.25f);
                    click = rng.Range(0.6f, 1f);
                }
                click *= 0.9955f;
                float source = click * rng.Signed();
                float s = skull.Process(source, 340f, 2.6f, SfxRate) * 5f + teeth.Process(source, 1250f, 3.5f, SfxRate) * 1.8f;
                d[i] = skin.Process(SoftClip(s), 1500f, SfxRate) * Window(t, 0f, seconds, 0.12f);
            }
            Room(d, SfxRate, 1.12f, 0.18f);
            return d;
        }

        /// <summary>The blade goes in: a heavy chop with a dull body under it, not the slap of a bullet.</summary>
        private static float[] AxeHit(int seed, int variant)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(0.42f, SfxRate)];
            LowPass wet = default;
            BandPass split = default;
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                float noise = rng.Signed();
                phase += Tau * (62f + 6f * variant + 70f * MathF.Exp(-t / 0.03f)) / SfxRate;
                float body = MathF.Sin(phase) * Env(t, 0.002f, 0.085f) * 1.25f;
                float chop = split.Process(noise, 900f + 130f * variant, 0.9f, SfxRate) * Env(t, 0.0006f, 0.016f) * 3.2f;
                float flesh = wet.Process(noise, 700f + 1500f * MathF.Exp(-t / 0.05f), SfxRate) * Env(t, 0.004f, 0.075f) * 1.7f;
                float tear = t > 0.07f ? rng.Signed() * Env(t - 0.07f, 0.03f, 0.05f) * 0.12f : 0f;
                d[i] = SoftClip(body + chop + flesh + tear);
            }
            Room(d, SfxRate, 0.8f, 0.12f);
            return d;
        }

        /// <summary>The blade meets a wall or steel: a hard knock, the head rings and grit falls.</summary>
        private static float[] AxeBlocked(int seed, int variant)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(0.7f, SfxRate)];
            BandPass knock = default, grit = default;
            float tone = 1480f + 170f * variant;
            float[] ratio = { 1f, 1.83f, 2.71f, 4.07f }, decay = { 0.16f, 0.11f, 0.07f, 0.04f }, gain = { 0.34f, 0.26f, 0.2f, 0.14f };
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                float noise = rng.Signed();
                float s = knock.Process(noise, 420f, 0.8f, SfxRate) * Env(t, 0.0005f, 0.022f) * 3.6f + MathF.Sin(Tau * 105f * t) * Env(t, 0.001f, 0.035f) * 0.8f;
                for (int k = 0; k < ratio.Length; k++)
                    s += MathF.Sin(Tau * tone * ratio[k] * t) * Env(t, 0.0008f, decay[k]) * gain[k];
                float fall = rng.Value() > 0.9985f - 0.001f * Env(t, 0.06f, 0.12f) ? 1f : 0f;
                s += grit.Process(noise * 0.25f + fall * 5f, 3400f, 1.2f, SfxRate) * Env(t, 0.05f, 0.14f) * 0.9f;
                d[i] = SoftClip(s);
            }
            Room(d, SfxRate, 1f, 0.2f);
            return d;
        }

        /// <summary>A bullet in plaster or concrete. Every fourth one glances off.</summary>
        private static float[] BulletImpact(int seed, int variant)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(0.5f, SfxRate)];
            BandPass body = default, chips = default;
            LowPass dust = default;
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                float noise = rng.Signed();
                float s = noise * Env(t, 0.0003f, 0.004f) * 0.9f + body.Process(noise, 620f + 110f * variant, 0.9f, SfxRate) * Env(t, 0.0005f, 0.02f) * 3f;
                float chip = rng.Value() > 0.998f ? rng.Range(0.5f, 1f) : 0f;
                s += chips.Process(chip * 7f, 2900f + 300f * variant, 2.2f, SfxRate) * Env(t, 0.03f, 0.1f);
                s += dust.Process(rng.Signed(), 1500f, SfxRate) * Env(t, 0.012f, 0.09f) * 0.5f;
                if (variant == 3)
                {
                    phase += Tau * (3300f * MathF.Exp(-t / 0.3f) + 900f) / SfxRate;
                    s += MathF.Sin(phase) * Env(t, 0.004f, 0.09f) * 0.32f;
                }
                d[i] = SoftClip(s);
            }
            Room(d, SfxRate, 1f, 0.2f);
            return d;
        }

        /// <summary>The player's own breath through an open mouth. Effort adds a little voice to the way out.</summary>
        private static float[] Breath(int seed, float inhale, float exhale, float effort)
        {
            var rng = new Rng(seed);
            inhale *= rng.Range(0.92f, 1.1f);
            exhale *= rng.Range(0.92f, 1.1f);
            float gap = 0.05f + 0.1f * (1f - effort);
            var d = new float[Frames(inhale + gap + exhale + 0.04f, SfxRate)];
            BandPass high = default, middle = default, chest = default;
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate, u = t - inhale - gap;
                bool draws = t < inhale;
                float k = draws ? t / inhale : MathF.Max(0f, u) / exhale;
                float level = draws ? 0.6f * MathF.Pow(MathF.Sin(MathF.PI * MathF.Min(1f, k)), 1.4f)
                    : u < 0f ? 0f : MathF.Min(1f, u / 0.05f) * MathF.Pow(MathF.Max(0f, 1f - k), 1.3f);
                if (level <= 0f) continue;
                float noise = rng.Signed();
                float s = draws
                    ? high.Process(noise, 2300f + 500f * k, 1.1f, SfxRate) * 1.2f + middle.Process(noise, 1250f, 1.3f, SfxRate) * 0.7f
                    : high.Process(noise, 1900f - 500f * k, 1f, SfxRate) * 0.8f + middle.Process(noise, 820f - 180f * k, 1.2f, SfxRate) * 1.5f;
                if (!draws)
                {
                    phase += Tau * (104f - 16f * k + rng.Signed() * 5f) / SfxRate;
                    s += chest.Process(Saw(phase, 12), 420f, 1.4f, SfxRate) * 0.22f * effort;
                }
                d[i] = s * level;
            }
            return d;
        }

        /// <summary>The fourth phase is on: the main contactor slams in and the board starts to sing.</summary>
        private static float[] PhasesLive(int seed)
        {
            var d = new float[Frames(1.5f, SfxRate)];
            float[] slam = Clunk(seed), relay = Clunk(seed + 1);
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate, u = t - 0.16f;
                float s = i < relay.Length ? relay[i] * 0.35f : 0f;
                int late = i - Frames(0.16f, SfxRate);
                if (late >= 0 && late < slam.Length) s += slam[late] * 1.2f;
                if (u > 0f)
                {
                    float rise = MathF.Min(1f, u / 0.45f) * MathF.Pow(MathF.Max(0f, 1f - u / 1.3f), 1.2f);
                    s += MathF.Sin(Tau * 58f * u) * Env(u, 0.002f, 0.09f) * 0.9f;
                    s += (MathF.Sin(Tau * 50f * u) * 0.6f + MathF.Sin(Tau * 100f * u) + 0.45f * MathF.Sin(Tau * 200f * u) + 0.25f * MathF.Sin(Tau * 300f * u)) * rise * 0.3f;
                }
                d[i] = SoftClip(s);
            }
            Room(d, SfxRate, 1.1f, 0.18f);
            return d;
        }

        /// <summary>An empty channel: hiss that breathes, with single crackles in it.</summary>
        private static float[] RadioStatic(int seed)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(4.6f, SfxRate)];
            BandPass speaker = default, low = default;
            float swell = 0.5f, target = 0.5f, crackle = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                if (i % 9000 == 0) target = rng.Range(0.3f, 0.9f);
                swell += (target - swell) * 0.00012f;
                if (rng.Value() > 0.99985f) crackle = rng.Range(0.7f, 1.6f);
                crackle *= 0.9965f;
                float noise = rng.Signed();
                d[i] = SoftClip((speaker.Process(noise, 1900f, 0.55f, SfxRate) * (0.45f + 0.55f * swell) + low.Process(noise, 480f, 0.9f, SfxRate) * 0.3f +
                                 noise * crackle * 0.5f) * 1.2f);
            }
            return Loop(d, 1, SfxRate, 0.6f);
        }

        /// <summary>The carrier of a held channel. Whole periods, so it loops without a seam.</summary>
        private static float[] RadioCarrier()
        {
            var d = new float[SfxRate];
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                d[i] = MathF.Sin(Tau * 620f * t) * 0.7f + MathF.Sin(Tau * 1240f * t) * 0.18f + MathF.Sin(Tau * 50f * t) * 0.12f;
            }
            return d;
        }

        /// <summary>One notch of the tuning knob, with the short chirp of a channel passing by.</summary>
        private static float[] RadioDial(int seed, int variant)
        {
            var rng = new Rng(seed);
            var d = new float[Frames(0.13f, SfxRate)];
            BandPass notch = default, chirp = default;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.005f;
                if (t < 0f) continue;
                float noise = rng.Signed();
                d[i] = SoftClip(notch.Process(noise, 2500f, 2f, SfxRate) * Env(t, 0.0004f, 0.005f) * 3f +
                                chirp.Process(noise, 700f + 260f * variant + 5200f * t, 5f, SfxRate) * Env(t, 0.01f, 0.035f) * 1.4f);
            }
            return d;
        }

        /// <summary>The channel is held: the relay closes and two clean tones answer.</summary>
        private static float[] RadioLock(int seed)
        {
            var d = new float[Frames(0.75f, SfxRate)];
            float[] relay = Clunk(seed);
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                float s = i < relay.Length ? relay[i] * 0.45f : 0f;
                s += MathF.Sin(Tau * 620f * t) * Window(t, 0.09f, 0.25f, 0.012f) * 0.32f + MathF.Sin(Tau * 930f * t) * Window(t, 0.29f, 0.6f, 0.02f) * 0.32f;
                d[i] = SoftClip(s);
            }
            Room(d, SfxRate, 0.6f, 0.12f);
            return d;
        }

        private static float[] Drag(int seed, int variant)
        {
            var rng = new Rng(seed);
            int n = Frames(0.3f, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                d[i] = lp.Process(rng.Signed(), 480f + variant * 60f, SfxRate) * Window(t, 0f, 0.3f, 0.1f) * 2f +
                       MathF.Sin(Tau * 70f * t) * Env(t, 0.002f, 0.03f) * 0.5f;
            }
            return d;
        }

        /// <summary>Bottle smash: a mid-band crash that survives distance and wall filtering, then falling shards.</summary>
        private static float[] Glass(int seed, int variant)
        {
            var rng = new Rng(seed);
            const float pre = 0.005f;
            float seconds = 1.1f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            int partials = 18;
            var freq = new float[partials];
            var start = new float[partials];
            var decay = new float[partials];
            var amp = new float[partials];
            for (int p = 0; p < partials; p++)
            {
                freq[p] = p < 6 ? rng.Range(1400f, 3200f) : rng.Range(2800f, 8000f);
                start[p] = p < 6 ? rng.Range(0f, 0.012f) : rng.Range(0.04f, 0.45f);
                decay[p] = rng.Range(0.03f, 0.2f);
                amp[p] = rng.Range(0.3f, 1f) * (p < 6 ? 1f : 0.55f);
            }
            BandPass crash = default, crunch = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate - pre;
                if (t < 0f) continue;
                float noise = rng.Signed();
                float burst = Env(t, 0.0005f, 0.05f);
                float s = crash.Process(noise, 1100f + variant * 120f, 1.2f, SfxRate) * burst * 4f +
                          crunch.Process(noise, 2600f, 2f, SfxRate) * Env(t, 0.0005f, 0.09f) * 2.5f;
                for (int p = 0; p < partials; p++)
                    if (t >= start[p])
                        s += MathF.Sin(Tau * freq[p] * (t - start[p])) * amp[p] * Env(t - start[p], 0.0003f, decay[p]);
                s += MathF.Sin(Tau * (120f + variant * 15f) * t) * Env(t, 0.001f, 0.04f) * 0.9f;
                d[i] = SoftClip(s * 0.5f);
            }
            Room(d, SfxRate, 1.2f, 0.3f);
            return d;
        }
        private static float[] Chime(float[] notes, float seconds, float gain)
        {
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float s = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float nt = t - k * 0.07f;
                    if (nt < 0f) continue;
                    s += Env(nt, 0.003f, 0.16f) * (MathF.Sin(Tau * notes[k] * nt) + 0.25f * MathF.Sin(Tau * notes[k] * 2.76f * nt));
                }
                d[i] = s * gain;
            }
            return d;
        }

        private static float[] AmmoClack(int seed, int variant)
        {
            var rng = new Rng(seed);
            int n = Frames(0.28f, SfxRate);
            var d = new float[n];
            float second = 0.07f + variant * 0.02f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float a = Env(t, 0.0003f, 0.006f), b = t > second ? Env(t - second, 0.0003f, 0.008f) : 0f;
                d[i] = rng.Signed() * (a + b) * 0.8f +
                       MathF.Sin(Tau * 2250f * t) * Env(t, 0.0005f, 0.03f) * 0.5f +
                       (t > second ? MathF.Sin(Tau * 3420f * (t - second)) * Env(t - second, 0.0005f, 0.04f) * 0.4f : 0f);
            }
            return d;
        }

        private static float[] KitPickup(int seed)
        {
            float[] zip = Whoosh(seed, 0.22f, 1800f, 4200f, 2f);
            float[] chime = Chime(new[] { 659.3f, 987.8f }, 0.5f, 0.35f);
            var d = new float[chime.Length];
            for (int i = 0; i < d.Length; i++)
                d[i] = chime[i] + (i < zip.Length ? zip[i] * 0.8f : 0f);
            return d;
        }

        private static float[] WeaponRack(int seed)
        {
            var rng = new Rng(seed);
            int n = Frames(0.4f, SfxRate);
            var d = new float[n];
            BandPass slide = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float s = slide.Process(rng.Signed(), 2600f, 2f, SfxRate) * Window(t, 0.02f, 0.13f, 0.02f) * 1.5f;
                float clack = rng.Signed() * (t > 0.15f ? Env(t - 0.15f, 0.0003f, 0.008f) : 0f) +
                              (t > 0.15f ? MathF.Sin(Tau * 1850f * (t - 0.15f)) * Env(t - 0.15f, 0.0005f, 0.04f) * 0.7f : 0f);
                d[i] = s + clack;
            }
            Room(d, SfxRate, 0.6f, 0.2f);
            return d;
        }

        private static float[] KitUse(int seed)
        {
            var rng = new Rng(seed);
            int n = Frames(0.9f, SfxRate);
            var d = new float[n];
            BandPass tear = default;
            float[] chime = Chime(new[] { 523.3f, 659.3f, 784f }, 0.6f, 0.3f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float crackle = rng.Value() > 0.7f ? 1f : 0.2f;
                float r = tear.Process(rng.Signed() * crackle, 2000f, 1.2f, SfxRate) * Window(t, 0f, 0.35f, 0.05f) * 1.2f;
                int c = i - Frames(0.3f, SfxRate);
                d[i] = r + (c >= 0 && c < chime.Length ? chime[c] : 0f);
            }
            return d;
        }

        private static float[] DoorCreak(int seed, int variant)
        {
            var rng = new Rng(seed);
            float seconds = 1.5f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass f1 = default, f2 = default;
            LowPass lp = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                // Stick-slip friction: a pulse train whose rate wanders gives the creak its voice.
                float rate = 38f + 22f * MathF.Sin(Tau * (0.7f + variant * 0.2f) * t) + rng.Signed() * 4f;
                phase += rate / SfxRate;
                float pulse = phase % 1f < 0.08f ? 1f : 0f;
                float creak = (f1.Process(pulse, 850f + variant * 80f, 6f, SfxRate) * 1.5f + f2.Process(pulse, 2100f, 8f, SfxRate)) *
                              Window(t, 0.02f, 1.15f, 0.15f);
                float tt = t - 1.2f;
                float thunk = tt > 0f ? (MathF.Sin(Tau * 78f * tt) * 1.2f + lp.Process(rng.Signed(), 700f, SfxRate) * 2f) * Env(tt, 0.002f, 0.07f) : 0f;
                d[i] = creak * 3f + thunk;
            }
            Room(d, SfxRate, 1.2f, 0.3f);
            return d;
        }

        private static float[] Clunk(int seed)
        {
            var rng = new Rng(seed);
            int n = Frames(0.45f, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                d[i] = (MathF.Sin(Tau * 120f * t) + 0.5f * MathF.Sin(Tau * 455f * t) + lp.Process(rng.Signed(), 1500f, SfxRate) * 1.5f) *
                       Env(t, 0.001f, 0.06f);
            }
            Room(d, SfxRate, 0.9f, 0.3f);
            return d;
        }

        private static float[] GeneratorStart(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 3.2f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            float firing = 0f, humPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float k = MathF.Min(1f, t / 2.4f);
                float rate = 6f + 36f * k * k;
                firing += rate / SfxRate;
                float pop = Env((firing % 1f) / rate, 0.0005f, 0.012f);
                float engine = lp.Process(rng.Signed(), 500f + 400f * k, SfxRate) * pop * 3f;
                humPhase += Tau * (25f + 25f * k) / SfxRate;
                float hum = (MathF.Sin(humPhase) + 0.5f * MathF.Sin(humPhase * 2f) + 0.3f * MathF.Sin(humPhase * 3f)) * k * 0.6f;
                d[i] = SoftClip(engine + hum) * Window(t, 0f, seconds, 0.3f);
            }
            return d;
        }

        private static float[] GeneratorHum(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 4.5f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            LowPass lp = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float hum = MathF.Sin(Tau * 50f * t) + 0.55f * MathF.Sin(Tau * 100f * t) + 0.3f * MathF.Sin(Tau * 150f * t) +
                            0.12f * MathF.Sign(MathF.Sin(Tau * 100f * t));
                float rumble = lp.Process(rng.Signed(), 180f, SfxRate) * 1.5f;
                d[i] = (hum * 0.6f + rumble) * (1f + 0.05f * MathF.Sin(Tau * 2f * t));
            }
            return Loop(d, 1, SfxRate, 0.5f);
        }

        /// <summary>One steady blast of a low power horn. It holds a single pitch: no sweep and no repeat.</summary>
        private static float[] Alarm(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 2.2f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            LowPass horn = default, housing = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                phase += Tau * 138f / SfxRate;
                float tone = Saw(phase, 9) + 0.5f * Saw(phase * 1.5f, 5) + rng.Signed() * 0.12f;
                d[i] = housing.Process(horn.Process(tone, 900f, SfxRate), 1300f, SfxRate) * Window(t, 0f, 1.5f, 0.12f);
            }
            Room(d, SfxRate, 2.2f, 0.5f);
            return d;
        }

        private static float[] Radio(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 2.8f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass stat = default, voice = default;
            float phase = 0f, syllable = 1.4f, pitch = 150f, formant = 900f, level = 0f, levelTo = 0f, formantTo = 900f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                if (t >= syllable)
                {
                    syllable = t + rng.Range(0.07f, 0.24f);
                    levelTo = rng.Value() > 0.28f ? rng.Range(0.5f, 1f) : 0f;
                    formantTo = rng.Range(520f, 1500f);
                    pitch = rng.Range(118f, 142f);
                }
                level += (levelTo - level) * 0.0014f;
                formant += (formantTo - formant) * 0.0009f;
                float crackle = rng.Value() > 0.97f ? 3f : 1f;
                float s = stat.Process(rng.Signed() * crackle, 2400f, 1f, SfxRate) * (Window(t, 0f, 0.6f, 0.05f) + 0.25f * Window(t, 0.6f, seconds, 0.2f));
                float beep = 0f;
                for (int b = 0; b < 3; b++)
                    beep += Window(t, 0.65f + b * 0.22f, 0.8f + b * 0.22f, 0.01f);
                beep *= MathF.Sin(Tau * (b3(t) ? 1320f : 1000f) * t) * 0.5f;
                // Garbled transmission: uneven syllables without words, on a flat speaking pitch.
                phase += Tau * pitch / SfxRate;
                float chirp = voice.Process(Saw(phase, 16), formant, 3f, SfxRate) * Window(t, 1.4f, seconds, 0.1f) * level;
                d[i] = s + beep + chirp * 1.5f;
            }
            return d;

            static bool b3(float t) => t > 1.09f;
        }

        private static float[] ChapterSting(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 3.5f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass swell = default;
            float boomPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float pre = t < 0.8f ? swell.Process(rng.Signed(), 300f + 2000f * (t / 0.8f), 0.8f, SfxRate) * (t / 0.8f) * (t / 0.8f) : 0f;
                float bt = t - 0.8f;
                float boom = 0f, shimmer = 0f;
                if (bt > 0f)
                {
                    boomPhase += Tau * (42f + 20f * MathF.Exp(-bt / 0.1f)) / SfxRate;
                    boom = MathF.Sin(boomPhase) * Env(bt, 0.003f, 0.9f) * 1.4f;
                    shimmer = (MathF.Sin(Tau * 1567f * bt) + MathF.Sin(Tau * 2349f * bt + 1f)) * Env(bt, 0.05f, 0.9f) * 0.08f;
                }
                d[i] = SoftClip(pre + boom) + shimmer;
            }
            Room(d, SfxRate, 1.8f, 0.4f);
            return d;
        }

        // ================================================================ music and ambience

        /// <summary>Interleaved stereo buffer at <see cref="MusicRate"/>; calm and tension loops share one length.</summary>
        public static float[] Generate(MusicTrack track)
        {
            float[] d = track switch
            {
                MusicTrack.Menu => Calm(11, 82.41f, new[] { 0f, 3f, 7f, 10f }, new[] { 0, 3, 7, 10, 12, 15 }, PluckKind.Piano, 0.9f),
                MusicTrack.MenuAmbience => Wind(12, 0.6f, 0f),
                MusicTrack.ForgottenCityCalm => Calm(21, 73.42f, new[] { 0f, 3f, 7f, 10f }, new[] { 0, 3, 5, 7, 10, 12 }, PluckKind.Piano, 0.7f),
                MusicTrack.ForgottenCityTension => Tension(22, 73.42f, 0.5f, new[] { 0f, 6f, 15f }),
                MusicTrack.ForgottenCityAmbience => Wind(23, 0.8f, 0.15f),
                MusicTrack.SilentHospitalCalm => Calm(31, 69.3f, new[] { 0f, 1f, 7f, 13f }, new[] { 12, 13, 17, 19, 24 }, PluckKind.MusicBox, 0.6f),
                MusicTrack.SilentHospitalTension => Tension(32, 69.3f, 0.6f, new[] { 0f, 6f, 10f }),
                MusicTrack.SilentHospitalAmbience => Hospital(33),
                MusicTrack.AwakeningCalm => Calm(41, 43.65f, new[] { 0f, 7f, 6f, 12f }, new[] { 0, 1, 6, 7, 12 }, PluckKind.Metal, 0.5f),
                MusicTrack.AwakeningTension => Tension(42, 43.65f, 0.43f, new[] { 0f, 7f, 15f }),
                MusicTrack.AwakeningAmbience => Machinery(43),
                MusicTrack.LastSignalCalm => Calm(51, 55f, new[] { 0f, 7f, 3f, 14f }, new[] { 0, 2, 3, 7, 10, 12, 14 }, PluckKind.Piano, 0.8f),
                MusicTrack.LastSignalTension => Tension(52, 55f, 0.375f, new[] { 0f, 3f, 8f }),
                MusicTrack.LastSignalAmbience => Wind(53, 1f, 0.35f),
                MusicTrack.Victory => Victory(61),
                MusicTrack.Defeat => Defeat(71),
                _ => new float[128]
            };
            if (track is MusicTrack.ForgottenCityTension or MusicTrack.SilentHospitalTension or
                MusicTrack.AwakeningTension or MusicTrack.LastSignalTension)
                CarveVoiceBand(d);
            Normalize(d, track is MusicTrack.Victory or MusicTrack.Defeat ? 0.8f : 0.7f);
            return d;
        }

        /// <summary>
        /// About -6 dB around 0.5-1.6 kHz, where the enemy growl formants sit, so threat music never masks them.
        /// The filters are primed on the loop's tail so the seam stays continuous.
        /// </summary>
        private static void CarveVoiceBand(float[] d)
        {
            int frames = d.Length / 2, prime = Math.Min(frames, MusicRate);
            for (int c = 0; c < 2; c++)
            {
                BandPass bp = default;
                for (int f = frames - prime; f < frames; f++)
                    bp.Process(d[f * 2 + c], 950f, 0.8f, MusicRate);
                for (int f = 0; f < frames; f++)
                    d[f * 2 + c] -= 0.5f * bp.Process(d[f * 2 + c], 950f, 0.8f, MusicRate);
            }
        }

        public static bool Loops(MusicTrack track) => track is not (MusicTrack.Victory or MusicTrack.Defeat);

        private enum PluckKind { Piano, MusicBox, Metal }

        private static float Semi(float root, float semitones) => root * MathF.Pow(2f, semitones / 12f);

        /// <summary>Exploration layer: slow detuned pad, sub drone and sparse plucked phrases with echo.</summary>
        private static float[] Calm(int seed, float root, float[] chord, int[] scale, PluckKind kind, float pluckLevel)
        {
            var rng = new Rng(seed);
            float total = MusicLoopSeconds + 2f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            int notes = chord.Length;
            var phaseL = new float[notes * 6];
            var phaseR = new float[notes * 6];
            float subPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                float bright = 0.45f + 0.25f * MathF.Sin(Tau * t / 9f);
                float l = 0f, r = 0f;
                for (int v = 0; v < notes; v++)
                {
                    float f = Semi(root * 2f, chord[v]);
                    float swell = 0.6f + 0.4f * MathF.Sin(Tau * t / (7f + v * 1.7f) + v);
                    float rolloff = 1f;
                    for (int h = 1; h <= 6; h++)
                    {
                        int k = v * 6 + h - 1;
                        float amp = rolloff / h * swell;
                        rolloff *= bright;
                        phaseL[k] += Tau * f * h / MusicRate;
                        phaseR[k] += Tau * f * h * 1.004f / MusicRate;
                        l += MathF.Sin(phaseL[k]) * amp;
                        r += MathF.Sin(phaseR[k]) * amp;
                    }
                }
                subPhase += Tau * root / MusicRate;
                float sub = MathF.Sin(subPhase) * 0.5f;
                d[i * 2] = (l * 0.18f + sub);
                d[i * 2 + 1] = (r * 0.18f + sub);
            }
            // Sparse phrases: a few plucks at seeded moments.
            int phrases = 9;
            for (int p = 0; p < phrases; p++)
            {
                float at = p * (MusicLoopSeconds / phrases) + rng.Range(0f, 0.6f);
                int deg = scale[(int)(rng.Value() * scale.Length)];
                float f = Semi(root * 4f, deg);
                AddPluck(d, n, at, f, kind, pluckLevel * rng.Range(0.6f, 1f), rng.Range(-0.6f, 0.6f));
                if (rng.Value() > 0.55f)
                    AddPluck(d, n, at + 0.375f, Semi(root * 4f, scale[(int)(rng.Value() * scale.Length)]), kind, pluckLevel * 0.6f, rng.Range(-0.6f, 0.6f));
            }
            Echo(d, 2, MusicRate, 0.375f, 0.4f, 0.35f);
            return Loop(d, 2, MusicRate, 2f);
        }

        private static void AddPluck(float[] d, int frames, float at, float f, PluckKind kind, float gain, float pan)
        {
            int start = (int)(at * MusicRate);
            int len = Math.Min(frames - start, Frames(2.5f, MusicRate));
            float gl = gain * MathF.Sqrt(0.5f * (1f - pan)), gr = gain * MathF.Sqrt(0.5f * (1f + pan));
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / MusicRate;
                float s = kind switch
                {
                    PluckKind.MusicBox => (MathF.Sin(Tau * f * t) + 0.4f * MathF.Sin(Tau * f * 4f * t) * MathF.Exp(-t / 0.15f)) * Env(t, 0.002f, 0.8f),
                    PluckKind.Metal => (MathF.Sin(Tau * f * t) + 0.5f * MathF.Sin(Tau * f * 2.76f * t) + 0.25f * MathF.Sin(Tau * f * 5.4f * t)) * Env(t, 0.002f, 0.9f) * 0.7f,
                    _ => (MathF.Sin(Tau * f * t) + 0.5f * MathF.Sin(Tau * f * 2f * t) * MathF.Exp(-t / 0.3f) + 0.2f * MathF.Sin(Tau * f * 3f * t) * MathF.Exp(-t / 0.15f)) * Env(t, 0.003f, 0.7f)
                };
                d[(start + i) * 2] += s * gl * 0.35f;
                d[(start + i) * 2 + 1] += s * gr * 0.35f;
            }
        }

        /// <summary>
        /// Threat layer, same length as the calm loop: a low pulse on one note, a heartbeat, a dark held chord and air.
        /// The chord never trembles and the pulse never changes pitch; a tremolo here sounded like a siren that
        /// started whenever an enemy came close.
        /// </summary>
        private static float[] Tension(int seed, float root, float pulse, float[] cluster)
        {
            var rng = new Rng(seed);
            float total = MusicLoopSeconds + 2f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            LowPass darkL = default, darkR = default, airL = default, airR = default;
            var chordPhase = new float[cluster.Length];
            float bassPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                int step = (int)(t / pulse);
                float pt = t - step * pulse;
                bassPhase += Tau * root / MusicRate;
                float bass = Saw(bassPhase, 7) * Env(pt, 0.012f, pulse * 0.35f) * (step % 4 == 0 ? 1f : 0.62f);
                float beat = t % 1f;
                float heart = MathF.Sin(Tau * 48f * beat) * (Env(beat, 0.003f, 0.06f) + 0.7f * (beat > 0.22f ? Env(beat - 0.22f, 0.003f, 0.06f) : 0f));
                float chordL = 0f, chordR = 0f;
                for (int k = 0; k < cluster.Length; k++)
                {
                    chordPhase[k] += Tau * Semi(root * 2f, cluster[k]) / MusicRate;
                    float tone = Saw(chordPhase[k], 4) * 0.16f;
                    float side = cluster.Length > 1 ? 0.35f + 0.3f * k / (cluster.Length - 1) : 0.5f;
                    chordL += tone * (1f - side);
                    chordR += tone * side;
                }
                float mono = bass * 0.6f + heart * 0.65f;
                d[i * 2] = mono + darkL.Process(chordL, 420f, MusicRate) * 1.6f + airL.Process(rng.Signed(), 320f, MusicRate) * 0.16f;
                d[i * 2 + 1] = mono + darkR.Process(chordR, 420f, MusicRate) * 1.6f + airR.Process(rng.Signed(), 320f, MusicRate) * 0.16f;
            }
            return Loop(d, 2, MusicRate, 2f);
        }

        private static float[] Wind(int seed, float strength, float whistle)
        {
            var rng = new Rng(seed);
            float total = 14f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            BandPass bl = default, br = default, wl = default;
            LowPass rumble = default;
            float gust = 0.5f, target = 0.5f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                if (i % 4000 == 0) target = rng.Range(0.25f, 1f);
                gust += (target - gust) * 0.00008f;
                float centre = 350f + 600f * gust;
                float l = bl.Process(rng.Signed(), centre, 0.8f, MusicRate) * gust;
                float r = br.Process(rng.Signed(), centre * 1.1f, 0.8f, MusicRate) * gust;
                float w = whistle > 0f ? wl.Process(rng.Signed(), 1250f + 260f * gust, 9f, MusicRate) * whistle * gust * 2f : 0f;
                float low = rumble.Process(rng.Signed(), 70f, MusicRate) * 2.5f;
                d[i * 2] = (l + w * 0.7f) * strength + low;
                d[i * 2 + 1] = (r + w) * strength + low;
            }
            if (whistle > 0.3f)
                AddRumble(d, n, 6f, rng);
            return Loop(d, 2, MusicRate, 2f);
        }

        private static void AddRumble(float[] d, int frames, float at, Rng rng)
        {
            LowPass lp = default;
            int start = (int)(at * MusicRate), len = Math.Min(frames - start, Frames(4f, MusicRate));
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / MusicRate;
                float s = lp.Process(rng.Signed(), 90f, MusicRate) * 6f * Env(t, 0.6f, 1.2f);
                d[(start + i) * 2] += s;
                d[(start + i) * 2 + 1] += s;
            }
        }

        private static float[] Hospital(int seed)
        {
            var rng = new Rng(seed);
            float total = 14f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            LowPass duct = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                float hum = (MathF.Sin(Tau * 50f * t) + 0.4f * MathF.Sin(Tau * 100f * t) + 0.15f * MathF.Sign(MathF.Sin(Tau * 120f * t))) * 0.12f;
                float flicker = rng.Value() > 0.9995f ? 1f : 0f;
                float air = duct.Process(rng.Signed(), 380f, MusicRate) * 1.4f;
                d[i * 2] = hum + air + flicker * 0.3f;
                d[i * 2 + 1] = hum * 0.9f + air + flicker * 0.3f;
            }
            // Distant drips at seeded moments, panned.
            for (int k = 0; k < 7; k++)
            {
                float at = rng.Range(0.5f, total - 1f), pan = rng.Range(-0.8f, 0.8f), f = rng.Range(1500f, 2200f);
                int start = (int)(at * MusicRate), len = Frames(0.15f, MusicRate);
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float t = (float)i / MusicRate;
                    float s = MathF.Sin(Tau * f * (1f - 0.3f * t / 0.15f) * t) * Env(t, 0.001f, 0.03f) * 0.25f;
                    d[(start + i) * 2] += s * (1f - pan) * 0.5f;
                    d[(start + i) * 2 + 1] += s * (1f + pan) * 0.5f;
                }
            }
            Echo(d, 2, MusicRate, 0.31f, 0.45f, 0.4f);
            return Loop(d, 2, MusicRate, 2f);
        }

        private static float[] Machinery(int seed)
        {
            var rng = new Rng(seed);
            float total = 14f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            LowPass rumble = default, thump = default;
            BandPass creak = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                float r = rumble.Process(rng.Signed(), 160f, MusicRate) * 2f;
                float beat = t % 0.8f;
                float th = thump.Process(rng.Signed(), 120f, MusicRate) * Env(beat, 0.004f, 0.05f) * 4f + MathF.Sin(Tau * 45f * beat) * Env(beat, 0.003f, 0.05f) * 0.3f;
                float buzz = 0.06f * MathF.Sign(MathF.Sin(Tau * 60f * t)) * (0.5f + 0.5f * MathF.Sin(Tau * 0.2f * t));
                float c = MathF.Sin(Tau * t / 6.5f) > 0.97f ? creak.Process(rng.Value() > 0.96f ? 1f : 0f, 420f, 10f, MusicRate) * 2f : 0f;
                d[i * 2] = r + th * 0.6f + buzz + c;
                d[i * 2 + 1] = r * 0.95f + th * 0.6f + buzz * 0.8f - c * 0.5f;
            }
            Echo(d, 2, MusicRate, 0.27f, 0.35f, 0.3f);
            return Loop(d, 2, MusicRate, 2f);
        }

        private static float[] Victory(int seed)
        {
            float seconds = 7f;
            int n = Frames(seconds, MusicRate);
            var d = new float[n * 2];
            float[] chord = { 0f, 4f, 7f, 12f, 16f };
            float root = 110f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                float shape = Env(t, 1.4f, 2.6f);
                float l = 0f, r = 0f;
                for (int v = 0; v < chord.Length; v++)
                {
                    float f = Semi(root, chord[v]);
                    for (int h = 1; h <= 4; h++)
                    {
                        float a = 1f / (h * h) * (v == 0 ? 1.2f : 0.8f);
                        l += MathF.Sin(Tau * f * h * t) * a;
                        r += MathF.Sin(Tau * f * h * 1.003f * t + v) * a;
                    }
                }
                float sub = MathF.Sin(Tau * root * 0.5f * t) * 0.6f;
                d[i * 2] = (l * 0.2f + sub) * shape;
                d[i * 2 + 1] = (r * 0.2f + sub) * shape;
            }
            AddPluck(d, n, 0.2f, Semi(root * 4f, 7f), PluckKind.Piano, 1f, -0.3f);
            AddPluck(d, n, 0.6f, Semi(root * 4f, 12f), PluckKind.Piano, 1f, 0.3f);
            AddPluck(d, n, 1.0f, Semi(root * 4f, 16f), PluckKind.Piano, 1.1f, 0f);
            Echo(d, 2, MusicRate, 0.4f, 0.4f, 0.35f);
            Declick(d, 2, MusicRate, 0.05f);
            return d;
        }

        private static float[] Defeat(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 7f;
            int n = Frames(seconds, MusicRate);
            var d = new float[n * 2];
            float[] cluster = { 0f, 1f, 3f, 6f };
            float root = 146.8f;
            var phase = new float[cluster.Length * 2];
            LowPass lp = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                float fall = MathF.Pow(0.5f, t / 4f);
                float l = 0f, r = 0f;
                for (int v = 0; v < cluster.Length; v++)
                {
                    float f = Semi(root, cluster[v]) * fall;
                    phase[v * 2] += Tau * f / MusicRate;
                    phase[v * 2 + 1] += Tau * f * 1.006f / MusicRate;
                    l += Saw(phase[v * 2], 6);
                    r += Saw(phase[v * 2 + 1], 6);
                }
                float boom = MathF.Sin(Tau * (38f + 15f * MathF.Exp(-t / 0.15f)) * t) * Env(t, 0.005f, 1.6f) * 1.4f;
                float wind = lp.Process(rng.Signed(), 400f, MusicRate) * 0.8f * Window(t, 1f, seconds, 1.5f);
                float shape = Env(t, 0.3f, 2.4f);
                d[i * 2] = l * 0.13f * shape + boom + wind;
                d[i * 2 + 1] = r * 0.13f * shape + boom + wind;
            }
            Echo(d, 2, MusicRate, 0.45f, 0.45f, 0.3f);
            Declick(d, 2, MusicRate, 0.05f);
            return d;
        }
    }
}
