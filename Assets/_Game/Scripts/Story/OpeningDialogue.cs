using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.Story
{
    /// <summary>
    /// Tony and Morgan talk while the player already walks through the forest. It takes no control, holds up no objective and
    /// starts only when the first chapter starts from its beginning. Damage, death or leaving the quiet steps ends it.
    /// One component, on the GameSystems of ForgottenCity. The recordings are optional.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(250)]
    public sealed class OpeningDialogue : MonoBehaviour
    {
        private const string SkipBinding = "<Keyboard>/x", SkipHint = "X  skip";
        // The first frame after a load can last seconds. Neither the wait nor a line may be lost in it.
        private const float LongestFrame = 0.1f;

        [SerializeField] private SessionHud hud = null;
        [SerializeField] private bool shortVersion = false;
        [SerializeField] private bool englishCaptions = false;
        [Tooltip("Optional English voice, in OP_01 to OP_14 order. Leave missing slots empty.")]
        [SerializeField] private AudioClip[] mainClips = null;
        [Tooltip("Optional English voice, in OPS_01 to OPS_08 order.")]
        [SerializeField] private AudioClip[] shortClips = null;

        private GameSession session;
        private ObjectiveSystem objectives;
        private Health health;
        private EquipmentSelector wheel;
        private OpeningPlayback playback;
        private AudioClip[] clips;
        private InputAction skip;
        private Text caption;
        private AudioSource voice;
        private bool suspended;
        private float wait;

        /// <summary>Null while nobody speaks. For a companion model that wants to move its lips or hands.</summary>
        public string CurrentLineId => playback != null && !suspended ? playback.Current.Id : null;
        public string CurrentSpeaker => playback != null && !suspended ? playback.Current.Speaker : null;
        private static OpeningDialogue running;
        /// <summary>Who speaks in the opening right now, or null.</summary>
        internal static string SpeakerNow => running ? running.CurrentSpeaker : null;
        internal static string LineNow => running ? running.CurrentLineId : null;
        internal bool IsRunning => playback is { Running: true };
        internal Text Caption => caption;

        private void Start()
        {
            running = this;
            session = GetComponent<GameSession>();
            objectives = GetComponent<ObjectiveSystem>();
            if (session) health = session.PlayerHealth;
            if (health)
            {
                wheel = health.GetComponent<EquipmentSelector>();
                health.OnChanged += HealthChanged;
            }
            playback = new OpeningPlayback(shortVersion);
            clips = shortVersion ? shortClips : mainClips;
            skip = new InputAction("Skip dialogue", InputActionType.Button, SkipBinding);
            skip.Enable();
        }

        private bool Valid => isActiveAndEnabled && session && session.isActiveAndEnabled &&
            !session.IsOver && !session.IsRestarting && health && !health.IsDead &&
            hud && hud.isActiveAndEnabled && hud.gameObject.scene == gameObject.scene &&
            objectives && objectives.isActiveAndEnabled && gameObject.scene.name == SceneFlow.FirstChapter &&
            !ChapterStreamer.IsStreaming && ChapterStreamer.Frontier == SceneFlow.FirstChapter &&
            ChapterStreamer.Current == SceneFlow.FirstChapter;

        private bool Paused => !session.IsPlaying || Time.timeScale <= 0f || (wheel && wheel.IsOpen);

        private void LateUpdate()
        {
            if (playback == null || playback.Closed) return;
            if (!Valid || (!playback.Fresh && SceneFlow.IsTransitioning) ||
                (playback.Running && (!caption || !DialogueOutput.Lane.Owns(this))))
            {
                Interrupt();
                return;
            }

            float delta = Mathf.Min(Time.unscaledDeltaTime, LongestFrame);
            string step = objectives.Current?.Id;
            if (playback.Fresh)
            {
                if (Paused) return;
                wait += delta;
                if (wait > 5f) { Interrupt(); return; }
                if (SceneFlow.IsTransitioning || ScreenFader.Alpha > 0f || step == null) return;
                if (!Begin(step, false)) Interrupt();
                return;
            }
            if (!OpeningPlayback.InWindow(step)) { Interrupt(); return; }
            if (!playback.Running) return;

            bool paused = Paused;
            if (paused != suspended)
            {
                suspended = paused;
                if (voice)
                {
                    if (paused) voice.Pause();
                    else voice.UnPause();
                }
            }
            if (!paused && skip.WasPerformedThisFrame()) { Skip(); return; }
            int previous = playback.Index;
            playback.Tick(delta, paused);
            if (!playback.Running) { Release(); return; }
            if (playback.Index != previous) Present();
            else UpdateVisibility();
        }

        /// <summary>From the first line again, only while the quiet steps last and after the talk has ended or was skipped.</summary>
        public bool TryReplay() => playback != null && Valid && !Paused && !SceneFlow.IsTransitioning &&
            ScreenFader.Alpha <= 0f && Begin(objectives.Current?.Id, true);

        private bool Begin(string step, bool replay)
        {
            if (!playback.Start(step, replay)) return false;
            if (!DialogueOutput.Begin(this, VoicePriority.Opening, Interrupt))
            {
                playback.Skip();
                return false;
            }
            suspended = false;
            caption = DialogueOutput.Caption(hud.transform, 42f, SkipHint);
            Present();
            return true;
        }

        private void Present()
        {
            StoryLine line = playback.Current;
            DialogueOutput.Write(caption, line.Speaker, englishCaptions || DialogueOutput.Subtitles.English ? line.English : line.Turkish);
            UpdateVisibility();
            AudioClip clip = clips != null && playback.Index < clips.Length ? clips[playback.Index] : null;
            if (clip && !voice) voice = caption.gameObject.AddComponent<AudioSource>();
            playback.UseClip(DialogueOutput.Play(this, voice, clip));
        }

        private void UpdateVisibility() =>
            DialogueOutput.Show(caption, DialoguePolicy.Show(DialogueOutput.Subtitles.Enabled, suspended, caption.text));

        private void HealthChanged(int value, int maximum)
        {
            if (health && value < health.Previous) Interrupt();
        }

        public void Skip()
        {
            if (playback == null || !playback.Running || !Valid || Paused) return;
            playback.Skip();
            Release();
        }

        /// <summary>Ends the talk for this attempt.</summary>
        public void Interrupt()
        {
            playback?.Close();
            if (health) health.OnChanged -= HealthChanged;
            Release();
        }

        private void Release()
        {
            DialogueOutput.End(this);
            DialogueOutput.Remove(caption);
            caption = null;
            voice = null;
        }

        private void OnDisable() => Interrupt();

        private void OnDestroy() => skip?.Dispose();
    }
}
