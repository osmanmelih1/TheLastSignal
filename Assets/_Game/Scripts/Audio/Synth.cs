using System;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Small DSP toolkit for the procedural sound library. Pure math on float buffers with no Unity API calls,
    /// so clips can be synthesised on a worker thread. Every generator is seeded, so a sound is identical on
    /// every run and every machine.
    /// </summary>
    public static class Synth
    {
        public const float Tau = MathF.PI * 2f;

        /// <summary>Deterministic xorshift noise source.</summary>
        public struct Rng
        {
            private uint state;

            public Rng(int seed) => state = (uint)seed * 2654435761u + 0x9E3779B9u | 1u;

            /// <summary>Uniform value in [0, 1).</summary>
            public float Value()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (state >> 8) * (1f / 16777216f);
            }

            /// <summary>Uniform value in [-1, 1).</summary>
            public float Signed() => Value() * 2f - 1f;

            public float Range(float min, float max) => min + (max - min) * Value();
        }

        /// <summary>One-pole low-pass filter.</summary>
        public struct LowPass
        {
            private float y;
            public float Process(float x, float cutoff, int rate)
            {
                float a = 1f - MathF.Exp(-Tau * MathF.Max(cutoff, 1f) / rate);
                y += a * (x - y);
                return y;
            }
        }

        /// <summary>RBJ band-pass biquad (constant peak gain), recomputed per sample so the centre can sweep.</summary>
        public struct BandPass
        {
            private float x1, x2, y1, y2;
            public float Process(float x, float centre, float q, int rate)
            {
                float w = Tau * MathF.Min(MathF.Max(centre, 20f), rate * 0.45f) / rate;
                float alpha = MathF.Sin(w) / (2f * q);
                float a0 = 1f + alpha;
                float b0 = alpha / a0, b2 = -alpha / a0;
                float a1 = -2f * MathF.Cos(w) / a0, a2 = (1f - alpha) / a0;
                float y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        public static int Frames(float seconds, int rate) => Math.Max(1, (int)(seconds * rate));

        /// <summary>Linear attack then exponential decay. <paramref name="decay"/> is the time constant.</summary>
        public static float Env(float t, float attack, float decay) =>
            t < attack ? t / MathF.Max(attack, 1e-5f) : MathF.Exp(-(t - attack) / MathF.Max(decay, 1e-5f));

        /// <summary>Smooth window that is 1 inside [start, end] with raised-cosine edges of length fade.</summary>
        public static float Window(float t, float start, float end, float fade)
        {
            if (t < start || t > end) return 0f;
            float a = MathF.Min(1f, (t - start) / fade), b = MathF.Min(1f, (end - t) / fade);
            float w = MathF.Min(a, b);
            return 0.5f - 0.5f * MathF.Cos(MathF.PI * w);
        }

        public static float SoftClip(float x) => MathF.Tanh(x);

        /// <summary>Band-limited sawtooth from additive harmonics (no aliasing for the low notes used here).</summary>
        public static float Saw(float phase, int harmonics)
        {
            float sum = 0f;
            for (int k = 1; k <= harmonics; k++)
                sum += MathF.Sin(phase * k) / k;
            return sum * 0.6f;
        }

        /// <summary>Scales the buffer so its absolute peak equals <paramref name="peak"/>.</summary>
        public static void Normalize(float[] data, float peak)
        {
            float max = 0f;
            foreach (float v in data)
                max = MathF.Max(max, MathF.Abs(v));
            if (max < 1e-6f) return;
            float scale = peak / max;
            for (int i = 0; i < data.Length; i++)
                data[i] *= scale;
        }

        public static float Peak(float[] data)
        {
            float max = 0f;
            foreach (float v in data)
                max = MathF.Max(max, MathF.Abs(v));
            return max;
        }

        /// <summary>Short fade at both ends so one-shots never start or stop with a click.</summary>
        public static void Declick(float[] data, int channels, int rate, float seconds = 0.004f)
        {
            int frames = data.Length / channels;
            int fade = Math.Min(frames / 2, (int)(rate * seconds));
            for (int f = 0; f < fade; f++)
            {
                float g = (float)f / fade;
                for (int c = 0; c < channels; c++)
                {
                    data[f * channels + c] *= g;
                    data[(frames - 1 - f) * channels + c] *= g;
                }
            }
        }

        /// <summary>
        /// Makes a seamless loop: the last <paramref name="fadeSeconds"/> are cross-faded (equal power) into the
        /// start and then dropped, so the end flows into the beginning without a seam.
        /// </summary>
        public static float[] Loop(float[] data, int channels, int rate, float fadeSeconds)
        {
            int frames = data.Length / channels;
            int fade = Math.Min(frames / 3, (int)(rate * fadeSeconds));
            int outFrames = frames - fade;
            var result = new float[outFrames * channels];
            Array.Copy(data, result, result.Length);
            for (int f = 0; f < fade; f++)
            {
                float t = (float)f / fade;
                float gIn = MathF.Sin(t * MathF.PI * 0.5f), gOut = MathF.Cos(t * MathF.PI * 0.5f);
                for (int c = 0; c < channels; c++)
                    result[f * channels + c] = data[f * channels + c] * gIn + data[(outFrames + f) * channels + c] * gOut;
            }
            return result;
        }

        /// <summary>Feedback echo (mono or interleaved stereo with crossed taps for width).</summary>
        public static void Echo(float[] data, int channels, int rate, float delaySeconds, float feedback, float mix)
        {
            int delay = Math.Max(1, (int)(delaySeconds * rate)) * channels;
            var line = new float[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                int j = i - delay;
                if (channels == 2 && j >= 0) j ^= 1; // ping-pong between channels
                float delayed = j >= 0 ? line[j] : 0f;
                line[i] = data[i] + delayed * feedback;
                data[i] += delayed * mix;
            }
        }

        /// <summary>Cheap diffuse tail: four parallel combs, enough to put dry synthetic sounds in a room.</summary>
        public static void Room(float[] data, int rate, float size, float mix)
        {
            int[] delays = { (int)(0.0297f * rate * size), (int)(0.0371f * rate * size), (int)(0.0411f * rate * size), (int)(0.0437f * rate * size) };
            var wet = new float[data.Length];
            foreach (int d in delays)
            {
                var buf = new float[Math.Max(1, d)];
                int p = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    float o = buf[p];
                    buf[p] = data[i] + o * 0.72f;
                    p = (p + 1) % buf.Length;
                    wet[i] += o * 0.25f;
                }
            }
            for (int i = 0; i < data.Length; i++)
                data[i] += wet[i] * mix;
        }
    }
}
