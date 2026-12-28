using System;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    [Serializable]
    internal sealed class SignalText
    {
        public string prompt = "Use rooftop radio";
        public string retry = "Link timed out. Retry radio";
        public string title = "LAST SIGNAL     /     ROOFTOP RELAY";
        public string dial = "01    FREQUENCY";
        public string align = "02    ANTENNA";
        public string send = "03    TRANSMIT";
        public string received = "04    RESCUE   /   RX";
        public string reference = "REFERENCE";
        public string antenna = "ANTENNA";
        [Tooltip("Before the player has read the sign. {0} is replaced by the seconds of one attempt.")]
        public string frequencyHint = "The emergency channel is on the yellow board beside this radio. Step back [ BACKSPACE ] and read it. " +
            "The {0} seconds start with your first turn of the dial.";
        [Tooltip("After the player has read the sign. {0} is replaced by the channel.")]
        public string noted = "Noted from the yellow board:  emergency channel {0}. Dial it, then press Enter.";
        [Tooltip("Answers to a wrong channel. {0} is replaced by the dialled one.")]
        public string tooLow = "Only static on {0}. The emergency channel is higher on the dial.";
        public string tooHigh = "Only static on {0}. The emergency channel is lower on the dial.";
        public string alignHint = "Shift the amber wave over the green wave. Hold steady to lock.";
        public string confirmHint = "Antenna locked. Send the rooftop distress signal?";
        public string reply = "Rescue One to rooftop. Signal received. Hold the roof. We're inbound.";
        public string dialKeys = "[ LEFT / RIGHT ]   Tune       [ ENTER ]   Check";
        public string phaseKeys = "[ LEFT / RIGHT ]   Shift phase";
        public string sendKey = "[ ENTER ]   Send signal";
        public string exitKeys = "[ BACKSPACE ]   Leave       [ ESC ]   Pause";
        public string pauseKey = "[ ESC ]   Pause";
    }

    /// <summary>Lazy scene-local overlay. No imported graphics or changes to the chapter HUD.</summary>
    internal sealed class SignalPanel : IDisposable
    {
        private static readonly Color Mint = new(0.38f, 0.95f, 0.81f);
        private static readonly Color Steel = new(0.12f, 0.18f, 0.19f);
        private readonly SignalText copy;
        private readonly GameObject root;
        private readonly RectTransform panel, bar;
        private readonly Text status, clock, frequency, phase, hint, keys, exit;
        private readonly SignalScope scope;
        // Beside the screen: what a hand turns and an eye checks on such a set. They follow the state and decide nothing.
        private RectTransform knob, meter;
        private Image lockLamp, lockGlow;
        private float needle, turned;
        private int lastSecond = -1, lastFrequency = -1, lastOffset = int.MinValue, lastWording, refused;

        public SignalPanel(SignalText copy)
        {
            this.copy = copy;
            root = new GameObject("Signal / receiver", typeof(RectTransform));
            UiTheme.SetupCanvas(root, 250);
            root.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            UiTheme.Fill("Shade", root.transform, new Color(0.008f, 0.016f, 0.019f, 0.96f));
            Housing(root.transform);
            panel = UiTheme.Rect("Chassis", root.transform);
            UiTheme.Place(panel, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, new(1400, 844));
            PanelArt.Metal("Face", panel, Vector2.zero, new(1400, 844), new Color(0.125f, 0.165f, 0.16f), 0.2f);
            PanelArt.Grime(panel, Vector2.zero, new(1400, 844), 0.8f);
            PanelArt.Frame("Face edge", panel, Vector2.zero, new(1410, 854), 6f, new Color(0.2f, 0.235f, 0.225f), true);
            Block("Rail", 0, 0, 1400, 6, UiTheme.Accent);
            PanelArt.Metal("Header", panel, new(0, 374), new(1400, 84), new Color(0.2f, 0.25f, 0.245f), 0.55f);
            Label("Station", 48, 14, 980, 68, 26, UiTheme.Text).text = copy.title;
            clock = Label("Countdown", 1020, 14, 332, 68, 32, UiTheme.Accent, true);
            status = Label("Step", 48, 106, 510, 96, 36, UiTheme.Accent);
            frequency = Label("Dial", 580, 106, 520, 96, 56, Mint, true);
            phase = Label("Phase", 1120, 106, 232, 96, 36, UiTheme.Text, true);
            Block("Glass", 48, 208, 1304, 312, new Color(0.012f, 0.036f, 0.034f));
            PanelArt.Spot("Phosphor", panel, new(0, 58), new(1500, 420), new Color(0.12f, 0.42f, 0.34f, 0.16f), PanelArt.Glow);
            var plot = UiTheme.Rect("Oscilloscope", panel);
            Position(plot, 66, 224, 1268, 280);
            scope = plot.gameObject.AddComponent<SignalScope>();
            scope.raycastTarget = false;
            PanelArt.Glass(panel, new(0, 58), new(1304, 312));
            PanelArt.Frame("Tube", panel, new(0, 58), new(1336, 344), 16f, new Color(0.105f, 0.115f, 0.11f), false);
            Block("Carrier", 48, 549, 42, 4, Mint);
            Label("Reference", 108, 523, 400, 56, 21, Mint).text = copy.reference;
            for (int i = 0; i < 3; i++) Block("Dash", 524 + i * 17, 549, 11, 4, UiTheme.Accent);
            Label("Receiver", 588, 523, 700, 56, 21, UiTheme.Accent).text = copy.antenna;
            var track = Block("Lock", 48, 590, 1304, 8, Steel);
            bar = UiTheme.Fill("Charge", track, Mint).rectTransform;
            hint = Label("Message", 48, 610, 1304, 108, 32, UiTheme.Text);
            PanelArt.Metal("Keys", panel, new(0, -367), new(1400, 110), new Color(0.2f, 0.25f, 0.245f), 0.8f);
            keys = Label("Input", 48, 744, 702, 88, 24, UiTheme.Text);
            exit = Label("Session", 760, 744, 592, 88, 23, UiTheme.Text, true);
        }

        // The case around the working face: speaker on the left, dial, meter and lock lamp on the right.
        private void Housing(Transform parent)
        {
            var paint = new Color(0.27f, 0.32f, 0.29f);
            var bright = new Color(0.5f, 0.52f, 0.5f);
            PanelArt.Spot("Shadow", parent, new(8, -16), new(2060, 1120), new Color(0f, 0f, 0f, 0.8f), PanelArt.Glow);
            PanelArt.Metal("Case", parent, Vector2.zero, new(1820, 912), paint);
            PanelArt.Grime(parent, Vector2.zero, new(1820, 912), 0.95f);
            PanelArt.Frame("Case edge", parent, Vector2.zero, new(1832, 924), 10f, new Color(0.23f, 0.27f, 0.25f), true);
            foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 0, 1 })
                PanelArt.Bolt(parent, new(x * 882, y * 424), 24f, x * 31f + y * 57f, bright);

            PanelArt.Spot("Speaker", parent, new(-806, 60), new(168, 400), new Color(0.02f, 0.024f, 0.022f, 0.6f), PanelArt.Glow);
            for (int i = 0; i < 11; i++)
            {
                HudFactory.CreateImage("Slot", parent, Vector2.one * 0.5f, Vector2.one * 0.5f, new(-806, 200 - i * 28), new(116, 11), new Color(0.012f, 0.014f, 0.013f));
                HudFactory.CreateImage("Lip", parent, Vector2.one * 0.5f, Vector2.one * 0.5f, new(-806, 193 - i * 28), new(116, 2), new Color(0.44f, 0.5f, 0.46f));
            }

            Caption(parent, "SIGNAL", new(806, 336));
            Arc(parent, "Meter case", new Color(0.04f, 0.045f, 0.044f), 0f, 66f, -76f, 76f, new(806, 232));
            Arc(parent, "Meter paper", new Color(0.77f, 0.73f, 0.6f), 0f, 58f, -68f, 68f, new(806, 232));
            Arc(parent, "Meter scale", new Color(0.18f, 0.17f, 0.15f), 45f, 47f, -56f, 28f, new(806, 232));
            Arc(parent, "Meter good", new Color(0.24f, 0.5f, 0.3f), 43f, 50f, 28f, 56f, new(806, 232));
            meter = HudFactory.CreateImage("Meter needle", parent, Vector2.one * 0.5f, new Vector2(0.5f, 0f), new(806, 232), new(3, 49), new Color(0.62f, 0.14f, 0.1f)).rectTransform;
            PanelArt.Spot("Meter pin", parent, new(806, 232), new(16, 16), bright * 0.7f, PanelArt.Dome);

            Caption(parent, "TUNING", new(806, 150));
            for (int i = 0; i <= 10; i++)
            {
                float angle = (-135f + 27f * i) * Mathf.Deg2Rad;
                Image tick = HudFactory.CreateImage("Tick", parent, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(806, 52) + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 74f, new(3, i % 5 == 0 ? 14 : 8), new Color(0.8f, 0.8f, 0.7f, 0.8f));
                tick.rectTransform.localEulerAngles = new Vector3(0f, 0f, 135f - 27f * i);
            }
            PanelArt.Spot("Knob shadow", parent, new(812, 42), new(176, 176), new Color(0f, 0f, 0f, 0.8f), PanelArt.Glow);
            PanelArt.Spot("Knob skirt", parent, new(806, 52), new(124, 124), new Color(0.1f, 0.1f, 0.095f), PanelArt.Dome);
            PanelArt.Spot("Knob", parent, new(806, 52), new(92, 92), new Color(0.24f, 0.24f, 0.23f), PanelArt.Dome);
            knob = UiTheme.Rect("Knob mark", parent);
            UiTheme.Place(knob, Vector2.one * 0.5f, Vector2.one * 0.5f, new(806, 52), new(92, 92));
            HudFactory.CreateImage("Mark", knob, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new(0, -5), new(5, 26), new Color(0.92f, 0.88f, 0.76f));

            Caption(parent, "LOCK", new(806, -76));
            PanelArt.Spot("Lamp seat", parent, new(806, -122), new(50, 50), bright, PanelArt.Dome);
            lockLamp = PanelArt.Spot("Lamp", parent, new(806, -122), new(36, 36), Color.black, PanelArt.Dome);
            lockGlow = PanelArt.Spot("Lamp glow", parent, new(806, -122), new(130, 130), Color.clear, PanelArt.Glow);
        }

        private static void Caption(Transform parent, string words, Vector2 at)
        {
            Text label = UiTheme.Label(words, parent, words, 18, TextAnchor.MiddleCenter, new Color(0.8f, 0.8f, 0.7f), FontStyle.Bold);
            UiTheme.Place(label.rectTransform, Vector2.one * 0.5f, Vector2.one * 0.5f, at, new(170, 26));
        }

        private static void Arc(Transform parent, string name, Color color, float inner, float outer, float from, float to, Vector2 at)
        {
            RectTransform rect = UiTheme.Rect(name, parent);
            rect.anchoredPosition = at;
            var arc = rect.gameObject.AddComponent<RingSlice>();
            arc.color = color;
            arc.raycastTarget = false;
            arc.Shape(inner, outer, from, to);
        }

        // The needle and the knob move the way a hand and an old meter do: late and a little unsteady.
        private void Move(SignalTuning state, float clarity)
        {
            float step = Time.deltaTime;
            bool dial = state.Phase == SignalPhase.Frequency, held = !dial && state.Phase != SignalPhase.Align;
            float strength = dial ? 0.08f + 0.42f * clarity : held ? 0.9f : state.Aligned ? 0.86f : Mathf.Lerp(0.72f, 0.42f, Mathf.Abs(state.Offset) / 120f);
            strength += (Mathf.PerlinNoise(Time.time * 7f, 0.4f) - 0.5f) * (held ? 0.03f : 0.12f);
            needle = Mathf.Lerp(strength, needle, Mathf.Exp(-9f * step));
            meter.localEulerAngles = new Vector3(0f, 0f, 56f - 112f * Mathf.Clamp01(needle));
            float wanted = dial ? (state.Frequency - 1200) * 9f : state.Offset;
            turned = Mathf.Lerp(wanted, turned, Mathf.Exp(-16f * step));
            knob.localEulerAngles = new Vector3(0f, 0f, -turned);
            float shine = held ? 1f : state.Phase == SignalPhase.Align && state.Aligned ? 0.45f + 0.4f * Mathf.Sin(Time.time * 14f) : 0f;
            lockLamp.color = Color.Lerp(new Color(0.12f, 0.17f, 0.12f), new Color(0.5f, 1f, 0.6f), shine);
            lockGlow.color = new Color(0.36f, 1f, 0.5f, 0.55f * Mathf.Max(0f, shine));
        }

        private static void Position(RectTransform rect, float x, float y, float width, float height)
        {
            UiTheme.Place(rect, Vector2.up, Vector2.up, new(x, -y), new(width, height));
        }

        private RectTransform Block(string name, int x, int y, int w, int h, Color color)
        {
            var rect = UiTheme.Fill(name, panel, color).rectTransform;
            Position(rect, x, y, w, h);
            return rect;
        }

        private Text Label(string name, int x, int y, int w, int h, int size, Color color, bool right = false)
        {
            var label = UiTheme.Label(name, panel, "", size,
                right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, color, FontStyle.Bold);
            Position(label.rectTransform, x, y, w, h);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 18;
            label.resizeTextMaxSize = size;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        /// <param name="channel">What the player has read on the sign, or null.</param>
        /// <param name="clarity">0 far from a carrier, 1 on it.</param>
        public void Show(SignalTuning state, string channel, float attemptSeconds, float clarity)
        {
            Move(state, clarity);
            scope.SetNoise(1f - clarity);
            if (!root.activeSelf) root.SetActive(true);
            bool dial = state.Phase == SignalPhase.Frequency;
            bool align = state.Phase == SignalPhase.Align;
            bool reply = state.Phase == SignalPhase.Reply;
            int seconds = Mathf.CeilToInt(state.Remaining);
            if (seconds != lastSecond)
            {
                lastSecond = seconds;
                clock.text = $"{seconds / 60:00}:{seconds % 60:00}";
            }
            clock.color = state.Running ? UiTheme.Accent : UiTheme.Muted;
            if (lastFrequency != state.Frequency)
            {
                lastFrequency = state.Frequency;
                frequency.text = SignalSettings.Label(lastFrequency);
            }
            if (dial) { phase.text = "--"; lastOffset = int.MinValue; }
            else if (lastOffset != state.Offset)
            {
                lastOffset = state.Offset;
                phase.text = $"{lastOffset:+0;-0;0}°";
            }
            scope.SetTrace(state.Offset, !dial, !dial && state.Aligned);
            bar.anchorMax = new Vector2(state.LockProgress, 1);
            status.text = dial ? copy.dial : align ? copy.align : reply ? copy.received : copy.send;
            hint.color = state.WrongChannel ? UiTheme.Accent : reply ? Mint : UiTheme.Text;
            int wording = state.WrongChannel ? 1 : dial ? channel == null ? 2 : 3 : align ? 4 : reply ? 5 : 6;
            if (wording != lastWording || wording == 1 && refused != state.Frequency)
            {
                lastWording = wording;
                refused = state.Frequency;
                hint.text = wording switch
                {
                    1 => string.Format(state.TooLow ? copy.tooLow : copy.tooHigh, SignalSettings.Label(state.Frequency)),
                    2 => string.Format(copy.frequencyHint, Mathf.RoundToInt(attemptSeconds)),
                    3 => string.Format(copy.noted, channel),
                    4 => copy.alignHint,
                    5 => copy.reply,
                    _ => copy.confirmHint
                };
            }
            keys.text = dial ? copy.dialKeys : align ? copy.phaseKeys : reply ? "" : copy.sendKey;
            exit.text = reply ? copy.pauseKey : copy.exitKeys;
        }

        internal bool Visible => root && root.activeSelf;
        internal string Hint => hint.text;
        /// <summary>The whole panel, for layout checks.</summary>
        internal RectTransform Panel => panel;

        public void Hide() { if (root) root.SetActive(false); }
        public void Dispose() { if (root) UnityEngine.Object.Destroy(root); }
    }
}
