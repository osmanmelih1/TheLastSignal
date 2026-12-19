using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Procedural interface sounds and a low ambient drone, synthesised at runtime so no audio file is shipped.
    /// Interface sounds play through the mixer's SFX group, the drone through its Music group, so the settings
    /// sliders have audible targets. These are placeholders until the team adds licensed audio.
    /// </summary>
    public static class UiSounds
    {
        private const int Rate = 44100;
        private static AudioSource sfx;
        private static AudioSource music;
        private static AudioClip move, submit, drone;

        public static void Move() => Play(move ? move : move = Tone("UI_Move", 1250f, 0.035f, 0.18f));
        public static void Submit() => Play(submit ? submit : submit = Tone("UI_Submit", 620f, 0.09f, 0.25f));

        /// <summary>Starts the looping menu drone, or keeps it running.</summary>
        public static void StartDrone()
        {
            AudioSource source = Host(ref music, "UI_Music", GameSettings.MusicGroup);
            if (!source)
                return;
            source.clip = drone ? drone : drone = Drone();
            source.loop = true;
            source.volume = 0.55f;
            if (!source.isPlaying)
                source.Play();
        }

        public static void StopDrone()
        {
            if (music)
                music.Stop();
        }

        private static void Play(AudioClip clip)
        {
            AudioSource source = Host(ref sfx, "UI_Sfx", GameSettings.SfxGroup);
            if (source && clip)
                source.PlayOneShot(clip);
        }

        private static AudioSource Host(ref AudioSource source, string name, UnityEngine.Audio.AudioMixerGroup group)
        {
            if (source)
                return source;
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            // Pause menus pause the AudioListener; interface sounds must still play.
            source.ignoreListenerPause = true;
            source.outputAudioMixerGroup = group;
            return source;
        }

        private static AudioClip Tone(string name, float frequency, float seconds, float gain)
        {
            int length = Mathf.CeilToInt(Rate * seconds);
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float envelope = Mathf.Exp(-t * 9f / seconds) * Mathf.Clamp01(t * 2000f);
                data[i] = gain * envelope * (Mathf.Sin(2f * Mathf.PI * frequency * t) +
                                             0.3f * Mathf.Sin(2f * Mathf.PI * frequency * 2.01f * t));
            }
            AudioClip clip = AudioClip.Create(name, length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Eight-second loop: detuned low partials with slow swells. Whole cycles per loop keep it seamless.
        private static AudioClip Drone()
        {
            const float seconds = 8f;
            int length = (int)(Rate * seconds);
            var data = new float[length * 2];
            float[] partials = { 55f, 82.5f, 110.25f, 164.75f };
            float[] gains = { 0.22f, 0.12f, 0.08f, 0.04f };
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * t / seconds);
                float left = 0f, right = 0f;
                for (int p = 0; p < partials.Length; p++)
                {
                    float wobble = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (p + 1) * t / seconds);
                    left += gains[p] * wobble * Mathf.Sin(2f * Mathf.PI * partials[p] * t);
                    right += gains[p] * (1f - 0.5f * wobble) * Mathf.Sin(2f * Mathf.PI * (partials[p] + 0.125f) * t);
                }
                data[i * 2] = left * swell * 0.8f;
                data[i * 2 + 1] = right * swell * 0.8f;
            }
            AudioClip clip = AudioClip.Create("UI_Drone", length, 2, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
