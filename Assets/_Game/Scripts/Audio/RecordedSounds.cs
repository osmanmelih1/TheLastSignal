using System;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Recordings and rendered loops that take the place of generated sounds. A cue or track without an entry is still
    /// synthesised by <see cref="SoundLibrary"/>. Levels, ranges and limits stay in its table and are not repeated here.
    /// </summary>
    [CreateAssetMenu(menuName = "The Last Signal/Recorded Sounds")]
    public sealed class RecordedSounds : ScriptableObject
    {
        public const string ResourceKey = "RecordedSounds";

        [Serializable]
        private struct CueEntry
        {
            public SoundCue cue;
            public AudioClip[] clips;
        }

        [Serializable]
        private struct TrackEntry
        {
            public MusicTrack track;
            public AudioClip clip;
        }

        [SerializeField] private CueEntry[] cues = Array.Empty<CueEntry>();
        [SerializeField] private TrackEntry[] tracks = Array.Empty<TrackEntry>();

        /// <summary>The recordings of a cue, or null when it is synthesised. A list with a missing clip does not count.</summary>
        public AudioClip[] Clips(SoundCue cue)
        {
            foreach (CueEntry entry in cues)
                if (entry.cue == cue && entry.clips is { Length: > 0 } && Array.TrueForAll(entry.clips, c => c))
                    return entry.clips;
            return null;
        }

        public AudioClip Loop(MusicTrack track)
        {
            foreach (TrackEntry entry in tracks)
                if (entry.track == track && entry.clip)
                    return entry.clip;
            return null;
        }
    }
}
