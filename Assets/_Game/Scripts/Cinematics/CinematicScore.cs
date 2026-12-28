using System.Collections.Generic;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Story;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Music, world, effects, voices and subtitles of one cinematic, each at its second. It outlives the pictures: the music
    /// of the opening runs on into the game, that of the ending over the last screen. The chapter's own music and ambience
    /// step back for as long.
    /// </summary>
    internal sealed class CinematicScore : MonoBehaviour
    {
        private sealed class Cue
        {
            public string Name, Lips;
            public float At, Gain = 1f;
            public bool Music, World, Voice, Played;
            public AudioClip Clip;
            public AudioSource Source;
        }

        private struct Line
        {
            public string Id, Speaker, Turkish, English;
            public float From, To;
        }

        // The forest of the opening fades by itself in its last three seconds, and the chapter's own air comes in below it.
        private const float WorldTail = 3f, LostStep = 0.15f;
        private readonly List<Cue> cues = new();
        private readonly List<Line> lines = new();
        private readonly List<string> missing = new();
        private VoicePriority priority;
        private Transform hud;
        private AudioSource voice;
        private Text caption;
        private int shown = -1;
        private float now, fade = 1f, fadeSpeed;

        /// <summary>The line on the screen, also while subtitles are switched off.</summary>
        internal string LineNow => shown >= 0 ? lines[shown].Id : null;
        internal Text Caption => caption;
        internal IReadOnlyList<string> Missing => missing;
        internal int Voices { get; private set; }
        internal float Fade => fade;

        internal bool Ready
        {
            get
            {
                foreach (Cue cue in cues)
                    if (cue.Clip.loadState is AudioDataLoadState.Unloaded or AudioDataLoadState.Loading) return false;
                return true;
            }
        }

        internal static CinematicScore Create(CinematicReel reel, Transform interfaceRoot, VoicePriority priority)
        {
            var score = new GameObject("Cinematic score").AddComponent<CinematicScore>();
            score.hud = interfaceRoot;
            score.priority = priority;
            score.Read(reel);
            return score;
        }

        private void Read(CinematicReel reel)
        {
            var effects = new CinematicTable(reel.Effects);
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects.Text(i, "sahne") != reel.Scene) continue;
                string file = effects.Text(i, "dosya");
                Add(reel, file, effects.Number(i, "sinematik_sn"), new Cue
                {
                    Gain = Mathf.Pow(10f, effects.Number(i, "seviye_dB") / 20f), Music = file.StartsWith("MUS_"), World = file.Contains("Forest")
                });
            }
            var voices = new CinematicTable(reel.Voices);
            for (int i = 0; i < voices.Count; i++)
            {
                string lips = voices.Text(i, "lip");
                Add(reel, voices.Text(i, "wav"), voices.Number(i, "sinematik_sn"), new Cue { Voice = true, Lips = lips.StartsWith("Lip_") ? lips : null });
            }
            var texts = new CinematicTable(reel.Subtitles);
            for (int i = 0; i < texts.Count; i++)
                lines.Add(new Line
                {
                    Id = texts.Text(i, "id"), Speaker = texts.Text(i, "speaker"), Turkish = texts.Text(i, "tr"), English = texts.Text(i, "en"),
                    From = reel.SubtitlesFrom + texts.Number(i, "start"), To = reel.SubtitlesFrom + texts.Number(i, "end")
                });
        }

        private void Add(CinematicReel reel, string file, float at, Cue cue)
        {
            cue.Clip = reel.Clip(file);
            if (!cue.Clip)
            {
                missing.Add(file);
                return;
            }
            cue.Name = cue.Clip.name;
            cue.At = at;
            if (cue.Clip.loadState == AudioDataLoadState.Unloaded) cue.Clip.LoadAudioData();
            cues.Add(cue);
        }

        internal bool Begin() => DialogueOutput.Begin(this, priority, Hush);

        /// <summary>The mouth that belongs to this second, or null.</summary>
        internal bool Lips(float second, out string state, out float since)
        {
            foreach (Cue cue in cues)
                if (cue.Lips != null && second >= cue.At && second < cue.At + cue.Clip.length + 0.1f)
                {
                    state = cue.Lips;
                    since = second - cue.At;
                    return true;
                }
            state = null;
            since = 0f;
            return false;
        }

        /// <summary>Once a frame while the picture runs, and afterwards for as long as something still sounds.</summary>
        internal void Tick(float second)
        {
            now = second;
            foreach (Cue cue in cues)
            {
                float into = second - cue.At;
                if (into < 0f || into >= cue.Clip.length) continue;
                if (!cue.Played) Sound(cue, into);
                // A long hitch: the sound ran on while the picture stood still. Automated runs have no real clock.
                else if (!cue.Voice && Time.captureDeltaTime <= 0f && cue.Source.isPlaying && Mathf.Abs(cue.Source.time - into) > LostStep)
                    cue.Source.time = into;
            }
            Write(second);
        }

        private void Sound(Cue cue, float late)
        {
            cue.Played = true;
            if (cue.Voice)
            {
                if (!voice) voice = gameObject.AddComponent<AudioSource>();
                cue.Source = voice;
                if (DialogueOutput.Play(this, voice, cue.Clip) > 0f) Voices++;
            }
            else
            {
                AudioSource source = cue.Source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.outputAudioMixerGroup = cue.Music ? GameSettings.MusicGroup : GameSettings.SfxGroup;
                source.clip = cue.Clip;
                source.volume = Level(cue);
                source.Play();
            }
            if (late > 0.05f) cue.Source.time = Mathf.Min(late, cue.Clip.length - 0.01f);
        }

        private float Level(Cue cue) => cue.Gain * fade * (cue.Music ? DialogueOutput.Lane.Music : cue.World ? DialogueOutput.Lane.Ambience : 1f);

        private void Write(float second)
        {
            int line = -1;
            for (int i = 0; i < lines.Count; i++)
                if (second >= lines[i].From && second < lines[i].To) line = i;
            if (!DialogueOutput.Lane.Owns(this)) line = -1;
            if (line != shown)
            {
                shown = line;
                if (line < 0) Clear();
                else
                {
                    bool english = DialogueOutput.Subtitles.English;
                    if (!caption && hud) caption = DialogueOutput.Caption(hud, 42f);
                    if (caption) DialogueOutput.Write(caption, Name(lines[line].Speaker, english), english ? lines[line].English : lines[line].Turkish);
                }
            }
            if (caption) DialogueOutput.Show(caption, shown >= 0 && DialogueOutput.Subtitles.Enabled);
        }

        private static string Name(string speaker, bool english) => speaker == "Radio" && !english ? "Telsiz" : speaker;

        /// <summary>While the game is paused the text would lie over the menu.</summary>
        internal void Hide()
        {
            if (caption) DialogueOutput.Show(caption, false);
        }

        private void Clear()
        {
            DialogueOutput.Remove(caption);
            caption = null;
            shown = -1;
        }

        private void Hush()
        {
            Clear();
            if (voice) voice.Stop();
        }

        /// <summary>The last word is spoken: the lane is free again, music and world go on.</summary>
        internal void EndSpeech()
        {
            Clear();
            DialogueOutput.End(this);
        }

        internal void FadeOut(float seconds)
        {
            Clear();
            fadeSpeed = 1f / Mathf.Max(0.01f, seconds);
        }

        private void Update()
        {
            if (fadeSpeed > 0f) fade = Mathf.MoveTowards(fade, 0f, fadeSpeed * Time.unscaledDeltaTime);
            bool music = false, world = false, sounds = false;
            foreach (Cue cue in cues)
            {
                if (!cue.Source || cue.Voice && cue.Source.clip != cue.Clip) continue;
                cue.Source.volume = cue.Voice ? fade : Level(cue);
                if (!cue.Source.isPlaying && !AudioListener.pause) continue;
                sounds = true;
                music |= cue.Music;
                world |= cue.World && cue.Source.time < cue.Clip.length - WorldTail;
            }
            AudioDirector.StepBack(music && fade > 0f, world && fade > 0f);
            if (fade <= 0f || sounds || now <= 0f || !Over) return;
            Destroy(gameObject);
        }

        /// <summary>Set when nobody calls <see cref="Tick"/> any more and the last sounds only have to run out.</summary>
        internal bool Over { get; set; }

        private void LateUpdate()
        {
            if (fade <= 0f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Clear();
            DialogueOutput.End(this);
            AudioDirector.StepBack(false, false);
        }
    }
}
