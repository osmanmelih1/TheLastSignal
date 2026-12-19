using System;
using static TheLastSignal.Audio.Synth;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Original procedural sound design for THE LAST SIGNAL. Every effect, ambience bed and music loop is
    /// synthesised here from seeded noise and oscillators, so the game ships no audio files and needs no
    /// third-party license. Generators return raw sample buffers (no Unity API), safe for a worker thread.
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
            s[(int)SoundCue.DryFire] = new(1, 1f, 0.03f, false, 0f, 2, true, 0.08f, 60);
            s[(int)SoundCue.Hitmarker] = new(1, 0.4f, 0.02f, false, 0f, 2, true, 0.03f, 70);
            s[(int)SoundCue.HitFlesh] = new(3, 0.6f, 0.08f, true, 30f, 4, true, 0.03f, 65);
            s[(int)SoundCue.PlayerHurt] = new(3, 0.75f, 0.05f, false, 0f, 1, true, 0.25f, 85);
            s[(int)SoundCue.PlayerDeath] = new(1, 0.8f, 0f, false, 0f, 1, false, 1f, 95);
            s[(int)SoundCue.StepWalk] = new(4, 0.3f, 0.07f, false, 0f, 2, true, 0.1f, 30);
            s[(int)SoundCue.StepRun] = new(4, 0.4f, 0.07f, false, 0f, 2, true, 0.1f, 30);
            s[(int)SoundCue.Jump] = new(2, 0.4f, 0.05f, false, 0f, 1, true, 0.2f, 40);
            s[(int)SoundCue.Land] = new(2, 0.6f, 0.05f, false, 0f, 1, true, 0.2f, 45);
            s[(int)SoundCue.RunnerIdle] = new(3, 0.6f, 0.08f, true, 22f, 3, false, 0.4f, 35);
            s[(int)SoundCue.RunnerDetect] = new(2, 0.75f, 0.06f, true, 40f, 2, false, 0.5f, 80);
            s[(int)SoundCue.RunnerChase] = new(3, 0.7f, 0.08f, true, 32f, 3, false, 0.15f, 55);
            s[(int)SoundCue.RunnerAttack] = new(2, 0.75f, 0.06f, true, 25f, 3, true, 0.1f, 75);
            s[(int)SoundCue.RunnerDeath] = new(2, 0.75f, 0.05f, true, 40f, 3, true, 0f, 80);
            s[(int)SoundCue.RunnerStep] = new(3, 0.5f, 0.1f, true, 18f, 4, true, 0.05f, 25);
            s[(int)SoundCue.ListenerIdle] = new(3, 0.6f, 0.06f, true, 26f, 3, false, 0.4f, 35);
            s[(int)SoundCue.ListenerDetect] = new(2, 0.72f, 0.05f, true, 40f, 2, false, 0.5f, 80);
            s[(int)SoundCue.ListenerChase] = new(3, 0.65f, 0.06f, true, 32f, 3, false, 0.15f, 55);
            s[(int)SoundCue.ListenerAttack] = new(2, 0.75f, 0.05f, true, 25f, 3, true, 0.1f, 75);
            s[(int)SoundCue.ListenerDeath] = new(2, 0.75f, 0.05f, true, 40f, 3, true, 0f, 80);
            s[(int)SoundCue.ListenerStep] = new(3, 0.4f, 0.1f, true, 14f, 4, true, 0.05f, 25);
            s[(int)SoundCue.BottleThrow] = new(1, 0.45f, 0.06f, false, 0f, 1, true, 0.1f, 50);
            s[(int)SoundCue.BottleBreak] = new(3, 1f, 0.05f, true, 50f, 2, true, 0f, 75);
            s[(int)SoundCue.PickupItem] = new(1, 0.5f, 0f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupAmmo] = new(2, 0.55f, 0.03f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupKit] = new(1, 0.55f, 0.02f, false, 0f, 2, true, 0.05f, 60);
            s[(int)SoundCue.PickupWeapon] = new(1, 0.6f, 0f, false, 0f, 1, true, 0.05f, 65);
            s[(int)SoundCue.KitUse] = new(1, 0.6f, 0f, false, 0f, 1, true, 0.2f, 65);
            s[(int)SoundCue.DoorOpen] = new(2, 0.7f, 0.05f, true, 25f, 2, true, 0.2f, 60);
            s[(int)SoundCue.SwitchClunk] = new(1, 0.7f, 0.03f, true, 20f, 2, true, 0.1f, 55);
            s[(int)SoundCue.GeneratorStart] = new(1, 0.7f, 0f, true, 35f, 1, false, 1f, 70);
            s[(int)SoundCue.GeneratorHum] = new(1, 0.45f, 0f, true, 22f, 1, false, 0f, 50, loop: true);
            s[(int)SoundCue.Alarm] = new(1, 0.7f, 0f, true, 70f, 1, false, 3f, 85);
            s[(int)SoundCue.Radio] = new(1, 0.75f, 0f, true, 22f, 1, false, 1f, 70);
            s[(int)SoundCue.ChapterSting] = new(1, 0.55f, 0f, false, 0f, 1, true, 0f, 60, music: true);
            s[(int)SoundCue.Transition] = new(1, 0.45f, 0f, false, 0f, 1, true, 0.3f, 50, music: true);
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
                SoundCue.Hitmarker => Tick(2400f, 0.06f, 0.35f),
                SoundCue.HitFlesh => HitFlesh(seed, variant),
                SoundCue.PlayerHurt => Grunt(seed, 0.35f, 118f - variant * 6f, 82f, 0.6f),
                SoundCue.PlayerDeath => PlayerDeath(seed),
                SoundCue.StepWalk => Step(seed, 850f + variant * 70f, 0.03f, 0.45f),
                SoundCue.StepRun => Step(seed, 1500f + variant * 90f, 0.04f, 0.55f),
                SoundCue.Jump => Whoosh(seed, 0.25f, 400f, 1300f, 0.35f),
                SoundCue.Land => Land(seed),
                SoundCue.RunnerIdle => RunnerBreath(seed, variant),
                SoundCue.RunnerDetect => RunnerSnarl(seed, variant),
                SoundCue.RunnerChase => RunnerPant(seed, variant),
                SoundCue.RunnerAttack => RunnerAttack(seed, variant),
                SoundCue.RunnerDeath => RunnerDeath(seed, variant),
                SoundCue.RunnerStep => Step(seed, 1100f + variant * 120f, 0.035f, 0.5f, 78f),
                SoundCue.ListenerIdle => Clicks(seed, 1.6f, 3 + variant, 0.45f, 45f),
                SoundCue.ListenerDetect => ListenerDetect(seed, variant),
                SoundCue.ListenerChase => ListenerChase(seed, variant),
                SoundCue.ListenerAttack => ListenerRoar(seed, variant),
                SoundCue.ListenerDeath => ListenerDeath(seed, variant),
                SoundCue.ListenerStep => Drag(seed, variant),
                SoundCue.BottleThrow => Whoosh(seed, 0.3f, 600f, 2200f, 0.45f),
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
                SoundCue.StepWalk or SoundCue.StepRun or SoundCue.ListenerStep => 0.5f,
                SoundCue.Hitmarker or SoundCue.PickupItem => 0.45f,
                _ => 0.85f
            };
            Normalize(d, MathF.Min(target, MaxClipPeak));
            return d;
        }

        private static float[] Gunshot(int seed, int variant)
        {
            var rng = new Rng(seed);
            int n = Frames(0.9f, SfxRate);
            var d = new float[n];
            LowPass crack = default, tail = default;
            float body = 62f + variant * 5f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float noise = rng.Signed();
                float cutoff = 800f + 9000f * MathF.Exp(-t / 0.035f);
                float c = crack.Process(noise, cutoff, SfxRate) * Env(t, 0.0008f, 0.045f) * 1.4f;
                phase += Tau * body * (1f + 1.5f * MathF.Exp(-t / 0.02f)) / SfxRate;
                float thump = MathF.Sin(phase) * Env(t, 0.001f, 0.11f) * 1.1f;
                float room = tail.Process(noise, 420f, SfxRate) * Env(t, 0.02f, 0.32f) * 0.9f;
                d[i] = SoftClip(c + thump + room);
            }
            Room(d, SfxRate, 1.3f, 0.35f);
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

        private static float[] RunnerBreath(int seed, int variant)
        {
            var rng = new Rng(seed);
            float seconds = 1.3f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass rasp = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float breath = MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * t / (seconds * 0.5f))), 2f);
                float centre = 900f + 300f * MathF.Sin(Tau * 0.8f * t) + variant * 120f;
                float r = rasp.Process(rng.Signed(), centre, 3f, SfxRate) * 2.5f;
                phase += Tau * (72f + variant * 6f + rng.Signed() * 8f) / SfxRate;
                float growl = Saw(phase, 12) * 0.35f * (0.6f + 0.4f * rng.Value());
                d[i] = (r + growl) * breath;
            }
            return d;
        }

        /// <summary>
        /// Organic throat voice: jittered glottal pulses with an octave-down subharmonic (vocal-fold roughness),
        /// breath rasp and two vocal-tract formants, pulsed by a throat rattle. No pitched sweeps: nothing siren-like.
        /// </summary>
        private static float[] Growl(int seed, float seconds, float pitchStart, float pitchPeak, float pitchEnd,
            float formant1, float formant2, float rasp, float rattleHz, float attack, float release, float drive = 2.2f)
        {
            var rng = new Rng(seed);
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass f1 = default, f2 = default, breath = default;
            LowPass chest = default;
            float phase = 0f, jitter = 0f, rattlePhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                float pitch = k < 0.35f ? pitchStart + (pitchPeak - pitchStart) * (k / 0.35f)
                                        : pitchPeak + (pitchEnd - pitchPeak) * ((k - 0.35f) / 0.65f);
                jitter = 0.995f * jitter + 0.03f * rng.Signed();
                phase += Tau * pitch * (1f + 0.12f * jitter) / SfxRate;
                rattlePhase += Tau * rattleHz * (1f + 0.25f * jitter) / SfxRate;
                float rattle = 0.45f + 0.55f * MathF.Pow(0.5f + 0.5f * MathF.Sin(rattlePhase), 1.5f);
                float src = (Saw(phase, 24) * 0.8f + MathF.Sin(phase * 0.5f) * 0.55f) * rattle;
                float voiced = f1.Process(src, formant1, 4f, SfxRate) * 2.2f +
                               f2.Process(src, formant2, 5f, SfxRate) * 1.5f +
                               chest.Process(src, 320f, SfxRate) * 0.7f;
                float air = breath.Process(rng.Signed(), formant2 * 1.3f, 1.2f, SfxRate) * rasp * (0.5f + 0.5f * rattle);
                float env = MathF.Min(1f, t / MathF.Max(attack, 1e-4f)) * MathF.Min(1f, MathF.Max(0f, seconds - t) / MathF.Max(release, 1e-4f));
                d[i] = SoftClip((voiced + air) * drive) * env * env;
            }
            Room(d, SfxRate, 1.2f, 0.28f);
            return d;
        }

        private static float[] RunnerSnarl(int seed, int variant) =>
            Growl(seed, 1f, 105f, 165f + variant * 15f, 85f, 760f, 1350f, 0.9f, 27f, 0.05f, 0.35f);

        private static float[] RunnerPant(int seed, int variant)
        {
            var rng = new Rng(seed);
            float seconds = 0.65f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass air = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float am = MathF.Pow(MathF.Max(0f, MathF.Sin(Tau * (3f + variant * 0.4f) * t)), 3f);
                float a = air.Process(rng.Signed(), 1250f + variant * 100f, 2.2f, SfxRate) * 2.2f;
                phase += Tau * (95f + rng.Signed() * 10f) / SfxRate;
                d[i] = SoftClip((a + Saw(phase, 14) * 0.5f) * am * 1.6f) * Env(t, 0.01f, 0.4f);
            }
            return d;
        }

        private static float[] RunnerAttack(int seed, int variant)
        {
            float[] snarl = Growl(seed, 0.5f, 150f + variant * 12f, 185f, 115f, 820f, 1500f, 1.1f, 34f, 0.015f, 0.2f, 2.8f);
            float[] swipe = Whoosh(seed + 3, 0.5f, 2200f, 450f, 0.8f);
            for (int i = 0; i < snarl.Length; i++)
                snarl[i] += swipe[i] * 1.2f;
            return snarl;
        }
        private static float[] RunnerDeath(int seed, int variant)
        {
            float[] d = Growl(seed, 1.3f, 150f - variant * 10f, 125f, 55f, 650f, 1100f, 0.8f, 18f, 0.03f, 0.7f);
            var rng = new Rng(seed + 9);
            LowPass lp = default;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate - 0.95f;
                if (t > 0f)
                    d[i] += (MathF.Sin(Tau * 58f * t) + lp.Process(rng.Signed(), 450f, SfxRate) * 1.6f) * Env(t, 0.002f, 0.09f);
            }
            return d;
        }
        private static float[] Clicks(int seed, float seconds, int count, float spacing, float humHz)
        {
            var rng = new Rng(seed);
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            var times = new float[count];
            float at = 0.05f;
            for (int c = 0; c < count; c++)
            {
                times[c] = at;
                at += spacing * rng.Range(0.35f, 0.9f);
            }
            BandPass bp = default, body = default;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float click = 0f;
                foreach (float ct in times)
                    if (t >= ct && t < ct + 0.03f)
                        click += Env(t - ct, 0.0002f, 0.0035f);
                float noise = rng.Signed() * click;
                float c1 = bp.Process(noise, 3100f, 4f, SfxRate) * 3f + body.Process(noise, 1750f, 12f, SfxRate) * 4f;
                float hum = MathF.Sin(Tau * humHz * t) * 0.08f * Window(t, 0f, seconds, 0.3f);
                d[i] = c1 + hum;
            }
            Room(d, SfxRate, 1.4f, 0.4f);
            return d;
        }

        /// <summary>Echolocation clicks speed up while a deep, wet growl swells underneath.</summary>
        private static float[] ListenerDetect(int seed, int variant)
        {
            var rng = new Rng(seed);
            float seconds = 1.2f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            float[] growl = Growl(seed + 1, seconds - 0.2f, 52f, 78f + variant * 4f, 62f, 420f, 900f, 0.7f, 14f, 0.3f, 0.3f);
            BandPass bp = default;
            float next = 0.02f, interval = 0.12f, clickStart = -1f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                if (t >= next)
                {
                    clickStart = t;
                    interval = MathF.Max(0.025f, interval * 0.82f);
                    next = t + interval;
                }
                float click = clickStart >= 0f ? Env(t - clickStart, 0.0002f, 0.003f) : 0f;
                float c = bp.Process(rng.Signed() * click, 2900f + variant * 200f, 5f, SfxRate) * 3.5f;
                int g = i - Frames(0.2f, SfxRate);
                d[i] = c + (g >= 0 && g < growl.Length ? growl[g] * 0.8f : 0f);
            }
            Room(d, SfxRate, 1.3f, 0.35f);
            return d;
        }
        private static float[] ListenerChase(int seed, int variant)
        {
            float[] d = Clicks(seed, 0.75f, 12 + variant * 2, 0.08f, 0f);
            var rng = new Rng(seed + 5);
            LowPass lp = default;
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                phase += Tau * (58f + rng.Signed() * 6f) / SfxRate;
                d[i] += (Saw(phase, 10) * 0.25f + lp.Process(rng.Signed(), 300f, SfxRate) * 0.4f) * Window(t, 0f, 0.75f, 0.15f);
            }
            return d;
        }

        private static float[] ListenerRoar(int seed, int variant)
        {
            float[] d = Growl(seed, 0.85f, 48f + variant * 4f, 66f, 44f, 380f, 820f, 1.2f, 22f, 0.04f, 0.3f, 3f);
            var rng = new Rng(seed + 2);
            LowPass lp = default;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                d[i] += lp.Process(rng.Signed(), 140f, SfxRate) * 1.2f * Env(t, 0.03f, 0.3f);
            }
            return d;
        }
        private static float[] ListenerDeath(int seed, int variant)
        {
            var rng = new Rng(seed);
            float seconds = 1.6f;
            float[] d = Growl(seed + 4, seconds, 70f + variant * 5f, 60f, 34f, 400f, 750f, 0.9f, 10f, 0.03f, 0.8f);
            BandPass gurgle = default;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                float am = 0.5f + 0.5f * MathF.Sin(Tau * (14f - 10f * k) * t + rng.Signed() * 0.3f);
                d[i] += gurgle.Process(rng.Signed(), 420f - 150f * k, 3f, SfxRate) * 2f * am * Env(t, 0.02f, 0.6f);
            }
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

        private static float[] Alarm(int seed)
        {
            float seconds = 5f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass horn = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float sweep = (t % 1.25f) / 1.25f;
                float hz = 580f + 620f * MathF.Sin(MathF.PI * sweep);
                phase += Tau * hz / SfxRate;
                float tone = MathF.Sin(phase) + 0.35f * MathF.Sin(3f * phase) + 0.2f * MathF.Sin(5f * phase);
                d[i] = horn.Process(tone, 1100f, 0.7f, SfxRate) * 1.5f * Window(t, 0f, seconds, 0.25f);
            }
            Echo(d, 1, SfxRate, 0.23f, 0.35f, 0.4f);
            return d;
        }

        private static float[] Radio(int seed)
        {
            var rng = new Rng(seed);
            float seconds = 2.8f;
            int n = Frames(seconds, SfxRate);
            var d = new float[n];
            BandPass stat = default, voice = default;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SfxRate;
                float crackle = rng.Value() > 0.97f ? 3f : 1f;
                float s = stat.Process(rng.Signed() * crackle, 2400f, 1f, SfxRate) * (Window(t, 0f, 0.6f, 0.05f) + 0.25f * Window(t, 0.6f, seconds, 0.2f));
                float beep = 0f;
                for (int b = 0; b < 3; b++)
                    beep += Window(t, 0.65f + b * 0.22f, 0.8f + b * 0.22f, 0.01f);
                beep *= MathF.Sin(Tau * (b3(t) ? 1320f : 1000f) * t) * 0.5f;
                // Garbled transmission: formant chirps without words.
                phase += Tau * (140f + 40f * MathF.Sin(Tau * 3.3f * t)) / SfxRate;
                float chirp = voice.Process(Saw(phase, 16), 900f + 600f * MathF.Sin(Tau * 4.1f * t), 4f, SfxRate) * Window(t, 1.4f, seconds, 0.1f) *
                              (0.5f + 0.5f * MathF.Sin(Tau * 6f * t));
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
                MusicTrack.ForgottenCityTension => Tension(22, 73.42f, 0.5f, new[] { 0f, 1f, 6f }),
                MusicTrack.ForgottenCityAmbience => Wind(23, 0.8f, 0.15f),
                MusicTrack.SilentHospitalCalm => Calm(31, 69.3f, new[] { 0f, 1f, 7f, 13f }, new[] { 12, 13, 17, 19, 24 }, PluckKind.MusicBox, 0.6f),
                MusicTrack.SilentHospitalTension => Tension(32, 69.3f, 0.6f, new[] { 0f, 1f, 2f }),
                MusicTrack.SilentHospitalAmbience => Hospital(33),
                MusicTrack.AwakeningCalm => Calm(41, 43.65f, new[] { 0f, 7f, 6f, 12f }, new[] { 0, 1, 6, 7, 12 }, PluckKind.Metal, 0.5f),
                MusicTrack.AwakeningTension => Tension(42, 43.65f, 0.43f, new[] { 0f, 6f, 13f }),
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

        /// <summary>Threat layer, same length as the calm loop: low ostinato, heartbeat and a trembling cluster.</summary>
        private static float[] Tension(int seed, float root, float pulse, float[] cluster)
        {
            var rng = new Rng(seed);
            float total = MusicLoopSeconds + 2f;
            int n = Frames(total, MusicRate);
            var d = new float[n * 2];
            LowPass lpL = default, lpR = default;
            var clusterPhase = new float[cluster.Length];
            float bassPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / MusicRate;
                // Ostinato: root, root, minor second, root on each pulse.
                int step = (int)(t / pulse);
                float pt = t - step * pulse;
                float bassHz = root * (step % 4 == 2 ? MathF.Pow(2f, 1f / 12f) : 1f) * (step % 8 == 7 ? 1.5f : 1f);
                bassPhase += Tau * bassHz / MusicRate;
                float bass = Saw(bassPhase, 8) * Env(pt, 0.005f, pulse * 0.35f);
                float beat = t % 1f;
                float heart = MathF.Sin(Tau * 48f * beat) * (Env(beat, 0.003f, 0.06f) + 0.7f * (beat > 0.22f ? Env(beat - 0.22f, 0.003f, 0.06f) : 0f));
                float trem = 0.5f + 0.5f * MathF.Sin(Tau * 7f * t);
                float c = 0f;
                for (int k = 0; k < cluster.Length; k++)
                {
                    clusterPhase[k] += Tau * Semi(root * 8f, cluster[k]) / MusicRate;
                    c += Saw(clusterPhase[k], 5) * 0.12f;
                }
                float rise = 0.5f + 0.5f * MathF.Sin(Tau * t / MusicLoopSeconds * 2f - MathF.PI * 0.5f);
                float noise = rng.Signed() * 0.05f * rise;
                float mono = bass * 0.55f + heart * 0.6f;
                d[i * 2] = mono + lpL.Process(c * trem + noise, 2500f, MusicRate) * (0.5f + 0.3f * rise);
                d[i * 2 + 1] = mono + lpR.Process(c * (1f - 0.4f * trem) + noise, 2500f, MusicRate) * (0.5f + 0.3f * rise);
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
                float w = whistle > 0f ? wl.Process(rng.Signed(), 1500f + 300f * MathF.Sin(Tau * t / 5f), 18f, MusicRate) * whistle * gust * 2f : 0f;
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
