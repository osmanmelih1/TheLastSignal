using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Final-stage peak limiter on the AudioListener's filter chain, so the summed mix never reaches full scale:
    /// instant attack, smooth release, and a soft ceiling as the last safety. Runs on the audio thread; the
    /// AudioDirector adds it to whichever object holds the scene's AudioListener.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MasterLimiter : MonoBehaviour
    {
        private const float Threshold = 0.85f;
        private const float Ceiling = 0.97f;
        private float gain = 1f;
        private float releasePerSample;

        // Written on the audio thread, read on the main thread for diagnostics.
        private volatile float inputPeak, outputPeak;
        private volatile int blocks, reductions;

        public float InputPeak => inputPeak;
        public float OutputPeak => outputPeak;
        public int Blocks => blocks;
        public int Reductions => reductions;

        public void ResetStats()
        {
            inputPeak = 0f;
            outputPeak = 0f;
            blocks = 0;
            reductions = 0;
        }

        // The listener goes with its scene; hand the totals to the director first.
        private void OnDestroy() => AudioDirector.Instance?.FoldLimiter(this);

        private void Awake() => releasePerSample = 1f / (0.15f * Mathf.Max(8000, AudioSettings.outputSampleRate));

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float inPeak = inputPeak, outPeak = outputPeak;
            bool reduced = false;
            for (int i = 0; i < data.Length; i += channels)
            {
                float frame = 0f;
                for (int c = 0; c < channels; c++)
                    frame = Mathf.Max(frame, Mathf.Abs(data[i + c]));
                inPeak = Mathf.Max(inPeak, frame);
                // Instant attack to keep the frame under the threshold, linear release back to unity.
                float needed = frame * gain > Threshold ? Threshold / frame : 1f;
                gain = needed < gain ? needed : Mathf.Min(1f, gain + releasePerSample);
                if (gain < 0.999f) reduced = true;
                for (int c = 0; c < channels; c++)
                {
                    float s = data[i + c] * gain;
                    // Soft ceiling above the threshold; unreachable in normal use, guards odd transients.
                    float a = Mathf.Abs(s);
                    if (a > Threshold)
                        s = Mathf.Sign(s) * (Threshold + (Ceiling - Threshold) * (1f - Mathf.Exp(-(a - Threshold) / (Ceiling - Threshold))));
                    data[i + c] = s;
                    outPeak = Mathf.Max(outPeak, Mathf.Abs(s));
                }
            }
            inputPeak = inPeak;
            outputPeak = outPeak;
            blocks++;
            if (reduced) reductions++;
        }
    }
}
