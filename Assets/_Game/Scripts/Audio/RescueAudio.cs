using TheLastSignal.Game;
using TheLastSignal.Story;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Scene-local aircraft voice. AudioDirector still owns the listener, music and victory sting. Without a rotor clip a
    /// generated beat stands in, like every other sound of the game that has no recording yet.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
    public sealed class RescueAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip rotorLoop = null;
        [SerializeField] private AudioClip approachCue = null;
        [SerializeField] private AudioClip rescueCue = null;
        [SerializeField, Range(0f, 1f)] private float level = 0.55f;
        private AudioSource source;
        private AudioClip standIn;
        private float fade = 1f;

        internal void Arrive()
        {
            if (!isActiveAndEnabled) return;
            source = GetComponent<AudioSource>();
            if (!source.isActiveAndEnabled) return;
            source.outputAudioMixerGroup = GameSettings.SfxGroup;
            source.ignoreListenerPause = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            fade = 1f;
            Apply();
            if (!rotorLoop && !standIn) standIn = Beat();
            source.clip = rotorLoop ? rotorLoop : standIn;
            source.loop = true;
            source.Play();
            if (approachCue) source.PlayOneShot(approachCue);
        }

        internal void Board()
        {
            if (source && source.isActiveAndEnabled && rescueCue) source.PlayOneShot(rescueCue);
        }

        internal void FadeOut(float progress)
        {
            fade = 1f - progress;
            Apply();
        }

        // Quieter under a recorded voice.
        private void LateUpdate() => Apply();

        private void Apply()
        {
            if (source) source.volume = level * fade * DialogueOutput.Lane.Rotor;
        }

        internal void StopPlayback()
        {
            if (source) source.Stop();
        }

        private void OnDisable() => StopPlayback();

        private void OnDestroy()
        {
            if (standIn) Destroy(standIn);
        }

        // One second of a two-blade rotor: ten soft thumps in filtered noise over a turbine hum. All parts repeat exactly
        // once a second, so the loop has no seam.
        private static AudioClip Beat()
        {
            const int rate = 22050, beats = 10;
            var random = new System.Random(27);
            var noise = new float[rate];
            for (int i = 0; i < rate; i++) noise[i] = (float)random.NextDouble() * 2f - 1f;
            var data = new float[rate];
            float low = 0f;
            for (int i = -rate / 4; i < rate; i++) // the lead-in settles the filter on the end of the loop
            {
                low += 0.09f * (noise[(i + rate) % rate] - low);
                if (i < 0) continue;
                float t = i / (float)rate, beat = Mathf.Repeat(t * beats, 1f);
                float thump = Mathf.Min(1f, beat * 14f) * Mathf.Exp(-beat * 5.5f);
                data[i] = 0.85f * thump * (low * 2.4f + 0.5f * Mathf.Sin(2f * Mathf.PI * 50f * t)) + 0.18f * low +
                    0.05f * Mathf.Sin(2f * Mathf.PI * 180f * t);
            }
            var clip = AudioClip.Create("Rotor stand-in", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
