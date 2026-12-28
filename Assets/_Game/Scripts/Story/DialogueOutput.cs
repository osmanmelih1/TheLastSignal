using System;
using TheLastSignal.Game;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.Story
{
    /// <summary>
    /// The one place speech reaches the player: who may talk, the subtitle at the bottom of the picture, the voice when a
    /// recording exists, and how far music, ambience and rotor step back for it. Without recordings the text runs alone.
    /// </summary>
    internal static class DialogueOutput
    {
        private const float Width = 1000f, OneLine = 44f, TwoLines = 76f;
        private const int Letters = 26;
        private static SubtitlePreference preference;
        private static AudioSource active;
        internal static DialoguePolicy Lane { get; private set; } = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Lane = new DialoguePolicy();
            preference = null;
            active = null;
        }

        internal static SubtitlePreference Subtitles => preference ??= new SubtitlePreference(
            PlayerPrefs.GetInt, (key, value) => { PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); });

        internal static bool Begin(object owner, VoicePriority priority, Action stop)
        {
            if (!Lane.Begin(owner, priority, stop)) return false;
            active = null;
            return true;
        }

        internal static void End(object owner)
        {
            if (!Lane.Owns(owner)) return;
            if (active) active.Stop();
            active = null;
            Lane.End(owner);
        }

        /// <summary>Length of the voice that has started, or 0 when the text has to keep the time.</summary>
        internal static float Play(object owner, AudioSource source, AudioClip clip, float window = float.PositiveInfinity)
        {
            if (!Lane.Owns(owner)) return 0f;
            if (active) active.Stop();
            active = null;
            if (!source || !source.isActiveAndEnabled || !clip || clip.loadState != AudioDataLoadState.Loaded ||
                !DialoguePolicy.CanPlay(clip.length, window)) return 0f;
            var group = GameSettings.SfxGroup;
            if (!group) return 0f;
            source.playOnAwake = false;
            source.loop = source.ignoreListenerPause = false;
            source.spatialBlend = 0f;
            source.outputAudioMixerGroup = group;
            source.clip = clip;
            source.Play();
            active = source;
            return clip.length;
        }

        /// <summary>A recorded voice is running, not only a subtitle. Lips move only then.</summary>
        internal static bool HasVoice => active && active.isPlaying;

        /// <summary>Called once a frame by AudioDirector.</summary>
        internal static void UpdateMix(float dt)
        {
            bool audible = active && active.isPlaying && !active.mute && active.volume > 0f &&
                !AudioListener.pause && GameSettings.MasterVolume > .0001f && GameSettings.SfxVolume > .0001f;
            Lane.TickMix(audible, dt);
        }

        // ---------------------------------------------------------------- subtitle: white on a dark plate, two lines at most

        internal static Text Caption(Transform hud, float bottom, string hint = null)
        {
            Image plate = UiTheme.Fill("Subtitles", hud, new Color(0f, 0f, 0f, .5f));
            plate.raycastTarget = false;
            UiTheme.Place(plate.rectTransform, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0f, bottom), new Vector2(Width, TwoLines));
            Text label = UiTheme.Label("Text", plate.transform, "", Letters, TextAnchor.MiddleCenter, Color.white);
            UiTheme.Stretch(label.rectTransform);
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            if (hint != null)
            {
                Text key = UiTheme.Label("Hint", plate.transform, hint, 18, TextAnchor.UpperCenter, UiTheme.Muted);
                UiTheme.Place(key.rectTransform, new Vector2(.5f, 0f), new Vector2(.5f, 1f), new Vector2(0f, -6f), new Vector2(300f, 24f));
            }
            return label;
        }

        /// <summary>Always with the name: on the roof both are often behind the camera.</summary>
        internal static void Write(Text caption, string speaker, string text)
        {
            caption.text = Wrap(speaker + ": " + text);
            var plate = (RectTransform)caption.transform.parent;
            bool two = caption.text.IndexOf('\n') >= 0;
            plate.sizeDelta = new Vector2(Mathf.Min(Width, caption.preferredWidth + 40f), two ? TwoLines : OneLine);
        }

        /// <summary>The object stays active, because a voice plays on it with subtitles off as well.</summary>
        internal static void Show(Text caption, bool visible)
        {
            if (caption.enabled == visible) return;
            foreach (Graphic part in caption.transform.parent.GetComponentsInChildren<Graphic>(true)) part.enabled = visible;
        }

        internal static void Remove(Text caption)
        {
            if (!caption) return;
            Show(caption, false);
            UnityEngine.Object.Destroy(caption.transform.parent.gameObject);
        }

        /// <summary>One line up to 42 characters, otherwise two of about the same length.</summary>
        internal static string Wrap(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string value = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (value.Length <= 42) return value;
            int split = -1;
            for (int i = 1; i < value.Length - 1; i++)
                if (value[i] == ' ' && (split < 0 || Math.Abs(i * 2 - value.Length) < Math.Abs(split * 2 - value.Length)))
                    split = i;
            return split < 0 ? value : value.Substring(0, split) + "\n" + value.Substring(split + 1);
        }
    }
}
