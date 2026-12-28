using System;
using UnityEngine;
using UnityEngine.Audio;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Player options kept in PlayerPrefs: master, music and SFX volume (0..1) and a mouse sensitivity multiplier.
    /// Volumes drive the exposed parameters of the MainMixer AudioMixer (Resources/MainMixer). Without the mixer the
    /// master volume falls back to <see cref="AudioListener.volume"/>.
    /// </summary>
    public static class GameSettings
    {
        public const string MixerResource = "MainMixer";
        public const string MasterParameter = "MasterVolume";
        public const string MusicParameter = "MusicVolume";
        public const string SfxParameter = "SFXVolume";
        public const float MinSensitivity = 0.25f;
        public const float MaxSensitivity = 3f;

        public const string MasterKey = "TLS.Settings.Master";
        public const string MusicKey = "TLS.Settings.Music";
        public const string SfxKey = "TLS.Settings.Sfx";
        public const string SensitivityKey = "TLS.Settings.MouseSensitivity";
        public const string ShowFpsKey = "TLS.Settings.ShowFps";

        private static bool loaded, showFps;
        private static float master = 0.8f, music = 0.6f, sfx = 0.8f, sensitivity = 1f;
        private static AudioMixer mixer;
        private static bool mixerSearched;

        public static event Action Changed;

        public static float MasterVolume { get { Load(); return master; } set => Set(ref master, Mathf.Clamp01(value)); }
        public static float MusicVolume { get { Load(); return music; } set => Set(ref music, Mathf.Clamp01(value)); }
        public static float SfxVolume { get { Load(); return sfx; } set => Set(ref sfx, Mathf.Clamp01(value)); }

        /// <summary>Multiplier on the camera's mouse sensitivity, 1 = authored value.</summary>
        public static float MouseSensitivity
        {
            get { Load(); return sensitivity; }
            set => Set(ref sensitivity, Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
        }

        /// <summary>The small frame rate line in the corner. Off unless the player asks for it.</summary>
        public static bool ShowFps
        {
            get { Load(); return showFps; }
            set
            {
                Load();
                if (showFps == value)
                    return;
                showFps = value;
                Changed?.Invoke();
            }
        }

        public static AudioMixer Mixer
        {
            get
            {
                if (!mixerSearched)
                {
                    mixerSearched = true;
                    mixer = Resources.Load<AudioMixer>(MixerResource);
                }
                return mixer;
            }
        }

        public static AudioMixerGroup MusicGroup => FindGroup("Music");
        public static AudioMixerGroup SfxGroup => FindGroup("SFX");

        /// <summary>Writes the current values to PlayerPrefs.</summary>
        public static void Save()
        {
            Load();
            PlayerPrefs.SetFloat(MasterKey, master);
            PlayerPrefs.SetFloat(MusicKey, music);
            PlayerPrefs.SetFloat(SfxKey, sfx);
            PlayerPrefs.SetFloat(SensitivityKey, sensitivity);
            PlayerPrefs.SetInt(ShowFpsKey, showFps ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Pushes the volumes to the mixer. Called on load and after every change.</summary>
        public static void Apply()
        {
            Load();
            AudioMixer target = Mixer;
            if (target)
            {
                target.SetFloat(MasterParameter, ToDecibels(master));
                target.SetFloat(MusicParameter, ToDecibels(music));
                target.SetFloat(SfxParameter, ToDecibels(sfx));
                AudioListener.volume = 1f;
            }
            else
                AudioListener.volume = master;
        }

        /// <summary>Linear 0..1 to mixer decibels; 0 maps to -80 dB (silent).</summary>
        public static float ToDecibels(float linear) => linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;

        private static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            master = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, master));
            music = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, music));
            sfx = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxKey, sfx));
            sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, sensitivity), MinSensitivity, MaxSensitivity);
            showFps = PlayerPrefs.GetInt(ShowFpsKey, 0) != 0;
        }

        private static void Set(ref float field, float value)
        {
            Load();
            if (Mathf.Approximately(field, value))
                return;
            field = value;
            Apply();
            Changed?.Invoke();
        }

        private static AudioMixerGroup FindGroup(string name)
        {
            AudioMixer target = Mixer;
            if (!target)
                return null;
            AudioMixerGroup[] groups = target.FindMatchingGroups(name);
            return groups.Length > 0 ? groups[0] : null;
        }

        // Mixer values reset when audio restarts; push the saved values before the first scene runs.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnStart()
        {
            loaded = false;
            mixerSearched = false;
            Apply();
        }
    }
}
