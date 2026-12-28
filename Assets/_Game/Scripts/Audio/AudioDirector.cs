using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using TheLastSignal.AI;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Story;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Plays every game sound through one fixed pool of AudioSources: 2D voices for the player's own sounds,
    /// 3D voices with custom roll-off and wall occlusion for the world, plus dedicated music, stinger and
    /// ambience sources. Effects route to the mixer's SFX group, music to its Music group, so the settings
    /// sliders control everything. Gameplay noise for AI stays on <see cref="SoundBus"/>; this class only listens.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class AudioDirector : MonoBehaviour
    {
        public const int Voices2D = 10;
        public const int Voices3D = 24;
        private const float MusicLevel = 0.36f;
        // The threat layer is quieter by itself: below this a chase would lower the music instead of raising it.
        private const float TensionLevel = 2f;
        private const float AmbienceLevel = 0.32f;
        private const float PauseDuck = 0.4f;

        public static AudioDirector Instance { get; private set; }

        [Serializable]
        private sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public bool Spatial;
            public bool Active;
            public SoundCue Cue;
            public int Priority;
            public float Started;
            public float BaseVolume;
            public Transform Follow;
            public Vector3 FollowOffset;
            public float Occlusion;
        }

        // Kept serializable so Editor hot reload retains the existing source pool.
        private List<Voice> voices = new();
        private AudioSource calm, tension, sting, ambience;
        private readonly AudioClip[][] cueClips = new AudioClip[SoundLibrary.CueCount][];
        private readonly Dictionary<MusicTrack, AudioClip> musicClips = new();
        private readonly HashSet<MusicTrack> pending = new();
        private readonly ConcurrentQueue<(int cue, int variant, MusicTrack track, float[] data)> completed = new();
        private readonly float[] lastStart = new float[SoundLibrary.CueCount];
        private readonly int[] lastVariant = new int[SoundLibrary.CueCount];
        private int sfxRemaining = -1;
        private RecordedSounds recorded;

        // Stats for tests.
        private readonly int[] played = new int[SoundLibrary.CueCount];
        private readonly int[] culled = new int[SoundLibrary.CueCount];
        private readonly int[] limited = new int[SoundLibrary.CueCount];
        private readonly int[] peakInstances = new int[SoundLibrary.CueCount];

        private readonly List<NpcAudio> npcs = new();
        private MusicTrack? wantCalm, wantTension, wantAmbience;
        private MusicTrack? playingCalm, playingAmbience;
        private float tensionWeight, tensionTarget;
        private float musicFade = 1f, musicFadeTarget = 1f, musicFadeRate = 1f;
        private float ambienceFade = 1f, ambienceFadeTarget = 1f;
        private float duck = 1f, gunDuck = 1f, voiceDuck = 1f;
        private float headroom = 1f;
        private GameSession session;
        private EnemyWaveSpawner[] spawners = Array.Empty<EnemyWaveSpawner>();
        private Transform listener;
        private MasterLimiter limiter;
        private float foldedPeak;
        private int foldedReductions;
        private float nextScan, nextThreat, nextOcclusion, stingAt = -1f;
        private int occluderMask;
        private int handledScene;
        private readonly float[] outputBuffer = new float[512];

        public float SceneStartTime { get; private set; }
        public string Context { get; private set; } = string.Empty;
        public bool SfxReady => sfxRemaining == 0;
        public int VoiceCount => voices.Count;
        public int ActiveVoices { get; private set; }
        public int PeakActiveVoices { get; private set; }
        public float TensionWeight => tensionWeight;
        public float PeakTension { get; private set; }
        public bool Ducked => duck < 0.99f;
        public float OutputPeak { get; private set; }
        public int ClippedSamples { get; private set; }
        public int OutputBlocks { get; private set; }
        public MusicTrack? LastSting { get; private set; }
        public float GenerationMilliseconds { get; private set; }
        public bool LimiterActive => limiter && limiter.isActiveAndEnabled;
        /// <summary>Highest mix peak before the limiter since the last stats reset.</summary>
        public float PreLimiterPeak => Mathf.Max(foldedPeak, limiter ? limiter.InputPeak : 0f);
        public int LimiterReductions => foldedReductions + (limiter ? limiter.Reductions : 0);
        /// <summary>Name of the <see cref="MusicTrack"/> each bed plays, whether it is generated or a file.</summary>
        public string CalmClip => TrackOf(calm);
        public string TensionClip => TrackOf(tension);
        public string AmbienceClip => TrackOf(ambience);
        public bool MusicPlaying => calm && calm.isPlaying;
        public bool AmbiencePlaying => ambience && ambience.isPlaying;
        public bool StingPlaying => sting && sting.isPlaying;
        public float CalmVolume => calm ? calm.volume : 0f;
        public float TensionVolume => tension ? tension.volume : 0f;
        public float AmbienceVolume => ambience ? ambience.volume : 0f;
        public int TrackedNpcs => npcs.Count;

        public int Played(SoundCue cue) => played[(int)cue];
        public int Culled(SoundCue cue) => culled[(int)cue];
        public int Limited(SoundCue cue) => limited[(int)cue];
        public int PeakInstances(SoundCue cue) => peakInstances[(int)cue];

        private string TrackOf(AudioSource bed)
        {
            if (!bed || !bed.clip) return string.Empty;
            foreach (KeyValuePair<MusicTrack, AudioClip> track in musicClips)
                if (track.Value == bed.clip) return track.Key.ToString();
            return bed.clip.name;
        }

        /// <summary>True when files, and not the synthesis, sound for this cue.</summary>
        public bool IsRecorded(SoundCue cue) => recorded && recorded.Clips(cue) != null;
        public bool IsRecorded(MusicTrack track) => recorded && recorded.Loop(track);

        /// <summary>Enemies whose throat is heard right now; hits on them do not count.</summary>
        public int ActiveNpcVoices
        {
            get
            {
                int n = 0;
                foreach (Voice v in voices)
                    if (v.Active && v.Cue is SoundCue.RunnerIdle or SoundCue.RunnerInvestigate or SoundCue.RunnerDetect or
                            SoundCue.RunnerChase or SoundCue.RunnerAttack or SoundCue.RunnerDeath or SoundCue.ListenerIdle or
                            SoundCue.ListenerInvestigate or SoundCue.ListenerNotice or SoundCue.ListenerDetect or
                            SoundCue.ListenerChase or SoundCue.ListenerAttack or SoundCue.ListenerDeath) n++;
                return n;
            }
        }

        /// <summary>World or player voices currently sounding (stingers excluded).</summary>
        public int ActiveEffectVoices
        {
            get
            {
                int n = 0;
                foreach (Voice v in voices)
                    if (v.Active && !SoundLibrary.Spec(v.Cue).Music) n++;
                return n;
            }
        }

        public int InstancesOf(SoundCue cue)
        {
            int n = 0;
            foreach (Voice v in voices)
                if (v.Active && v.Cue == cue) n++;
            return n;
        }

        /// <summary>True when every source outputs to its intended mixer group.</summary>
        public bool AllRouted
        {
            get
            {
                AudioMixerGroup sfx = GameSettings.SfxGroup, music = GameSettings.MusicGroup;
                if (!sfx || !music) return false;
                if (calm.outputAudioMixerGroup != music || tension.outputAudioMixerGroup != music ||
                    sting.outputAudioMixerGroup != music || ambience.outputAudioMixerGroup != sfx)
                    return false;
                foreach (Voice v in voices)
                {
                    if (!v.Active) continue;
                    AudioMixerGroup want = SoundLibrary.Spec(v.Cue).Music ? music : sfx;
                    if (v.Source.outputAudioMixerGroup != want) return false;
                }
                return true;
            }
        }

        public void ResetStats()
        {
            Array.Clear(played, 0, played.Length);
            Array.Clear(culled, 0, culled.Length);
            Array.Clear(limited, 0, limited.Length);
            Array.Clear(peakInstances, 0, peakInstances.Length);
            PeakActiveVoices = 0;
            PeakTension = 0f;
            OutputPeak = 0f;
            ClippedSamples = 0;
            OutputBlocks = 0;
            if (limiter) limiter.ResetStats();
            foldedPeak = 0f;
            foldedReductions = 0;
        }

        /// <summary>3D maximum distance of a world voice playing this cue, or -1 when none plays.</summary>
        public float ActiveRange(SoundCue cue)
        {
            foreach (Voice v in voices)
                if (v.Active && v.Cue == cue)
                    return v.Spatial ? v.Source.maxDistance : 0f;
            return -1f;
        }

        // ================================================================ lifetime

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("AudioDirector");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<AudioDirector>();
        }

        private void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            occluderMask = LayerMask.GetMask("Default", "World");
            AudioMixerGroup sfx = GameSettings.SfxGroup, music = GameSettings.MusicGroup;
            var rolloff = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.06f, 0.92f), new Keyframe(0.2f, 0.5f),
                new Keyframe(0.45f, 0.2f), new Keyframe(0.75f, 0.06f), new Keyframe(1f, 0f));
            for (int i = 0; i < Voices2D + Voices3D; i++)
            {
                bool spatial = i >= Voices2D;
                var go = new GameObject(spatial ? "Voice3D" : "Voice2D");
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.outputAudioMixerGroup = sfx;
                src.spatialBlend = spatial ? 1f : 0f;
                src.dopplerLevel = 0f;
                src.spread = spatial ? 40f : 0f;
                if (spatial)
                {
                    src.rolloffMode = AudioRolloffMode.Custom;
                    src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
                }
                var voice = new Voice { Source = src, Spatial = spatial };
                if (spatial)
                {
                    voice.Filter = go.AddComponent<AudioLowPassFilter>();
                    voice.Filter.cutoffFrequency = 22000f;
                    voice.Filter.enabled = false;
                }
                go.SetActive(true);
                voices.Add(voice);
            }
            calm = MusicSource("Music_Calm", music, true);
            tension = MusicSource("Music_Tension", music, true);
            sting = MusicSource("Music_Sting", music, false);
            ambience = MusicSource("Ambience", sfx, true);
            // The ambience bed belongs to the world: it pauses with the AudioListener.
            ambience.ignoreListenerPause = false;

            Connect();
        }

#if UNITY_EDITOR
        private void OnEnable()
        {
            // A script reload in Play Mode preserves the GameObject but loses statics,
            // delegates and generated clip caches. Awake is not called a second time.
            if (!Application.isPlaying || Instance || !calm) return;
            Instance = this;
            Connect();
            handledScene = -1;
            HandleSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
#endif

        private void Connect()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            ChapterStreamer.ChapterActivated += HandleChapterEntered;
            ChapterStreamer.ChapterRevisited += HandleChapterRevisited;
            ChapterStreamer.ChapterHidden += HandleChapterHidden;
            PassageDoor.Moved += HandlePassageDoor;
            SceneFlow.FadeRequested += HandleFadeRequested;
            SoundBus.Published += HandleNoise;
            recorded = Resources.Load<RecordedSounds>(RecordedSounds.ResourceKey);
            GenerateEffects();
        }

        // The first scene can finish loading before this component subscribes; handle it here instead.
        private void Start() => HandleSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            ChapterStreamer.ChapterActivated -= HandleChapterEntered;
            ChapterStreamer.ChapterRevisited -= HandleChapterRevisited;
            ChapterStreamer.ChapterHidden -= HandleChapterHidden;
            PassageDoor.Moved -= HandlePassageDoor;
            SceneFlow.FadeRequested -= HandleFadeRequested;
            SoundBus.Published -= HandleNoise;
            Instance = null;
        }

        private AudioSource MusicSource(string name, AudioMixerGroup group, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.outputAudioMixerGroup = group;
            // Music carries on, ducked, under the pause menu.
            src.ignoreListenerPause = true;
            return src;
        }

        // ================================================================ synthesis

        private void GenerateEffects()
        {
            int total = 0;
            var files = new bool[SoundLibrary.CueCount];
            for (int c = 0; c < SoundLibrary.CueCount; c++)
            {
                AudioClip[] clips = recorded ? recorded.Clips((SoundCue)c) : null;
                files[c] = clips != null;
                cueClips[c] = clips ?? new AudioClip[SoundLibrary.Spec((SoundCue)c).Variants];
                if (!files[c]) total += cueClips[c].Length;
            }
            sfxRemaining = total;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Task.Run(() =>
            {
                for (int c = 0; c < SoundLibrary.CueCount; c++)
                    for (int v = files[c] ? int.MaxValue : 0; v < SoundLibrary.Spec((SoundCue)c).Variants; v++)
                        completed.Enqueue((c, v, default, SoundLibrary.Generate((SoundCue)c, v)));
                GenerationMilliseconds = watch.ElapsedMilliseconds;
            });
        }

        private void RequestMusic(MusicTrack track)
        {
            if (musicClips.ContainsKey(track)) return;
            AudioClip file = recorded ? recorded.Loop(track) : null;
            if (file)
            {
                musicClips[track] = file;
                return;
            }
            if (!pending.Add(track)) return;
            Task.Run(() => completed.Enqueue((-1, 0, track, SoundLibrary.Generate(track))));
        }

        private void CollectGenerated()
        {
            // Clip creation must happen on the main thread; synthesis already ran on a worker.
            while (completed.TryDequeue(out var item))
            {
                if (item.cue >= 0)
                {
                    SoundCue cue = (SoundCue)item.cue;
                    AudioClip clip = AudioClip.Create($"{cue}_{item.variant}", item.data.Length, 1, SoundLibrary.SfxRate, false);
                    clip.SetData(item.data, 0);
                    cueClips[item.cue][item.variant] = clip;
                    sfxRemaining--;
                }
                else
                {
                    pending.Remove(item.track);
                    AudioClip clip = AudioClip.Create(item.track.ToString(), item.data.Length / 2, 2, SoundLibrary.MusicRate, false);
                    clip.SetData(item.data, 0);
                    musicClips[item.track] = clip;
                }
            }
        }

        // ================================================================ effects

        /// <summary>Plays a 2D cue (player, interface, stinger).</summary>
        public bool Play(SoundCue cue, float volume = 1f, float pitch = 1f) => Play(cue, Vector3.zero, null, volume, pitch);

        /// <summary>
        /// Plays a cue at a world position, optionally following a transform. Returns false when the cue is
        /// beyond its range from the listener, over its voice or rate limit, or not synthesised yet.
        /// </summary>
        public bool Play(SoundCue cue, Vector3 position, Transform follow, float volume = 1f, float pitch = 1f)
        {
            int c = (int)cue;
            CueSpec spec = SoundLibrary.Spec(cue);
            AudioClip[] clips = cueClips[c];
            if (clips == null || clips.Length == 0 || !clips[0])
            {
                limited[c]++;
                return false;
            }
            float now = Time.unscaledTime;
            if (spec.Cooldown > 0f && now - lastStart[c] < spec.Cooldown && played[c] > 0)
            {
                limited[c]++;
                return false;
            }
            // Loops (machinery) keep their voice so they are heard when the player comes back.
            if (spec.Spatial && !spec.Loop && listener && (position - listener.position).sqrMagnitude > spec.MaxDistance * spec.MaxDistance)
            {
                culled[c]++;
                return false;
            }

            Voice voice = null;
            int instances = 0;
            Voice oldestSame = null;
            foreach (Voice v in voices)
            {
                if (!v.Active || v.Cue != cue) continue;
                instances++;
                if (oldestSame == null || v.Started < oldestSame.Started) oldestSame = v;
            }
            if (instances >= spec.MaxInstances)
            {
                if (!spec.Steal)
                {
                    limited[c]++;
                    return false;
                }
                voice = oldestSame;
                voice.Source.Stop();
            }
            voice ??= FreeVoice(spec);
            if (voice == null)
            {
                limited[c]++;
                return false;
            }

            int variant = 0;
            if (clips.Length > 1)
            {
                variant = UnityEngine.Random.Range(0, clips.Length - 1);
                if (variant >= lastVariant[c]) variant++;
            }
            lastVariant[c] = variant;
            AudioClip clip = clips[variant] ? clips[variant] : clips[0];

            AudioSource src = voice.Source;
            src.clip = clip;
            src.loop = spec.Loop;
            src.outputAudioMixerGroup = spec.Music ? GameSettings.MusicGroup : GameSettings.SfxGroup;
            src.ignoreListenerPause = spec.Music;
            src.pitch = pitch * (1f + UnityEngine.Random.Range(-spec.PitchJitter, spec.PitchJitter));
            voice.BaseVolume = Mathf.Clamp01(spec.Volume * volume);
            voice.Occlusion = 0f;
            if (voice.Spatial)
            {
                src.maxDistance = spec.MaxDistance;
                src.transform.position = position;
                voice.Filter.cutoffFrequency = 22000f;
                if (listener && IsOccluded(position)) voice.Occlusion = 1f;
                voice.Filter.enabled = voice.Occlusion > 0f;
                if (voice.Filter.enabled) voice.Filter.cutoffFrequency = OccludedCutoff(cue);
            }
            src.volume = VoiceVolume(voice);
            voice.Active = true;
            voice.Cue = cue;
            voice.Priority = spec.Priority;
            voice.Started = now;
            voice.Follow = follow;
            voice.FollowOffset = follow ? position - follow.position : Vector3.zero;
            src.Play();

            lastStart[c] = now;
            played[c]++;
            peakInstances[c] = Mathf.Max(peakInstances[c], instances + (voice == oldestSame ? 0 : 1));
            // Briefly clear space for distant glass without adding a second, non-spatial copy.
            if (cue == SoundCue.BottleBreak) gunDuck = Mathf.Min(gunDuck, 0.68f);
            if (cue == SoundCue.Gunshot) gunDuck = 0.55f;
            // Enemy vocals within earshot briefly dip the threat layer so the music never hides them.
            if (IsEnemyVocal(cue) && listener && (position - listener.position).sqrMagnitude < spec.MaxDistance * spec.MaxDistance * 0.36f)
                voiceDuck = 0.76f;
            CountActive();
            return true;
        }

        /// <summary>New level for a running loop, 0..1 of the cue's own volume.</summary>
        public void SetCueVolume(SoundCue cue, float volume)
        {
            foreach (Voice v in voices)
                if (v.Active && v.Cue == cue)
                    v.BaseVolume = Mathf.Clamp01(SoundLibrary.Spec(cue).Volume * volume);
        }

        public void StopCue(SoundCue cue)
        {
            foreach (Voice v in voices)
                if (v.Active && v.Cue == cue)
                    Release(v);
        }

        private Voice FreeVoice(CueSpec spec)
        {
            Voice victim = null;
            foreach (Voice v in voices)
            {
                if (v.Spatial != spec.Spatial) continue;
                if (!v.Active) return v;
                if (v.Priority <= spec.Priority && (victim == null || v.Priority < victim.Priority ||
                                                     v.Priority == victim.Priority && v.Started < victim.Started))
                    victim = v;
            }
            if (victim != null) victim.Source.Stop();
            return victim;
        }

        private void Release(Voice v)
        {
            v.Source.Stop();
            v.Source.clip = null;
            if (v.Filter) v.Filter.enabled = false;
            v.Active = false;
            v.Follow = null;
        }

        public float VoiceDuck => voiceDuck;

        private static bool IsEnemyVocal(SoundCue cue) => cue is SoundCue.RunnerDetect or SoundCue.RunnerChase or
            SoundCue.RunnerAttack or SoundCue.RunnerDeath or SoundCue.ListenerDetect or SoundCue.ListenerChase or
            SoundCue.ListenerAttack or SoundCue.ListenerDeath or SoundCue.RunnerHurt or SoundCue.ListenerHurt;

        private float VoiceVolume(Voice v) => v.BaseVolume * headroom * (v.Spatial ? Mathf.Lerp(1f, 0.55f, v.Occlusion) : 1f);

        private static float OccludedCutoff(SoundCue cue) => cue == SoundCue.BottleBreak ? 2500f : 1300f;

        private bool IsOccluded(Vector3 position) =>
            listener && Physics.Linecast(listener.position, position + Vector3.up * 0.2f, occluderMask, QueryTriggerInteraction.Ignore);

        private void StopEffects(bool keepStingers)
        {
            foreach (Voice v in voices)
                if (v.Active && !(keepStingers && SoundLibrary.Spec(v.Cue).Music))
                    Release(v);
            CountActive();
        }

        private void CountActive()
        {
            int n = 0;
            foreach (Voice v in voices)
                if (v.Active) n++;
            ActiveVoices = n;
            PeakActiveVoices = Mathf.Max(PeakActiveVoices, n);
        }

        // ================================================================ scenes and game state

        private static MusicTrack? Track(string scene, string layer) =>
            Enum.TryParse(scene + layer, out MusicTrack track) ? track : null;

        // Machines of the chapter behind the closed door would play on without their walls.
        private void HandleChapterHidden(string sceneName)
        {
            foreach (Voice v in voices)
                if (v.Active && v.Spatial && SoundLibrary.Spec(v.Cue).Loop)
                    Release(v);
            ResumeMachines();
        }

        // A generator that was started earlier still runs when the player comes back to it.
        private void ResumeMachines()
        {
            if (InstancesOf(SoundCue.GeneratorHum) > 0)
                return;
            foreach (ObjectiveSwitch sw in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
                if (sw.IsActivated && (sw.EventId ?? string.Empty).Contains("generator"))
                    Play(SoundCue.GeneratorHum, sw.transform.position, null);
        }

        private void HandlePassageDoor(PassageDoor door, bool opening) =>
            Play(SoundCue.DoorOpen, door.transform.position + Vector3.up * 1.2f, null);

        // The player walked into the next chapter: nothing that sounds is cut. The old music and ambience fade out
        // where they are and the new chapter's own beds then rise.
        private void HandleChapterEntered(string sceneName)
        {
            handledScene = SceneManager.GetActiveScene().handle;
            stingAt = Time.unscaledTime + 0.35f; // only the first time: coming back is not an arrival
            ChangeBeds(sceneName);
        }

        private void HandleChapterRevisited(string sceneName)
        {
            ChangeBeds(sceneName);
            ResumeMachines();
        }

        private void ChangeBeds(string sceneName)
        {
            SceneStartTime = Time.unscaledTime;
            Context = sceneName;
            nextScan = 0f;
            wantCalm = Track(sceneName, "Calm");
            wantTension = Track(sceneName, "Tension");
            wantAmbience = Track(sceneName, "Ambience");
            foreach (MusicTrack? t in new[] { wantCalm, wantTension, wantAmbience })
                if (t.HasValue)
                    RequestMusic(t.Value);
            // Someone who turns round in the doorway gets the bed back that has only begun to fade.
            musicFadeTarget = playingCalm != wantCalm ? 0f : 1f;
            musicFadeRate = 0.7f;
            ambienceFadeTarget = playingAmbience != wantAmbience ? 0f : 1f;
            BindWorld(SceneManager.GetSceneByName(sceneName));
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || !scene.IsValid() || scene.handle == handledScene) return;
            handledScene = scene.handle;
            StopEffects(false);
            SceneStartTime = Time.unscaledTime;
            Context = scene.name;
            npcs.Clear();
            NpcAudio.ResetShared();
            nextScan = 0f;
            BindListener();
            tensionWeight = tensionTarget = 0f;
            duck = 1f;
            voiceDuck = 1f;
            stingAt = -1f;
            musicFadeTarget = 1f;
            musicFadeRate = 0.8f;
            ambienceFadeTarget = 1f;

            MusicTrack? newCalm, newTension, newAmbience;
            if (scene.name == SceneFlow.MainMenuScene)
            {
                newCalm = MusicTrack.Menu;
                newTension = null;
                newAmbience = MusicTrack.MenuAmbience;
            }
            else
            {
                newCalm = Track(scene.name, "Calm");
                newTension = Track(scene.name, "Tension");
                newAmbience = Track(scene.name, "Ambience");
                if (newCalm.HasValue)
                    stingAt = Time.unscaledTime + 0.35f;
            }
            ReleaseUnused(newCalm, newTension, newAmbience);
            // A restart keeps the chapter's loops running; a new context crossfades from silence.
            if (newCalm != wantCalm)
            {
                musicFade = 0f;
                playingCalm = null;
            }
            if (newAmbience != wantAmbience)
            {
                ambienceFade = 0f;
                playingAmbience = null;
            }
            wantCalm = newCalm;
            wantTension = newTension;
            wantAmbience = newAmbience;
            foreach (MusicTrack? t in new[] { wantCalm, wantTension, wantAmbience })
                if (t.HasValue)
                    RequestMusic(t.Value);
            if (scene.name != SceneFlow.MainMenuScene && newCalm.HasValue)
            {
                RequestMusic(MusicTrack.Victory);
                RequestMusic(MusicTrack.Defeat);
            }
            if (!wantCalm.HasValue)
            {
                calm.Stop();
                tension.Stop();
            }
            if (!wantAmbience.HasValue)
                ambience.Stop();
            sting.Stop();

            BindWorld(scene);
        }

        private readonly HashSet<int> boundScenes = new();

        private void BindWorld(Scene scene)
        {
            GameSession found = FindFirstObjectByType<GameSession>();
            if (found != session)
            {
                session = found;
                if (session)
                    session.StateChanged += HandleSessionState;
            }
            spawners = FindObjectsByType<EnemyWaveSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            GameObject player = GameObject.FindWithTag("Player");
            if (player && !player.GetComponent<PlayerAudio>())
                player.AddComponent<PlayerAudio>();
            // A chapter that was left stays in memory: its doors and switches are bound already.
            if (!boundScenes.Add(scene.handle))
                return;
            foreach (Door door in FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (door.gameObject.scene != scene) continue; // the previous chapter may still stand behind its door
                Door d = door;
                d.Opened += () => Play(SoundCue.DoorOpen, d.transform.position, null);
            }
            foreach (ObjectiveSwitch sw in FindObjectsByType<ObjectiveSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (sw.gameObject.scene != scene) continue;
                ObjectiveSwitch s = sw;
                s.Activated += () => HandleSwitch(s);
            }
        }

        private void ReleaseUnused(params MusicTrack?[] keep)
        {
            var drop = new List<MusicTrack>();
            foreach (MusicTrack t in musicClips.Keys)
                if (t is not (MusicTrack.Victory or MusicTrack.Defeat or MusicTrack.Menu or MusicTrack.MenuAmbience) &&
                    Array.IndexOf(keep, t) < 0)
                    drop.Add(t);
            foreach (MusicTrack t in drop)
            {
                AudioClip clip = musicClips[t];
                if (calm.clip == clip) calm.Stop();
                if (tension.clip == clip) tension.Stop();
                if (ambience.clip == clip) ambience.Stop();
                musicClips.Remove(t);
                if (!IsRecorded(t)) Destroy(clip); // a file belongs to the project
            }
        }

        private void HandleSwitch(ObjectiveSwitch sw)
        {
            string id = sw.EventId ?? string.Empty;
            Vector3 p = sw.transform.position;
            if (id.Contains("generator"))
            {
                Play(SoundCue.GeneratorStart, p, null);
                StartCoroutine(StartHum(sw.transform));
            }
            else if (id.Contains("radio"))
                Play(SoundCue.Radio, p, null);
            else
                Play(SoundCue.SwitchClunk, p, null);
        }

        private System.Collections.IEnumerator StartHum(Transform at)
        {
            float until = Time.unscaledTime + 2.6f;
            while (Time.unscaledTime < until)
                yield return null;
            if (at && session && !session.IsOver)
                Play(SoundCue.GeneratorHum, at.position, null);
        }

        // An alarm on the bus is mostly a hearing cue for the AI: the wave spawner repeats it for every arrival and while
        // the wave hunts the player. Only the device that raised it is a real horn, and it sounds once.
        private void HandleNoise(SoundEvent sound)
        {
            if (sound.Kind != SoundKind.Alarm || !session || !session.IsPlaying || !sound.Source ||
                !sound.Source.TryGetComponent(out ObjectiveSwitch device) || (device.EventId ?? string.Empty).Contains("radio"))
                return;
            Play(SoundCue.Alarm, sound.Position, null);
        }

        private static bool scoreRuns, worldRuns;
        private float scoreGap = 1f, worldGap = 1f;

        /// <summary>
        /// A cinematic brings music or a world of its own: the chapter's fades out for as long and comes back softly. The
        /// tension of a fight always stays audible.
        /// </summary>
        internal static void StepBack(bool music, bool world)
        {
            scoreRuns = music;
            worldRuns = world;
        }

        private void HandleSessionState(GameState previous, GameState next)
        {
            duck = next == GameState.Paused ? PauseDuck : 1f;
            if (next is GameState.Won or GameState.Lost)
            {
                StopEffects(true);
                musicFadeTarget = 0f;
                musicFadeRate = 1.2f;
                ambienceFadeTarget = 0.35f;
                PlaySting(next == GameState.Won ? MusicTrack.Victory : MusicTrack.Defeat);
            }
        }

        private void PlaySting(MusicTrack track)
        {
            LastSting = track;
            if (scoreRuns) return; // the music of the ending goes on over the last screen
            if (!musicClips.TryGetValue(track, out AudioClip clip)) return;
            sting.clip = clip;
            sting.volume = 0.75f;
            sting.Play();
        }

        private void HandleFadeRequested(float target, float seconds)
        {
            if (target < 0.5f) return;
            // Fading to black for a scene change: take the music and the world down with the picture.
            musicFadeTarget = 0f;
            musicFadeRate = 1f / Mathf.Max(0.1f, seconds);
            ambienceFadeTarget = 0f;
            Play(SoundCue.Transition);
        }

        private void BindListener()
        {
            AudioListener found = FindFirstObjectByType<AudioListener>();
            listener = found ? found.transform : null;
            if (!found) return;
            // The limiter must sit on the listener's object to process the final mix.
            if (!found.TryGetComponent(out MasterLimiter existing))
                existing = found.gameObject.AddComponent<MasterLimiter>();
            if (limiter == existing) return;
            if (limiter) FoldLimiter(limiter);
            limiter = existing;
            limiter.ResetStats();
        }

        /// <summary>Keeps a scene limiter's statistics for the run totals before it is replaced or destroyed.</summary>
        internal void FoldLimiter(MasterLimiter old)
        {
            if (!old) return;
            foldedPeak = Mathf.Max(foldedPeak, old.InputPeak);
            foldedReductions += old.Reductions;
            old.ResetStats();
            if (limiter == old) limiter = null;
        }

        internal void Register(NpcAudio npc)
        {
            if (!npcs.Contains(npc)) npcs.Add(npc);
        }

        internal void Unregister(NpcAudio npc) => npcs.Remove(npc);

        // ================================================================ per frame

        private void Update()
        {
            CollectGenerated();
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            if (!listener)
                BindListener();

            if (now >= nextScan)
            {
                nextScan = now + 0.25f;
                foreach (NpcBrain brain in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                    if (!brain.GetComponent<NpcAudio>())
                        brain.gameObject.AddComponent<NpcAudio>();
                CompanionController companion = CompanionController.Instance;
                if (companion && !companion.GetComponent<CompanionAudio>())
                    companion.gameObject.AddComponent<CompanionAudio>();
            }
            // Held until synthesis finishes, so a chapter opened straight from boot still gets its stinger.
            if (stingAt > 0f && now >= stingAt && SfxReady)
            {
                stingAt = -1f;
                Play(SoundCue.ChapterSting);
            }

            UpdateVoices(now);
            UpdateThreat(now, dt);
            UpdateMusic(dt);
            MeasureOutput();
        }

        private void UpdateVoices(float now)
        {
            bool occlusionTick = now >= nextOcclusion;
            if (occlusionTick) nextOcclusion = now + 0.15f;
            bool held = AudioListener.pause;
            foreach (Voice v in voices)
            {
                if (!v.Active) continue;
                // A voice paused with the listener is still owned; it resumes when the pause ends.
                if (!v.Source.isPlaying && !(held && !v.Source.ignoreListenerPause))
                {
                    Release(v);
                    continue;
                }
                if (!v.Spatial) continue;
                if (v.Follow) v.Source.transform.position = v.Follow.position + v.FollowOffset;
                if (occlusionTick && listener)
                {
                    float target = IsOccluded(v.Source.transform.position) ? 1f : 0f;
                    v.Occlusion = Mathf.MoveTowards(v.Occlusion, target, 0.5f);
                    v.Filter.cutoffFrequency = Mathf.Lerp(22000f, OccludedCutoff(v.Cue), v.Occlusion);
                    v.Filter.enabled = v.Occlusion > 0.01f;
                }
                v.Source.volume = VoiceVolume(v);
            }
            CountActive();
        }

        private void UpdateThreat(float now, float dt)
        {
            if (now >= nextThreat)
            {
                nextThreat = now + 0.25f;
                float threat = 0f;
                Vector3 centre = listener ? listener.position : Vector3.zero;
                foreach (NpcAudio npc in npcs)
                {
                    if (!npc || npc.IsDead) continue;
                    float dist = Vector3.Distance(centre, npc.transform.position);
                    NpcState state = npc.State;
                    if ((state is NpcState.Chase or NpcState.Attack) && dist < 35f) threat = 1f;
                    else if ((state is NpcState.Investigate or NpcState.Listen or NpcState.Search) && dist < 25f) threat = Mathf.Max(threat, 0.45f);
                }
                foreach (EnemyWaveSpawner spawner in spawners)
                    if (spawner && spawner.isActiveAndEnabled && spawner.HasStarted && !spawner.IsFinished)
                        threat = Mathf.Max(threat, 0.8f);
                tensionTarget = session && session.IsOver ? 0f : threat;
            }
            float rate = tensionTarget > tensionWeight ? 1.15f : 0.18f;
            tensionWeight = Mathf.MoveTowards(tensionWeight, tensionTarget, rate * dt);
            PeakTension = Mathf.Max(PeakTension, tensionWeight);
        }

        private void UpdateMusic(float dt)
        {
            StartLoops();
            musicFade = Mathf.MoveTowards(musicFade, musicFadeTarget, musicFadeRate * dt);
            ambienceFade = Mathf.MoveTowards(ambienceFade, ambienceFadeTarget, 0.6f * dt);
            gunDuck = Mathf.MoveTowards(gunDuck, 1f, 1.5f * dt);
            voiceDuck = Mathf.MoveTowards(voiceDuck, 1f, 0.8f * dt);
            // Speech with a recording: music and ambience step back. Subtitles alone change nothing.
            DialogueOutput.UpdateMix(dt);
            float level = MusicLevel * musicFade * duck * gunDuck * headroom * DialogueOutput.Lane.Music;
            scoreGap = Mathf.MoveTowards(scoreGap, scoreRuns ? 0f : 1f, (scoreRuns ? 2f : 0.25f) * dt);
            worldGap = Mathf.MoveTowards(worldGap, worldRuns ? 0f : 1f, (worldRuns ? 2f : 0.33f) * dt);
            calm.volume = level * scoreGap * Mathf.Lerp(1f, 0.17f, tensionWeight);
            tension.volume = wantTension.HasValue ? level * tensionWeight * TensionLevel * voiceDuck : 0f;
            ambience.volume = AmbienceLevel * worldGap * ambienceFade * Mathf.Lerp(1f, 0.75f, 1f - gunDuck) * headroom * DialogueOutput.Lane.Ambience;
        }

        private void StartLoops()
        {
            // Walking into a chapter: a bed is replaced only after the old one has faded out.
            if (musicFadeTarget <= 0f && musicFade <= 0f && playingCalm != wantCalm && !SceneFlow.IsTransitioning &&
                session && !session.IsOver)
            {
                calm.Stop();
                tension.Stop();
                musicFadeTarget = 1f;
                musicFadeRate = 0.8f;
            }
            if (ambienceFadeTarget <= 0f && ambienceFade <= 0f && playingAmbience != wantAmbience && !SceneFlow.IsTransitioning)
            {
                ambience.Stop();
                ambienceFadeTarget = 1f;
            }
            if (musicFadeTarget > 0f) StartMusic();
            if (ambienceFadeTarget > 0f) StartAmbience();
        }

        private void StartMusic()
        {
            if (wantCalm.HasValue && playingCalm != wantCalm && musicClips.TryGetValue(wantCalm.Value, out AudioClip calmClip))
            {
                AudioClip tensionClip = null;
                if (wantTension.HasValue && !musicClips.TryGetValue(wantTension.Value, out tensionClip))
                    return; // wait so both layers start sample-aligned
                double at = AudioSettings.dspTime + 0.1;
                calm.clip = calmClip;
                calm.PlayScheduled(at);
                if (tensionClip)
                {
                    tension.clip = tensionClip;
                    tension.PlayScheduled(at);
                }
                else
                    tension.Stop();
                playingCalm = wantCalm;
                ReleaseUnused(wantCalm, wantTension, wantAmbience, playingAmbience);
            }
        }

        private void StartAmbience()
        {
            if (wantAmbience.HasValue && playingAmbience != wantAmbience && musicClips.TryGetValue(wantAmbience.Value, out AudioClip bed))
            {
                ambience.clip = bed;
                ambience.Play();
                playingAmbience = wantAmbience;
            }
        }

        private void MeasureOutput()
        {
            if (Time.frameCount % 3 != 0) return;
            float peak = 0f;
            int clipped = 0;
            for (int ch = 0; ch < 2; ch++)
            {
                AudioListener.GetOutputData(outputBuffer, ch);
                foreach (float s in outputBuffer)
                {
                    float a = Mathf.Abs(s);
                    if (a > peak) peak = a;
                    if (a >= 0.999f) clipped++;
                }
            }
            OutputBlocks++;
            OutputPeak = Mathf.Max(OutputPeak, peak);
            ClippedSamples += clipped;
            // Control-rate safety limiter: pull every voice down when the mix nears full scale, recover slowly.
            headroom = peak > 0.92f ? Mathf.Max(0.6f, headroom * 0.85f) : Mathf.MoveTowards(headroom, 1f, 0.01f);
        }
    }
}
