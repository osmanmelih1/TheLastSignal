using System;

namespace TheLastSignal.Story
{
    internal enum VoicePriority { Chapter, Opening, Finale, Radio }

    // One owner per exchange. A released owner cannot clear its replacement.
    internal sealed class DialoguePolicy
    {
        private object owner;
        private VoicePriority priority;
        private Action interrupt;
        private float depth;
        private bool changing;

        internal bool Owns(object token) => token != null && ReferenceEquals(owner, token);

        internal bool Begin(object token, VoicePriority value, Action stop)
        {
            if (changing || Owns(token) || token == null || stop == null || (owner != null && value <= priority))
                return false;
            changing = true;
            try
            {
                interrupt?.Invoke();
                owner = token;
                priority = value;
                interrupt = stop;
                return true;
            }
            finally { changing = false; }
        }

        internal void End(object token)
        {
            if (!Owns(token)) return;
            owner = null;
            interrupt = null;
        }

        internal static float Duration(float estimate, float clipSeconds)
        {
            if (clipSeconds > 0f && !float.IsInfinity(clipSeconds)) return clipSeconds;
            return estimate >= .5f && !float.IsInfinity(estimate) ? estimate : 3f;
        }

        internal static float Advance(float remaining, float seconds, bool paused) =>
            paused || !(seconds > 0f) ? remaining : Math.Max(0f, remaining - seconds);

        internal static bool CanPlay(float length, float window = float.PositiveInfinity) =>
            length > 0 && !float.IsInfinity(length) && length <= window;

        internal static bool Show(bool enabled, bool paused, string text) =>
            enabled && !paused && !string.IsNullOrWhiteSpace(text);

        internal static bool CanRequestTalk(bool duru, bool hasLine, bool paused, bool ownsLane) =>
            duru && hasLine && !paused && ownsLane;

        internal void TickMix(bool audible, float dt)
        {
            if (!(dt > 0f)) return;
            depth = owner != null && audible ? Math.Min(1f, depth + dt / .15f) : Math.Max(0f, depth - dt / .40f);
        }

        private float Gain(float db) => (float)Math.Pow(10d, db * depth / 20d);
        internal float Music => Gain(-7.5f);
        internal float Ambience => Gain(-4f);
        internal float Rotor => Gain(-8f);
    }

    internal sealed class SubtitlePreference
    {
        internal const string Key = "TLS.Settings.SubtitlesTR", LanguageKey = "TLS.Settings.SubtitlesEN";
        private readonly Action<string, int> write;
        internal bool Enabled { get; private set; }
        /// <summary>Turkish is the default; the voices are English either way.</summary>
        internal bool English { get; private set; }

        internal SubtitlePreference(Func<string, int, int> read, Action<string, int> save)
        {
            write = save;
            Enabled = read(Key, 1) != 0;
            English = read(LanguageKey, 0) != 0;
        }

        internal void SetEnglish(bool english)
        {
            if (English == english) return;
            write(LanguageKey, english ? 1 : 0);
            English = english;
        }

        internal void Set(bool enabled)
        {
            if (Enabled == enabled) return;
            write(Key, enabled ? 1 : 0);
            Enabled = enabled;
        }
    }
}
