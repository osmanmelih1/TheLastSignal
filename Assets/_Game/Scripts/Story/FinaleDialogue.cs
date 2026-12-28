using TheLastSignal.AI;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.Story
{
    /// <summary>
    /// The last words on the roof, while the helicopter comes in and lets the ladder down. It only reads the rescue: it can
    /// neither delay it nor finish it. Nobody talks in a fight, or when Morgan is not there.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(250), RequireComponent(typeof(RescueFinale))]
    public sealed class FinaleDialogue : MonoBehaviour
    {
        [SerializeField] private bool shortVersion = false;
        [SerializeField] private bool englishCaptions = false;
        [Tooltip("Optional English voice, in FN_01 to FN_04 order (FNS_01 and FNS_02 for the short version).")]
        [SerializeField] private AudioClip[] clips = null;
        [SerializeField, Min(1f)] private float talkingDistance = 9f;
        [SerializeField, Min(1f)] private float dangerDistance = 7f;

        private RescueFinale finale;
        private GameSession session;
        private FinalDialogueWindow window;
        private Text caption;
        private AudioSource voice;
        private string shown, speaker;
        private bool paused;

        private static FinaleDialogue running;
        internal string CurrentLineId => shown;
        /// <summary>Who speaks on the roof right now, or null.</summary>
        internal static string SpeakerNow => running && running.shown != null ? running.speaker : null;
        internal static string LineNow => running ? running.shown : null;
        internal Text Caption => caption;

        private void Awake()
        {
            running = this;
            finale = GetComponent<RescueFinale>();
        }

        private void LateUpdate()
        {
            if (finale.Phase == RescuePhase.Waiting && window == null) return;
            if (window == null)
            {
                window = new FinalDialogueWindow(shortVersion);
                session = FindFirstObjectByType<GameSession>();
            }
            bool still = !session || !session.IsPlaying || Time.timeScale <= 0f;
            if (still != paused)
            {
                paused = still;
                if (voice)
                {
                    if (paused) voice.Pause();
                    else voice.UnPause();
                }
            }
            StoryLine? line = window.Sample(finale.Phase, finale.Progress, still || Safe(), still);
            if (still && shown != null && session && !session.IsOver)
            {
                DialogueOutput.Show(caption, false);
                return;
            }
            if (line == null || (caption && !DialogueOutput.Lane.Owns(this)))
            {
                Release();
                return;
            }
            speaker = line.Value.Speaker;
            if (line.Value.Id != shown) Present(line.Value);
            if (caption) DialogueOutput.Show(caption, DialogueOutput.Subtitles.Enabled);
        }

        private bool Safe()
        {
            CompanionController morgan = CompanionController.Instance;
            if (!session || !session.PlayerHealth || !morgan || !morgan.IsPlaced) return false;
            Vector3 tony = session.PlayerHealth.transform.position;
            if ((morgan.transform.position - tony).sqrMagnitude > talkingDistance * talkingDistance) return false;
            foreach (NpcBrain npc in NpcBrain.Active)
                if (npc && !npc.IsDead && npc.State is NpcState.Chase or NpcState.Attack &&
                    (npc.transform.position - tony).sqrMagnitude < dangerDistance * dangerDistance) return false;
            return true;
        }

        private void Present(StoryLine line)
        {
            if (!caption)
            {
                SessionHud hud = FindFirstObjectByType<SessionHud>();
                if (!hud || !DialogueOutput.Begin(this, VoicePriority.Finale, Stop)) { window.Skip(); return; }
                caption = DialogueOutput.Caption(hud.transform, 42f);
            }
            int index = shown == null ? 0 : line.Id[^1] - '1';
            shown = line.Id;
            DialogueOutput.Write(caption, line.Speaker, englishCaptions || DialogueOutput.Subtitles.English ? line.English : line.Turkish);
            AudioClip clip = clips != null && index < clips.Length ? clips[index] : null;
            if (clip && !voice) voice = caption.gameObject.AddComponent<AudioSource>();
            DialogueOutput.Play(this, voice, clip, line.Seconds);
        }

        private void Stop()
        {
            window?.Skip();
            Release();
        }

        private void Release()
        {
            DialogueOutput.End(this);
            DialogueOutput.Remove(caption);
            caption = null;
            voice = null;
            shown = null;
        }

        private void OnDisable() => Stop();
    }
}
