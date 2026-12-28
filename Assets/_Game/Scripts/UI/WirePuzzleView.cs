using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Draws the cable panel of a <see cref="WirePuzzle"/> and turns mouse drags into connections: an open steel switch
    /// box with four phase cables on the left and four terminals on the right. Every phase has a colour, a symbol and its
    /// electrical name, so no choice depends on colour alone. Built from code with the project's own shapes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WirePuzzleView : MonoBehaviour
    {
        public const float Width = 1080f, Height = 760f;
        private const float RowTop = 172f, RowPitch = 116f, StartX = -318f, SocketX = 318f, LooseX = -196f;
        private const float GrabRadius = 58f, SnapRadius = 64f;
        private const float ObjectiveGap = 16f, ScreenMargin = 16f;

        public static readonly string[] PhaseNames = { "L1", "L2", "L3", "N" };
        // Different in brightness as well as in hue.
        private static readonly Color[] PhaseColors =
        {
            new(0.95f, 0.78f, 0.2f), new(0.2f, 0.52f, 0.9f), new(0.86f, 0.27f, 0.16f), new(0.87f, 0.89f, 0.91f)
        };
        private static readonly Color SteelLight = new(0.27f, 0.29f, 0.3f),
            SteelDark = new(0.05f, 0.057f, 0.063f), Bright = new(0.5f, 0.52f, 0.52f), Brass = new(0.95f, 0.62f, 0.36f);

        private readonly CableGraphic[] cables = new CableGraphic[WirePuzzle.WireCount];
        private readonly RectTransform[] plugs = new RectTransform[WirePuzzle.WireCount];
        private readonly Image[] socketRings = new Image[WirePuzzle.WireCount], lamps = new Image[WirePuzzle.WireCount], glows = new Image[WirePuzzle.WireCount];
        private readonly float[] lit = new float[WirePuzzle.WireCount];
        private Image live;
        private float solvedFor;
        private readonly float[] flash = new float[WirePuzzle.WireCount];
        private readonly Vector2[] ends = new Vector2[WirePuzzle.WireCount];
        private WirePuzzle puzzle;
        private CanvasGroup group;
        private RectTransform panel, needle, needleShadow;
        private SessionHud hud;
        private Vector2 rest;
        private readonly Vector3[] objectiveCorners = new Vector3[4];
        private Text status;
        private int held = -1;
        private float shown, shake, needleAngle = 68f, messageUntil;
        private bool closing;

        /// <summary>The panel on screen, or null.</summary>
        public static WirePuzzleView Current { get; private set; }
        public int Held => held;
        public string StatusText => status.text;
        public RectTransform Panel => panel;

        public static void Show(WirePuzzle puzzle)
        {
            if (Current) Destroy(Current.gameObject);
            var host = new GameObject("Cable panel", typeof(RectTransform));
            Current = host.AddComponent<WirePuzzleView>();
            Current.Build(puzzle);
        }

        /// <summary>Screen position of the free end of a cable, where a drag starts.</summary>
        public Vector2 PlugPoint(int wire) => ScreenPoint(ends[wire]);
        /// <summary>Screen position of a terminal on the right, counted from the top.</summary>
        public Vector2 SocketPoint(int socket) => ScreenPoint(Socket(socket));

        private Vector2 ScreenPoint(Vector2 local) =>
            RectTransformUtility.WorldToScreenPoint(null, panel.TransformPoint(local));
        private static Vector2 Start(int wire) => new(StartX, RowTop - wire * RowPitch);
        private static Vector2 Socket(int socket) => new(SocketX, RowTop - socket * RowPitch);
        private static Vector2 Loose(int wire) => new(LooseX, RowTop - wire * RowPitch - 30f);

        private void Build(WirePuzzle source)
        {
            puzzle = source;
            puzzle.Connected += HandleConnected;
            puzzle.Rejected += HandleRejected;
            puzzle.Closed += HandleClosed;

            // Above the HUD, the objective panel and the equipment wheel; below the fade between chapters.
            UiTheme.SetupCanvas(gameObject, 220);
            // Never taller than the screen allows, so a wide screen leaves room to move the panel.
            GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            hud = FindFirstObjectByType<SessionHud>();
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
            UiTheme.Fill("Dim", transform, new Color(0.008f, 0.011f, 0.016f, 0.72f));

            var centre = new Vector2(0.5f, 0.5f);
            panel = UiTheme.Rect("Panel", transform);
            UiTheme.Place(panel, centre, centre, Vector2.zero, new Vector2(Width, Height));
            PanelArt.Spot("Shadow", panel, new Vector2(10f, -18f), new Vector2(Width + 190f, Height + 190f), new Color(0f, 0f, 0f, 0.75f), PanelArt.Glow);
            PanelArt.Metal("Front plate", panel, Vector2.zero, new Vector2(Width, Height), new Color(0.3f, 0.335f, 0.32f));
            PanelArt.Grime(panel, Vector2.zero, new Vector2(Width, Height), 0.85f);
            PanelArt.Frame("Rim", panel, Vector2.zero, new Vector2(Width + 14f, Height + 14f), 9f, new Color(0.25f, 0.275f, 0.265f), true);
            foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 1 })
                PanelArt.Bolt(panel, new Vector2(x * (Width * 0.5f - 24f), y * (Height * 0.5f - 24f)), 26f, 20f + x * 34f + y * 21f, Bright);

            Text title = UiTheme.Label("Title", panel, "GENERATOR OUTPUT", 30, TextAnchor.MiddleLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title.rectTransform, centre, new Vector2(0f, 0.5f), new Vector2(-470f, 330f), new Vector2(560f, 40f));
            Text hint = UiTheme.Label("Hint", panel, "Drag each cable to the terminal with the same colour and symbol.", 21,
                TextAnchor.MiddleLeft, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, centre, new Vector2(0f, 0.5f), new Vector2(-470f, 294f), new Vector2(760f, 30f));
            WarningStrip(new Vector2(382f, 316f), new Vector2(180f, 26f));

            // The open box: a dark recess with two terminal rails.
            PanelArt.Metal("Recess", panel, Vector2.zero, new Vector2(968f, 500f), new Color(0.105f, 0.115f, 0.118f), 0.37f);
            PanelArt.Grime(panel, Vector2.zero, new Vector2(968f, 500f), 1f);
            PanelArt.Frame("Recess rim", panel, Vector2.zero, new Vector2(984f, 516f), 12f, new Color(0.2f, 0.22f, 0.215f), false);
            Rail(StartX - 56f);
            Rail(SocketX + 56f);
            for (int i = 0; i < WirePuzzle.WireCount; i++)
            {
                Terminal(Start(i), i, -1f);
                int phase = puzzle.WireAt(i);
                Terminal(Socket(i), phase, 1f);
                socketRings[i] = Dot("Ring", panel, Socket(i), 60f, Color.clear, Ring);
            }
            for (int i = 0; i < WirePuzzle.WireCount; i++)
            {
                cables[i] = UiTheme.Rect("Cable " + PhaseNames[i], panel).gameObject.AddComponent<CableGraphic>();
                cables[i].color = PhaseColors[i];
                cables[i].raycastTarget = false;
                plugs[i] = Dot("Plug", panel, Vector2.zero, 38f, Brass, PanelArt.Dome).rectTransform;
                Dot("Sleeve", plugs[i], Vector2.zero, 26f, PhaseColors[i], PanelArt.Dome);
                ends[i] = puzzle.IsConnected(i) ? Socket(puzzle.SocketOf(i)) : Loose(i);
            }

            // Bottom: one lamp per phase, the voltage gauge and the way out.
            for (int i = 0; i < WirePuzzle.WireCount; i++)
            {
                var at = new Vector2(-452f + i * 62f, -308f);
                Dot("Socket", panel, at, 36f, Bright, PanelArt.Dome);
                Dot("Seat", panel, at, 28f, new Color(0.02f, 0.02f, 0.02f), EquipmentIcons.Disc);
                lamps[i] = Dot("Lamp", panel, at, 25f, Color.black, PanelArt.Dome);
                glows[i] = Dot("Glow", panel, at, 84f, Color.clear, PanelArt.Glow);
                Text name = UiTheme.Label("Name", panel, PhaseNames[i], 17, TextAnchor.MiddleCenter, UiTheme.Muted, FontStyle.Bold);
                UiTheme.Place(name.rectTransform, centre, centre, at + new Vector2(0f, -30f), new Vector2(50f, 20f));
            }
            Gauge(new Vector2(0f, -346f));
            status = UiTheme.Label("Status", panel, "", 22, TextAnchor.MiddleRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(status.rectTransform, centre, new Vector2(1f, 0.5f), new Vector2(470f, -300f), new Vector2(330f, 30f));
            Text leave = UiTheme.Label("Leave", panel, "<b>ESC</b>   Step away", 20, TextAnchor.MiddleRight, UiTheme.Muted);
            UiTheme.Place(leave.rectTransform, centre, new Vector2(1f, 0.5f), new Vector2(470f, -334f), new Vector2(330f, 28f));
            live = PanelArt.Spot("Live", panel, Vector2.zero, new Vector2(1240f, 760f), Color.clear, PanelArt.Glow);
            Draw();
        }

        // ---------- Parts ----------

        private static void Plate(Transform parent, Vector2 at, Vector2 size, Color face, Color top, Color bottom)
        {
            var centre = new Vector2(0.5f, 0.5f);
            HudFactory.CreateImage("Edge", parent, centre, centre, at + new Vector2(-1f, 1f) * 1.5f, size + Vector2.one * 3f, top);
            HudFactory.CreateImage("Edge", parent, centre, centre, at + new Vector2(1f, -1f) * 1.5f, size + Vector2.one * 3f, bottom);
            HudFactory.CreateImage("Face", parent, centre, centre, at, size, face);
        }

        private static Image Dot(string name, Transform parent, Vector2 at, float size, Color color, Sprite shape)
        {
            var centre = new Vector2(0.5f, 0.5f);
            Image image = HudFactory.CreateImage(name, parent, centre, centre, at, Vector2.one * size, color);
            image.sprite = shape;
            return image;
        }

        private void Rail(float x)
        {
            var centre = new Vector2(0.5f, 0.5f);
            PanelArt.Spot("Rail shadow", panel, new Vector2(x + 6f, -10f), new Vector2(262f, 540f), new Color(0f, 0f, 0f, 0.7f), PanelArt.Glow);
            PanelArt.Metal("Rail", panel, new Vector2(x, 0f), new Vector2(202f, 468f), new Color(0.21f, 0.225f, 0.225f), x > 0f ? 0.6f : 0.15f);
            PanelArt.Frame("Rail edge", panel, new Vector2(x, 0f), new Vector2(202f, 468f), 4f, new Color(0.26f, 0.28f, 0.28f), true);
            HudFactory.CreateImage("Bar", panel, centre, centre, new Vector2(x, 0f), new Vector2(10f, 440f), new Color(0.07f, 0.08f, 0.087f));
            foreach (int y in new[] { -1, 1 }) PanelArt.Bolt(panel, new Vector2(x, y * 222f), 15f, x + y * 40f, Bright);
        }

        private void Terminal(Vector2 at, int phase, float side)
        {
            var centre = new Vector2(0.5f, 0.5f);
            HudFactory.CreateImage("Base", panel, centre, centre, at + new Vector2(side * 56f, 0f), new Vector2(188f, 92f), new Color(0.06f, 0.067f, 0.074f));
            PanelArt.Frame("Base edge", panel, at + new Vector2(side * 56f, 0f), new Vector2(188f, 92f), 4f, new Color(0.12f, 0.13f, 0.135f), true);
            HudFactory.CreateImage("Tag", panel, centre, centre, at + new Vector2(side * 144f, 0f), new Vector2(10f, 92f), PhaseColors[phase]);
            Dot("Symbol", panel, at + new Vector2(side * 100f, 13f), 44f, PhaseColors[phase], PhaseSymbols.Of(phase));
            Text name = UiTheme.Label("Phase", panel, PhaseNames[phase], 20, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(name.rectTransform, centre, centre, at + new Vector2(side * 100f, -28f), new Vector2(60f, 24f));
            Dot("Lug shadow", panel, at + new Vector2(3f, -5f), 78f, new Color(0f, 0f, 0f, 0.8f), PanelArt.Glow);
            Dot("Lug", panel, at, 52f, Brass, PanelArt.Dome);
            Dot("Collar", panel, at, 38f, new Color(0.34f, 0.2f, 0.11f), EquipmentIcons.Disc);
            Dot("Hole", panel, at, 30f, new Color(0.03f, 0.026f, 0.022f), EquipmentIcons.Disc);
        }

        private void WarningStrip(Vector2 at, Vector2 size)
        {
            var centre = new Vector2(0.5f, 0.5f);
            Image strip = HudFactory.CreateImage("Warning", panel, centre, centre, at, size, new Color(0.62f, 0.47f, 0.12f));
            strip.gameObject.AddComponent<RectMask2D>();
            for (float x = -size.x * 0.5f - 8f; x < size.x * 0.5f + 20f; x += 28f)
            {
                Image bar = HudFactory.CreateImage("Bar", strip.transform, centre, centre, new Vector2(x, 0f), new Vector2(13f, 60f), new Color(0.05f, 0.05f, 0.05f));
                bar.rectTransform.localEulerAngles = new Vector3(0f, 0f, -38f);
            }
        }

        private void Gauge(Vector2 at)
        {
            var centre = new Vector2(0.5f, 0.5f);
            RingSlice Arc(string name, Color color, float inner, float outer, float from, float to)
            {
                RectTransform rect = UiTheme.Rect(name, panel);
                rect.anchoredPosition = at;
                var arc = rect.gameObject.AddComponent<RingSlice>();
                arc.color = color;
                arc.raycastTarget = false;
                arc.Shape(inner, outer, from, to);
                return arc;
            }

            // An old moving-iron instrument: a black case, yellowed paper, glass in front of it.
            Arc("Case shadow", new Color(0f, 0f, 0f, 0.55f), 0f, 99f, -84f, 84f).rectTransform.anchoredPosition += new Vector2(4f, -5f);
            Arc("Case", new Color(0.045f, 0.047f, 0.05f), 0f, 95f, -84f, 84f);
            Arc("Case rim", new Color(0.3f, 0.31f, 0.31f), 91f, 94f, -80f, 20f);
            Arc("Dial", new Color(0.77f, 0.73f, 0.62f), 0f, 84f, -78f, 78f);
            Arc("Scale", new Color(0.16f, 0.16f, 0.15f), 66f, 69f, -68f, 40f);
            Arc("Working range", new Color(0.24f, 0.5f, 0.3f), 63f, 72f, 40f, 68f);
            for (int i = 0; i <= WirePuzzle.WireCount; i++)
            {
                float angle = (-68f + 27f * i) * Mathf.Deg2Rad;
                Image tick = HudFactory.CreateImage("Tick", panel, centre, centre,
                    at + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 60f, new Vector2(2.5f, 11f), new Color(0.16f, 0.16f, 0.15f));
                tick.rectTransform.localEulerAngles = new Vector3(0f, 0f, 68f - 27f * i);
                if (i % 2 != 0) continue;
                Text volts = UiTheme.Label("Volts", panel, (i * 100).ToString(), 12, TextAnchor.MiddleCenter, new Color(0.16f, 0.16f, 0.15f), FontStyle.Bold);
                UiTheme.Place(volts.rectTransform, centre, centre, at + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 46f, new Vector2(34f, 16f));
            }
            Text unit = UiTheme.Label("Unit", panel, "V", 20, TextAnchor.MiddleCenter, new Color(0.16f, 0.16f, 0.15f), FontStyle.Bold);
            UiTheme.Place(unit.rectTransform, centre, centre, at + new Vector2(0f, 32f), new Vector2(30f, 24f));
            needleShadow = HudFactory.CreateImage("Needle shadow", panel, centre, new Vector2(0.5f, 0f), at + new Vector2(3f, -3f), new Vector2(4f, 65f), new Color(0f, 0f, 0f, 0.3f)).rectTransform;
            needle = HudFactory.CreateImage("Needle", panel, centre, new Vector2(0.5f, 0f), at, new Vector2(3.5f, 66f), new Color(0.62f, 0.14f, 0.1f)).rectTransform;
            Dot("Pin", panel, at, 20f, Bright * 0.7f, PanelArt.Dome);
            Arc("Reflection", new Color(1f, 1f, 1f, 0.1f), 30f, 82f, -62f, -22f);
        }

        private static Sprite ring;
        private static Sprite Ring => ring ? ring : ring = EquipmentIcons.Draw("Terminal_Ring", p => Mathf.Abs(p.magnitude - 0.88f) - 0.07f);

        // ---------- Play ----------

        private void Update()
        {
            shown = Mathf.MoveTowards(shown, closing ? 0f : 1f, Time.unscaledDeltaTime / 0.12f);
            group.alpha = shown;
            if (closing)
            {
                if (shown <= 0f) Destroy(gameObject);
                return;
            }
            if (!puzzle || !puzzle.IsOpen)
            {
                HandleClosed();
                return;
            }
            Settle();
            Drag();
            Draw();
        }

        // The objective stays readable: where the panel would cover it (wide screens, long texts) it moves down below it.
        private void Settle()
        {
            float drop = 0f;
            float unit = transform.lossyScale.y;
            if (hud && hud.ObjectiveArea && unit > 0f)
            {
                hud.ObjectiveArea.GetWorldCorners(objectiveCorners);
                Vector3 centre = transform.position;
                float room = (((RectTransform)transform).rect.height - Height) * 0.5f - ScreenMargin;
                if (objectiveCorners[2].x > centre.x - (Width * 0.5f + ObjectiveGap) * unit)
                    drop = Mathf.Clamp((centre.y - objectiveCorners[0].y) / unit + Height * 0.5f + ObjectiveGap, 0f, Mathf.Max(0f, room));
            }
            rest = new Vector2(0f, -drop);
        }

        private void Drag()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, mouse.position.ReadValue(), null, out Vector2 point);
            if (held < 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) held = Nearest(point);
                if (held < 0) return;
            }
            var edge = new Vector2(Width, Height) * 0.5f;
            ends[held] = Vector2.Max(-edge, Vector2.Min(edge, point));
            if (mouse.leftButton.isPressed) return;

            int wire = held;
            held = -1;
            for (int i = 0; i < WirePuzzle.WireCount; i++)
                if (Vector2.Distance(point, Socket(i)) < SnapRadius)
                {
                    puzzle.Connect(wire, i);
                    break;
                }
        }

        // The loose end or the terminal it hangs from; whichever cable is closest to the press.
        private int Nearest(Vector2 point)
        {
            int best = -1;
            float shortest = GrabRadius;
            for (int i = 0; i < WirePuzzle.WireCount; i++)
            {
                if (puzzle.IsConnected(i)) continue;
                float distance = Mathf.Min(Vector2.Distance(point, ends[i]), Vector2.Distance(point, Start(i)));
                if (distance >= shortest) continue;
                shortest = distance;
                best = i;
            }
            return best;
        }

        private void Draw()
        {
            float step = Time.unscaledDeltaTime;
            for (int i = 0; i < WirePuzzle.WireCount; i++)
            {
                bool done = puzzle.IsConnected(i);
                if (i != held)
                {
                    // A refused or dropped cable springs back to where it hung.
                    Vector2 rest = done ? Socket(puzzle.SocketOf(i)) : Loose(i);
                    ends[i] = Vector2.Lerp(rest, ends[i], Mathf.Exp(-18f * step));
                    if ((ends[i] - rest).sqrMagnitude < 0.5f) ends[i] = rest;
                }
                cables[i].Shape(Start(i), ends[i], 20f, done ? 46f : i == held ? 30f : 22f);
                plugs[i].anchoredPosition = ends[i];
                plugs[i].localScale = Vector3.one * (i == held ? 1.12f : 1f);
                // A filament takes a moment to come up. Once all four are on they shine a little brighter together.
                lit[i] = Mathf.MoveTowards(lit[i], done ? 1f : 0f, step / 0.22f);
                float beat = solvedFor > 0f ? 0.85f + 0.15f * Mathf.Cos(solvedFor * 16f) : 0.92f + 0.08f * Mathf.Sin(Time.unscaledTime * 9f + i);
                lamps[i].color = Color.Lerp(new Color(0.24f, 0.09f, 0.08f), new Color(0.5f, 1f, 0.6f), lit[i] * beat);
                glows[i].color = new Color(0.36f, 1f, 0.5f, lit[i] * beat * (solvedFor > 0f ? 0.75f : 0.45f));

                flash[i] = Mathf.Max(0f, flash[i] - step / 0.5f);
                bool near = held >= 0 && Vector2.Distance(ends[held], Socket(i)) < SnapRadius && !puzzle.IsConnected(puzzle.WireAt(i));
                socketRings[i].color = flash[i] > 0f ? new Color(UiTheme.Danger.r * 1.25f, UiTheme.Danger.g, UiTheme.Danger.b, flash[i])
                    : near ? new Color(1f, 1f, 1f, 0.85f) : Color.clear;
            }
            if (held >= 0)
            {
                cables[held].transform.SetAsLastSibling();
                plugs[held].SetAsLastSibling();
            }
            shake = Mathf.Max(0f, shake - step / 0.28f);
            solvedFor = puzzle.IsSolved ? solvedFor + step : 0f;
            // The contactor falls in: a short jolt through the plate and light over the board.
            float jolt = solvedFor > 0f ? Mathf.Exp(-solvedFor / 0.09f) : 0f;
            panel.anchoredPosition = rest + new Vector2(Mathf.Sin(shake * 34f) * 7f * shake, Mathf.Sin(solvedFor * 95f) * 5f * jolt);
            live.color = new Color(0.5f, 1f, 0.72f, solvedFor > 0f ? 0.05f + 0.2f * Mathf.Exp(-solvedFor / 0.22f) : 0f);
            float target = 68f - 27f * puzzle.ConnectedCount;
            if (puzzle.ConnectedCount > 0) target += Mathf.Sin(Time.unscaledTime * 23f) * 1.1f; // a live needle trembles
            needleAngle = Mathf.Lerp(target, needleAngle, Mathf.Exp(-7f * step));
            needle.localEulerAngles = needleShadow.localEulerAngles = new Vector3(0f, 0f, needleAngle);
            if (Time.unscaledTime < messageUntil) return;
            status.text = puzzle.IsSolved ? "ALL PHASES LIVE" : $"PHASES  {puzzle.ConnectedCount} / {WirePuzzle.WireCount}";
            status.color = puzzle.IsSolved ? UiTheme.Safe : UiTheme.Text;
        }

        private void HandleConnected(int wire, int socket) => messageUntil = 0f;

        private void HandleRejected(int wire, int socket)
        {
            flash[socket] = 1f;
            shake = 1f;
            status.text = "WRONG TERMINAL";
            status.color = UiTheme.Danger;
            messageUntil = Time.unscaledTime + 1.1f;
        }

        private void HandleClosed()
        {
            closing = true;
            held = -1;
            if (Current == this) Current = null;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (!puzzle) return;
            puzzle.Connected -= HandleConnected;
            puzzle.Rejected -= HandleRejected;
            puzzle.Closed -= HandleClosed;
        }
    }

    /// <summary>Symbols of the four phases: triangle, square, ring and cross.</summary>
    public static class PhaseSymbols
    {
        private static readonly Sprite[] sprites = new Sprite[WirePuzzle.WireCount];
        private static readonly Vector2[] Triangle = { new(-0.86f, -0.7f), new(0f, 0.82f), new(0.86f, -0.7f) };

        public static Sprite Of(int phase) => sprites[phase] ? sprites[phase] : sprites[phase] = phase switch
        {
            0 => EquipmentIcons.Draw("Phase_Triangle", p => EquipmentIcons.Polygon(p, Triangle)),
            1 => EquipmentIcons.Draw("Phase_Square", p => EquipmentIcons.Box(p, Vector2.zero, Vector2.one * 0.7f, 0.05f)),
            2 => EquipmentIcons.Draw("Phase_Ring", p => Mathf.Abs(p.magnitude - 0.62f) - 0.22f),
            _ => EquipmentIcons.Draw("Phase_Cross", p => Mathf.Min(EquipmentIcons.Box(p, Vector2.zero, new Vector2(0.84f, 0.25f), 0.03f),
                EquipmentIcons.Box(p, Vector2.zero, new Vector2(0.25f, 0.84f), 0.03f)))
        };
    }
}
