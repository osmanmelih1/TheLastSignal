#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Ctrl+Shift+F10: chapter jumps, supplies, weapons, damage immunity and a status line, for testing and for showing
    /// the game. This whole file, its shortcut and the hooks it uses are compiled out of release builds.
    /// The panel pauses a running game through <see cref="GameSession"/>, so everything that can already be paused
    /// (waves, radio, cable panel, evacuation) stands still behind it. It never writes a saved setting.
    /// </summary>
    internal sealed class DeveloperPanel : MonoBehaviour
    {
        /// <summary>A chapter and what a player usually carries at its first door. No loadout means a new game.</summary>
        internal readonly struct Jump
        {
            public readonly string Scene, Title;
            public readonly Func<PlayerSnapshot> Loadout;

            public Jump(string scene, string title, Func<PlayerSnapshot> loadout)
            {
                Scene = scene;
                Title = title;
                Loadout = loadout;
            }
        }

        // Quest items are those the chapters before would have left in the bag.
        internal static readonly Jump[] Jumps =
        {
            new(SceneFlow.FirstChapter, "I    FORGOTTEN CITY", null),
            new("SilentHospital", "II   SILENT HOSPITAL", () => PlayerSnapshot.ForDevelopment(20, 8, 2, 2)),
            new("Awakening", "III  AWAKENING", () => PlayerSnapshot.ForDevelopment(24, 8, 2, 2, "fuse", "fh_panel_online")),
            new("LastSignal", "IV   THE LAST SIGNAL", () => PlayerSnapshot.ForDevelopment(28, 8, 2, 2, "fuse", "fh_panel_online"))
        };

        private const float StatusSeconds = 0.25f;

        internal static DeveloperPanel Instance { get; private set; }

        private readonly Button[] jumpButtons = new Button[Jumps.Length];
        private GameObject plateRoot;
        private Canvas canvas;
        private Button refill, weapons, immunity, line, close;
        private Text status, strip;
        private GameSession session;
        private ObjectiveSystem objectives;
        private Health health;
        private Inventory inventory;
        private bool open, pausedHere, immune, pinned;
        private float statusTime;
        private int statusFrames;

        internal bool IsOpen => open;
        internal bool IsImmune => immune;
        internal string StatusText => status ? status.text : "";
        internal bool StripVisible => strip && strip.isActiveAndEnabled;
        internal RectTransform Plate => (RectTransform)plateRoot.transform;
        internal Button JumpButton(int index) => jumpButtons[index];
        internal Button RefillButton => refill;
        internal Button WeaponsButton => weapons;
        internal Button ImmunityButton => immunity;
        internal Button StripButton => line;
        internal Button CloseButton => close;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            var host = new GameObject("Developer panel", typeof(RectTransform));
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<DeveloperPanel>(); // the interface is only built when it is first opened
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f10Key.wasPressedThisFrame && keyboard.ctrlKey.isPressed && keyboard.shiftKey.isPressed)
            {
                if (open) Close();
                else Open();
            }
            if (!canvas)
                return;

            // Esc, R and the pause menu keep working. Whatever ends the pause also ends the panel.
            if (open && pausedHere && (!session || session.State != GameState.Paused))
                Hide();
            if (immune)
            {
                Locate();
                if (health) health.Immune = true; // also after a restart or a jump, which bring a new player
            }
            bool showStrip = pinned || immune;
            if (strip.gameObject.activeSelf != showStrip)
                strip.gameObject.SetActive(showStrip);
            if (open || showStrip)
                Measure();
        }

        private void Open()
        {
            if (open || SceneFlow.IsTransitioning)
                return;
            if (!canvas)
                Build();
            Locate();
            pausedHere = session && session.Pause();
            open = true;
            plateRoot.SetActive(true);
            UiTheme.EnsureEventSystem();
            statusTime = StatusSeconds;
            Refresh();
        }

        private void Close()
        {
            bool resume = pausedHere;
            Hide();
            if (resume && session)
                session.Resume(); // refused unless it is still paused
        }

        private void Hide()
        {
            open = pausedHere = false;
            plateRoot.SetActive(false);
        }

        private void Locate()
        {
            if (session)
                return;
            session = FindFirstObjectByType<GameSession>();
            objectives = session ? FindFirstObjectByType<ObjectiveSystem>() : null;
            health = session ? session.PlayerHealth : null;
            inventory = health ? health.GetComponent<Inventory>() : null;
        }

        // ---------- Actions ----------

        /// <summary>
        /// Starts a chapter as a restart at its first door would: nothing remembered from other chapters, first objective,
        /// and the carried state stored, so that a later restart returns to exactly this state.
        /// </summary>
        internal bool JumpTo(int index)
        {
            if (SceneFlow.IsTransitioning || ChapterStreamer.IsStreaming || session && session.IsRestarting)
                return false;
            Jump jump = Jumps[index];
            ChapterCarryOver.Clear();
            if (jump.Loadout != null)
                ChapterCarryOver.Store(jump.Scene, jump.Loadout());
            Hide(); // the game stays paused until the load replaces it, as on the way to the main menu
            SceneFlow.LoadWithFade(jump.Scene);
            return true;
        }

        internal bool Refill()
        {
            if (!inventory || health.IsDead)
                return false;
            health.Heal(health.Maximum);
            inventory.TryAddAmmo(inventory.AmmoCapacity);
            while (inventory.TryAddKit()) { }
            while (inventory.TryAddBottle()) { }
            Refresh();
            return true;
        }

        internal bool GiveWeapons()
        {
            if (!inventory || health.IsDead)
                return false;
            bool given = inventory.TryAddAxe();
            given |= inventory.TryAddWeapon(inventory.Ammo > 0 ? 0 : inventory.MagazineCapacity);
            Refresh();
            return given;
        }

        internal void SetImmune(bool value)
        {
            immune = value;
            Locate();
            if (health) health.Immune = value;
            if (canvas) Refresh();
        }

        // ---------- Display ----------

        private void Measure()
        {
            statusFrames++;
            statusTime += Time.unscaledDeltaTime;
            if (statusTime < StatusSeconds)
                return;
            float frame = statusTime / statusFrames;
            statusTime = 0f;
            statusFrames = 0;
            Locate();
            string speed = $"{1f / frame:F0} FPS  ({frame * 1000f:F1} ms)";
            string chapter = session ? ChapterStreamer.Current ?? session.gameObject.scene.name : "Main menu";
            string goal = !objectives ? "no objectives"
                : objectives.Current is { } step
                    ? $"{objectives.CurrentIndex + 1}/{objectives.StepCount}  {step.Id}  ({step.Kind}" +
                      (objectives.TimeRemaining > 0f ? $", {objectives.TimeRemaining:F0} s)" : ")")
                    : $"{objectives.StepCount}/{objectives.StepCount}  complete";
            if (open)
            {
                string place = session && health ? WorldAreas.At(chapter, health.transform.position) : null;
                status.text = $"{speed}\n{chapter}{(place != null ? "  -  " + place : "")}{(session ? "  -  " + session.State : "")}\n{goal}";
            }
            if (strip.gameObject.activeSelf)
                strip.text = $"DEV   {speed}   {chapter}   {goal}{(immune ? "   IMMUNE" : "")}";
        }

        private void Refresh()
        {
            refill.interactable = weapons.interactable = inventory && !health.IsDead;
            Caption(immunity, "DAMAGE IMMUNITY:  " + (immune ? "ON" : "OFF"));
            Caption(line, "STATUS LINE:  " + (pinned ? "ON" : "OFF"));
        }

        private static void Caption(Button button, string text) => button.GetComponentInChildren<Text>().text = text;

        private void Build()
        {
            canvas = UiTheme.SetupCanvas(gameObject, 900); // above every game panel, below the black of a scene change
            Vector2 centre = Vector2.one * 0.5f, top = new(0.5f, 1f);
            strip = UiTheme.Label("Status line", transform, "", 18, TextAnchor.UpperCenter, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(strip.rectTransform, top, top, new Vector2(0f, -8f), new Vector2(1200f, 26f));
            strip.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            strip.gameObject.SetActive(false);

            Image plate = UiTheme.Fill("Plate", transform, new Color(0.03f, 0.036f, 0.045f, 0.97f));
            plate.raycastTarget = true; // nothing behind the panel can be clicked through it
            UiTheme.Place(plate.rectTransform, centre, centre, Vector2.zero, new Vector2(720f, 844f));
            plateRoot = plate.gameObject;
            Text title = UiTheme.Label("Title", plate.transform, "DEVELOPER PANEL", 30, TextAnchor.UpperLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Stretch(title.rectTransform, 36f, 36f, 0f, 26f);
            Text note = UiTheme.Label("Note", plate.transform, "Ctrl+Shift+F10", 20, TextAnchor.UpperRight, UiTheme.Muted);
            UiTheme.Stretch(note.rectTransform, 36f, 36f, 0f, 34f);
            status = UiTheme.Label("Status", plate.transform, "", 22, TextAnchor.UpperLeft, UiTheme.Text);
            UiTheme.Stretch(status.rectTransform, 36f, 36f, 0f, 78f);

            RectTransform column = UiTheme.Column("Actions", plate.transform, 6f);
            UiTheme.Stretch(column, 36f, 36f, 20f, 184f);
            for (int i = 0; i < Jumps.Length; i++)
            {
                int index = i;
                jumpButtons[i] = UiTheme.Button("Jump " + Jumps[i].Scene, column, "GO TO  " + Jumps[i].Title, () => JumpTo(index), 26, 60f);
            }
            refill = UiTheme.Button("Refill", column, "REFILL HEALTH, AMMO, MEDKITS, BOTTLES", () => Refill(), 26, 60f);
            weapons = UiTheme.Button("Weapons", column, "GIVE AXE AND PISTOL", () => GiveWeapons(), 26, 60f);
            immunity = UiTheme.Button("Immunity", column, "", () => SetImmune(!immune), 26, 60f);
            line = UiTheme.Button("Line", column, "", () => { pinned = !pinned; Refresh(); }, 26, 60f);
            close = UiTheme.Button("Close", column, "CLOSE", Close, 26, 60f);
        }
    }
}
#endif
