using System;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// Cable panel in front of an <see cref="ObjectiveSwitch"/>: four loose phases have to be put on their terminals before
    /// the switch works. This component holds the rules and the player's control; the interface draws it (see
    /// <see cref="PanelOpened"/>). The world goes on while the panel is open. Escape, a hit, death, pause, the end of the
    /// game and a disabled chapter close it and give the control back. Cables that are connected stay connected, so the
    /// player continues where they stopped. The switch itself is activated once, after the last cable.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ObjectiveSwitch))]
    public sealed class WirePuzzle : MonoBehaviour
    {
        public const int WireCount = 4;

        [SerializeField] private string prompt = "Open cable panel";
        [Tooltip("Seconds the finished panel stays on screen before the machine starts.")]
        [SerializeField, Min(0f)] private float finishDelay = 0.7f;

        private readonly int[] wireAtSocket = new int[WireCount];
        private readonly bool[] connected = new bool[WireCount];
        private ObjectiveSwitch device;
        private Inventory player;
        private PlayerMotor motor;
        private PlayerCamera view;
        private Health health;
        private GameSession session;
        private float finishAt;
        private bool shuffled;
        private static WirePuzzle open;
        private static int closedFrame = -1;

        /// <summary>The interface shows the panel of this puzzle until <see cref="Closed"/>.</summary>
        public static event Action<WirePuzzle> PanelOpened;
        /// <summary>True while a panel owns the Escape key, including the frame in which Escape closed it.</summary>
        public static bool HoldsEscape => open || closedFrame == Time.frameCount;

        public bool IsOpen => open == this;
        /// <summary>All cables are on their terminals. The switch behind it works from now on.</summary>
        public bool IsSolved => ConnectedCount == WireCount;
        public int ConnectedCount { get; private set; }
        public string Prompt => IsOpen ? string.Empty : prompt;
        /// <summary>Wire and the terminal it went to.</summary>
        public event Action<int, int> Connected;
        /// <summary>Wire and the wrong terminal.</summary>
        public event Action<int, int> Rejected;
        public event Action Closed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            open = null;
            closedFrame = -1;
            PanelOpened = null;
        }

        private void Awake() => device = GetComponent<ObjectiveSwitch>();

        public bool IsConnected(int wire) => connected[wire];
        /// <summary>Which wire belongs on this terminal, counted from the top.</summary>
        public int WireAt(int socket) => wireAtSocket[socket];
        public int SocketOf(int wire) => Array.IndexOf(wireAtSocket, wire);

        public bool TryOpen(Inventory user)
        {
            if (open || IsSolved || !isActiveAndEnabled || !user || SceneFlow.IsTransitioning)
                return false;
            player = user;
            motor = user.GetComponent<PlayerMotor>();
            view = user.GetComponent<PlayerCamera>();
            health = user.GetComponent<Health>();
            session = FindFirstObjectByType<GameSession>();
            if (!motor || !view || !health || health.IsDead || (session && !session.IsPlaying))
                return false;

            if (!shuffled) Shuffle();
            open = this;
            motor.SetInputEnabled(false);
            view.SetHold(ViewHold.Pointer);
            health.OnChanged += HandleHealth;
            if (session) session.StateChanged += HandleState;
            PanelOpened?.Invoke(this);
            return true;
        }

        /// <summary>Puts a wire on a terminal. A wrong or used terminal refuses it and changes nothing.</summary>
        public bool Connect(int wire, int socket)
        {
            if (!IsOpen || IsSolved || wire < 0 || wire >= WireCount || socket < 0 || socket >= WireCount || connected[wire])
                return false;
            if (wireAtSocket[socket] != wire)
            {
                AudioDirector.Instance?.Play(SoundCue.WireReject);
                Rejected?.Invoke(wire, socket);
                return false;
            }
            connected[wire] = true;
            ConnectedCount++;
            finishAt = Time.time + finishDelay;
            AudioDirector.Instance?.Play(SoundCue.WireConnect, 1f, 0.94f + 0.06f * ConnectedCount);
            if (IsSolved) AudioDirector.Instance?.Play(SoundCue.PhasesLive);
            Connected?.Invoke(wire, socket);
            return true;
        }

        /// <summary>Steps away from the panel. Connected cables stay.</summary>
        public void Cancel()
        {
            if (!IsOpen) return;
            open = null;
            closedFrame = Time.frameCount;
            if (health) health.OnChanged -= HandleHealth;
            if (session) session.StateChanged -= HandleState;
            if (view) view.SetHold(ViewHold.None);
            // A pause or an end screen keeps the controls off; the session returns them itself.
            if (motor) motor.SetInputEnabled(!session || session.IsPlaying);
            Closed?.Invoke();
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (SceneFlow.IsTransitioning || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                Cancel();
                return;
            }
            if (!IsSolved || Time.time < finishAt) return;
            Cancel();
            device.TryInteract(player);
        }

        private void OnDisable() => Cancel();

        private void HandleHealth(int now, int maximum)
        {
            if (now < health.Previous) Cancel();
        }

        private void HandleState(GameState previous, GameState next) => Cancel();

        // Every cable crosses at least one other: no terminal lies straight across from its cable.
        private void Shuffle()
        {
            shuffled = true;
            var random = new System.Random();
            do
            {
                for (int i = 0; i < WireCount; i++) wireAtSocket[i] = i;
                for (int i = WireCount - 1; i > 0; i--)
                {
                    int other = random.Next(i + 1);
                    (wireAtSocket[i], wireAtSocket[other]) = (wireAtSocket[other], wireAtSocket[i]);
                }
            } while (Straight());

            bool Straight()
            {
                for (int i = 0; i < WireCount; i++)
                    if (wireAtSocket[i] == i) return true;
                return false;
            }
        }
    }
}
