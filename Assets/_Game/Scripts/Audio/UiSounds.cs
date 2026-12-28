using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Procedural interface sounds (focus move and confirm), synthesised at runtime so no audio file is shipped.
    /// They play through the mixer's SFX group and ignore the pause, so menus stay audible.
    /// </summary>
    public static class UiSounds
    {
        private const int Rate = 44100;
        private static AudioSource sfx;
        private static AudioClip move, submit;

        public static void Move() => Play(move ? move : move = Tone("UI_Move", 1250f, 0.035f, 0.18f));
        public static void Submit() => Play(submit ? submit : submit = Tone("UI_Submit", 620f, 0.09f, 0.25f));

        // The menu theme is owned by the AudioDirector, which starts it whenever the MainMenu scene loads.
        // Kept as no-ops so existing callers stay valid.
        public static void StartDrone() { }
        public static void StopDrone() { }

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
    }
}
