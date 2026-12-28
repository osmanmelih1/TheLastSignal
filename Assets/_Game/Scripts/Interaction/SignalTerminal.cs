using System;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// The radio that sends the last signal. Hold E is routed by Interactor. Only this local panel reads the tuning keys;
    /// while it is open the player stands still and wheel, weapons and other interactions are off.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class SignalTerminal : MonoBehaviour, IInteractable
    {
        [SerializeField] private SignalSettings tuning = new();
        [SerializeField] private SignalText text = new();
        [SerializeField, Min(0.5f)] private float reach = 3f;
        [Tooltip("Optional dedicated source. Do not share with the rotor or ambient audio.")]
        [SerializeField] private AudioSource receiver = null;
        [SerializeField] private AudioClip replyClip = null;
        [Header("Where the player learns the channel")]
        [Tooltip("Signs around the radio. Their text is written from the emergency channel above, so they can never disagree with it.")]
        [SerializeField] private ChannelSign[] signs = Array.Empty<ChannelSign>();
        [SerializeField, Min(1f)] private float readDistance = 13f;
        [Tooltip("Largest angle between the view and a sign that still counts as looking at it.")]
        [SerializeField, Range(5f, 45f)] private float readAngle = 24f;
        [SerializeField, Min(0f)] private float readSeconds = 0.5f;
        [Tooltip("Shown under the objective once a sign was read. {0} is replaced by the channel.")]
        [SerializeField] private string clueNote = "Emergency channel: {0}";
        [Header("On accepted transmission")]
        [SerializeField, Min(0f)] private float alarmRadius = 40f;
        [SerializeField] private Renderer indicator = null;
        [SerializeField] private Color linkedColor = new(0.2f, 0.9f, 0.3f);

        [Serializable]
        private struct ChannelSign
        {
            public Text label;
            [Tooltip("{0} is replaced by the channel."), TextArea] public string format;
        }

        private readonly RaycastHit[] sight = new RaycastHit[8];
        private float readFor;
        /// <summary>True once the player has had a sign with the channel in clear view.</summary>
        public bool ChannelKnown { get; private set; }

        private ObjectiveSystem objectives;
        private GameSession session;
        private Inventory operatorBag;
        private PlayerActions actions;
        private PlayerMotor motor;
        private PlayerCamera look;
        private BoxCollider surface;
        private SignalTuning attempt;
        private SignalPanel panel;
        private SessionHud hud;
        private AudioSource playingReply;
        private bool expired;
        private int openedFrame, lastDirection;
        private float repeatDelay;

        public bool IsOpen => attempt != null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>The running attempt, for automated runs. Null while the panel is closed.</summary>
        internal SignalTuning Attempt => attempt;
        internal bool PanelVisible => panel != null && panel.Visible;
        internal string PanelHint => panel != null ? panel.Hint : "";
        internal int Emergency => tuning.emergency;
        internal string ChannelLabel => tuning.EmergencyLabel;
        internal float AttemptSeconds => tuning.taskSeconds;
        internal int SignCount => signs.Length;
        internal Text Sign(int index) => signs[index].label;
#endif
        internal bool ReplyComplete => attempt?.Phase == SignalPhase.Complete;
        private bool Available => isActiveAndEnabled && objectives && objectives.CanTransmit(this) &&
            surface && surface.enabled && surface.isTrigger && operatorBag && actions && motor && look &&
            motor.isActiveAndEnabled && look.isActiveAndEnabled &&
            (operatorBag.transform.position - transform.position).sqrMagnitude <= reach * reach;
        public string Prompt => !IsOpen && Available && actions.isActiveAndEnabled && session.IsPlaying
            ? (expired ? text.retry : text.prompt) : string.Empty;

        private void Awake()
        {
            foreach (ChannelSign sign in signs)
                if (sign.label && !string.IsNullOrEmpty(sign.format))
                    sign.label.text = string.Format(sign.format, tuning.EmergencyLabel);
        }

        // Walking up to the radio already brings the sign into view. What the player could read there is kept for them.
        private void ReadSigns()
        {
            Camera view = Camera.main;
            bool reading = false;
            foreach (ChannelSign sign in signs)
                reading |= view && sign.label && sign.label.isActiveAndEnabled && CanRead(view.transform, sign.label.transform);
            readFor = reading ? readFor + Time.deltaTime : 0f;
            if (readFor < readSeconds || !reading) return;
            ChannelKnown = true;
            objectives.SetNote(string.Format(clueNote, tuning.EmergencyLabel));
        }

        private bool CanRead(Transform view, Transform sign)
        {
            Vector3 way = sign.position - view.position;
            float distance = way.magnitude;
            if (distance > readDistance || distance < 0.1f || Vector3.Angle(view.forward, way) > readAngle ||
                Vector3.Dot(sign.forward, way) < 0.35f * distance) return false;
            int count = Physics.RaycastNonAlloc(view.position, way / distance, sight, distance - 0.12f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!sight[i].transform.IsChildOf(operatorBag.transform)) return false;
            return true;
        }

        internal bool Bind(ObjectiveSystem owner, GameSession chapter, Inventory player)
        {
            if (IsOpen || !isActiveAndEnabled || tuning == null || text == null || !tuning.Valid || !chapter.PlayerHealth ||
                player.gameObject != chapter.PlayerHealth.gameObject ||
                !TryGetComponent(out surface) || !surface.enabled || !surface.isTrigger ||
                !player.TryGetComponent(out actions) || !player.TryGetComponent(out motor) ||
                !player.TryGetComponent(out look)) return false;
            objectives = owner;
            session = chapter;
            operatorBag = player;
            return true;
        }

        public bool TryInteract(Inventory inventory)
        {
            if (IsOpen || !inventory || inventory != operatorBag || !Available || !tuning.Valid ||
                !session.IsPlaying || Time.timeScale <= 0f || !actions.isActiveAndEnabled) return false;

            panel ??= new SignalPanel(text);
            attempt = new SignalTuning(tuning);
            expired = false;
            openedFrame = Time.frameCount;
            lastDirection = 0;
            session.StateChanged += OnStateChanged;
            actions.enabled = false;
            LockView();
            // The receiver fills the screen and repeats what to do, so the objective must not show half behind it.
            hud = FindFirstObjectByType<SessionHud>();
            if (hud) hud.SetCinematic(true);
            ShowPanel();
            return true;
        }

        private void ShowPanel()
        {
            panel.Show(attempt, ChannelKnown ? tuning.EmergencyLabel : null, tuning.taskSeconds, Clarity);
            Listen();
        }

        // Half a megahertz around the channel the hiss gives way to its carrier. The sign is still the only thing that names it.
        private float Clarity
        {
            get
            {
                if (attempt.Phase != SignalPhase.Frequency) return 1f;
                float near = Mathf.Clamp01(1f - Mathf.Abs(attempt.Frequency - tuning.emergency) / 6f);
                return near * near;
            }
        }

        // What comes out of the speaker while the player tunes. Only sound: nothing here answers for the player.
        private void Listen()
        {
            AudioDirector audio = AudioDirector.Instance;
            if (!audio) return;
            foreach (SoundCue loop in new[] { SoundCue.RadioStatic, SoundCue.RadioCarrier })
                if (audio.InstancesOf(loop) == 0) audio.Play(loop, 0f);
            float hiss = attempt.Phase switch
            {
                SignalPhase.Frequency => Mathf.Lerp(1f, 0.22f, Clarity),
                SignalPhase.Align => attempt.Aligned ? 0.12f : 0.3f,
                SignalPhase.Confirm => 0.08f,
                _ => 0.14f
            };
            // Two waves that do not lie on each other beat against each other: the closer, the slower.
            float beat = attempt.Aligned ? 1f : 0.5f + 0.5f * Mathf.Sin(Time.time * (3f + Mathf.Abs(attempt.Offset) * 0.16f));
            float tone = attempt.Phase switch
            {
                SignalPhase.Frequency => 0.75f * Clarity,
                SignalPhase.Align => 0.25f + 0.6f * beat,
                SignalPhase.Confirm => 0.45f,
                _ => 0f
            };
            audio.SetCueVolume(SoundCue.RadioStatic, hiss);
            audio.SetCueVolume(SoundCue.RadioCarrier, tone);
        }

        private static void Hush()
        {
            if (!AudioDirector.Instance) return;
            AudioDirector.Instance.StopCue(SoundCue.RadioStatic);
            AudioDirector.Instance.StopCue(SoundCue.RadioCarrier);
        }

        private void LockView()
        {
            motor.SetInputEnabled(false);
            look.SetHold(ViewHold.Captured);
        }

        private void OnStateChanged(GameState previous, GameState next)
        {
            if (!Available) { Close(); return; }
            if (next == GameState.Paused)
            {
                panel.Hide();
                Hush();
            }
            else if (next == GameState.Playing)
            {
                // GameSession has given the motor its input back before raising this event.
                LockView();
                openedFrame = Time.frameCount;
                ShowPanel();
            }
            else Close();
        }

        public bool Cancel()
        {
            if (!IsOpen || attempt.Phase is SignalPhase.Reply or SignalPhase.Complete) return false;
            Close();
            return true;
        }

        private void Update()
        {
            if (!IsOpen)
            {
                if (!ChannelKnown && objectives && session.IsPlaying && objectives.CanTransmit(this)) ReadSigns();
                return;
            }
            if (!Available || actions.enabled) { Close(); return; }
            if (!session.IsPlaying || Time.timeScale <= 0f || Time.frameCount == openedFrame) return;

            Keyboard keys = Keyboard.current;
            if (keys?.backspaceKey.wasPressedThisFrame == true && Cancel()) return;
            var before = attempt.Phase;
            attempt.Tick(Time.deltaTime);
            if (attempt.Phase == SignalPhase.Expired)
            {
                expired = true;
                Close();
                return;
            }
            if (ReplyComplete)
            {
                try
                {
                    // The alarm sounds before the wave exists, so arrivals follow the cue of the wave and not this one.
                    if (objectives.CanTransmit(this)) SignalLinked();
                    objectives.AcceptReply(this);
                }
                finally { Close(); }
                return;
            }

            // A new press after lock is required. Holding Enter cannot send the signal.
            if (keys != null && before == attempt.Phase && before != SignalPhase.Reply)
            {
                ReadDial(keys);
                if (keys.enterKey.wasPressedThisFrame)
                {
                    attempt.Confirm();
                    lastDirection = 0;
                    if (attempt.Phase == SignalPhase.Reply) PlayReply();
                    else if (attempt.WrongChannel) AudioDirector.Instance?.Play(SoundCue.RadioDial, 1f, 0.55f);
                }
            }
            if (before != attempt.Phase && attempt.Phase is SignalPhase.Align or SignalPhase.Confirm)
                AudioDirector.Instance?.Play(SoundCue.RadioLock, 1f, attempt.Phase == SignalPhase.Align ? 0.85f : 1f);
            ShowPanel();
        }

        private void SignalLinked()
        {
            if (alarmRadius > 0f)
                SoundBus.Publish(transform.position, alarmRadius, SoundKind.Alarm, gameObject);
            if (!indicator) return;
            var block = new MaterialPropertyBlock();
            indicator.GetPropertyBlock(block);
            block.SetColor("_BaseColor", linkedColor);
            indicator.SetPropertyBlock(block);
        }

        private void ReadDial(Keyboard keys)
        {
            int direction = (keys.rightArrowKey.isPressed || keys.rightArrowKey.wasPressedThisFrame ? 1 : 0) -
                (keys.leftArrowKey.isPressed || keys.leftArrowKey.wasPressedThisFrame ? 1 : 0);
            bool fresh = direction != lastDirection ||
                keys.leftArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame;
            lastDirection = direction;
            repeatDelay -= Time.deltaTime;
            if (direction == 0 || (!fresh && repeatDelay > 0f)) return;
            int was = attempt.Frequency + attempt.Offset;
            attempt.Adjust(direction);
            if (attempt.Frequency + attempt.Offset != was) AudioDirector.Instance?.Play(SoundCue.RadioDial);
            repeatDelay = fresh ? 0.38f : 0.12f;
        }

        private void PlayReply()
        {
            if (receiver && receiver.isActiveAndEnabled && replyClip)
            {
                playingReply = receiver;
                playingReply.ignoreListenerPause = false;
                playingReply.PlayOneShot(replyClip);
            }
            else if (AudioDirector.Instance)
                AudioDirector.Instance.Play(SoundCue.Radio, transform.position, null);
        }

        private void Close()
        {
            if (!IsOpen) return;
            attempt = null;
            Hush();
            if (session) session.StateChanged -= OnStateChanged;
            panel.Hide();
            if (hud) hud.SetCinematic(false);
            if (playingReply) playingReply.Stop();
            playingReply = null;
            bool playing = session && session.IsPlaying && !session.IsRestarting && !SceneFlow.IsTransitioning;
            if (look) look.SetHold(ViewHold.None);
            if (motor) motor.SetInputEnabled(playing);
            if (actions) actions.enabled = true;
        }

        private void OnDisable() => Close();
        private void OnDestroy() => panel?.Dispose();
    }
}
