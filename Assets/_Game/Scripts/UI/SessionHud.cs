using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Chapter-level interface built from code: fade from black, objective panel, survival timer, pause menu (Resume, Restart Chapter, Settings, Controls, Main Menu) and the cinematic Won and Lost
    /// screens (Restart Chapter, Main Menu). Restart keeps the chapter entry state; R still restarts from the
    /// pause and end screens.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionHud : MonoBehaviour
    {
        [SerializeField] private GameSession session;
        [SerializeField] private ObjectiveSystem objectives;

        [System.Serializable]
        private struct ChapterInfo
        {
            public string Number, Name;
        }

        private ChapterInfo chapter;
        private CanvasGroup chrome;
        private bool cinematic;
        private RectTransform objectivePanel;
        private Text objectiveText, stepText;
        private Image objectiveFlash;
        private RectTransform timerRoot;
        private Text timerText;
        private Text controlHint;
        private CanvasGroup hintPanel;
        private Player.Inventory inventory;
        private bool axeHinted;
        private float hintFrom, hintUntil;
        private int lastHintStep = -1;
        private readonly System.Collections.Generic.Queue<(string text, float seconds)> hints = new();

        // A fast player can cross several zones while the previous hint is still visible.
        private void QueueHint(int index)
        {
            if (!controlHint || index == lastHintStep || objectives.Current is not { } step)
                return;

            lastHintStep = index;
            string hint = step.Id switch
            {
                "fc_tut_move" => "WASD  Move     Mouse  Look",
                "fc_tut_jump" => "Space  Jump over low obstacles",
                "fc_tut_run" => "Shift  Sprint   •   Running is loud",
                "fc_tut_crouch" => "C  Crouch     C  Stand up",
                "fc_tut_look" => "Mouse  Look left for SECURITY     Hold CTRL  Look around",
                "axe" => "Hold E  Take the axe on the tree stump",
                "weapon" => "C  Crouch to stay quiet     LMB  Swing the axe",
                "fc_plaza" => "Hold RMB  Aim     LMB  Fire     R  Reload",
                _ => null
            };
            if (hint != null)
                hints.Enqueue((hint, step.Id.StartsWith("fc_tut_") ? 5f : 6f));
            if (step.Id == "fc_plaza")
                hints.Enqueue(("G  Throw a bottle to distract enemies", 6f));
        }

        // The axe can be taken before its step, so its controls are taught when it is taken and not by the step.
        private void HandleInventory()
        {
            if (axeHinted || !inventory.HasAxe) return;
            axeHinted = true;
            hints.Clear();
            hintUntil = 0f;
            hints.Enqueue(("LMB  Swing the axe     1  Axe on / off     Hold TAB  Equipment", 6f));
            hints.Enqueue(("Strike first, then step back", 5f));
        }

        private void UpdateControlHint()
        {
            if (!controlHint || !session.IsPlaying || cinematic)
                return;

            if (Time.time >= hintUntil)
            {
                bool any = hints.Count > 0;
                if (hintPanel.gameObject.activeSelf != any)
                    hintPanel.gameObject.SetActive(any);
                if (!any)
                    return;
                var hint = hints.Dequeue();
                controlHint.text = hint.text;
                ((RectTransform)hintPanel.transform).sizeDelta = new Vector2(controlHint.preferredWidth + 56f, 54f);
                hintFrom = Time.time;
                // Several waiting hints share the time, so the last one is still about the current step.
                hintUntil = Time.time + (hints.Count > 1 ? Mathf.Min(hint.seconds, 3.5f) : hint.seconds);
            }
            hintPanel.alpha = Mathf.Clamp01((Time.time - hintFrom) / 0.25f) * Mathf.Clamp01((hintUntil - Time.time) / 0.35f);
        }

        // Points at the axe and the pistol of the current step once the player can actually see them, so a small
        // object in a wide landscape is not missed. It never shows through walls.
        private void UpdateItemMarker()
        {
            if (Time.time >= nextMarkerCheck)
            {
                nextMarkerCheck = Time.time + 0.2f;
                markerWanted = FindMarkedItem() && InSight(markedItem, ItemMarkerRange);
                markedAmmo = markerWanted ? null : FindAmmo();
            }
            UpdateAmmoMarker();
            Camera view = markerWanted && markedItem && markedItem.isActiveAndEnabled ? Camera.main : null;
            Vector3 screen = view ? view.WorldToScreenPoint(markedItem.transform.position + Vector3.up * 0.7f) : default;
            bool show = view && screen.z > 0.5f && view.pixelRect.Contains(screen);
            if (itemMarker.gameObject.activeSelf != show)
                itemMarker.gameObject.SetActive(show);
            if (!show)
                return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)itemMarker.parent, screen, null, out Vector2 local);
            itemMarker.localPosition = local;
            itemMarkerText.text = $"{markedName}\n{Mathf.RoundToInt(Vector3.Distance(player.position, markedItem.transform.position))} m";
        }

        // Rounds are small and lie in high grass and clutter. With the pistol found, the nearest box in plain sight carries a
        // small mark. Boxes in a closed cabinet and behind walls stay unmarked.
        private Interaction.Pickup FindAmmo()
        {
            if (!inventory || !inventory.HasWeapon || !session || !session.IsPlaying)
                return null;
            if (!player)
                player = inventory.transform;
            if (Time.time >= nextAmmoSearch)
            {
                nextAmmoSearch = Time.time + 1f;
                ammoAround.Clear();
                foreach (var pickup in FindObjectsByType<Interaction.Pickup>(FindObjectsSortMode.None))
                    if (pickup.HoldsAmmo && (pickup.transform.position - player.position).sqrMagnitude < AmmoMarkerRange * AmmoMarkerRange * 4f)
                        ammoAround.Add(pickup);
            }
            Interaction.Pickup nearest = null;
            float best = AmmoMarkerRange;
            foreach (var pickup in ammoAround)
            {
                if (!pickup || !pickup.isActiveAndEnabled || !pickup.HoldsAmmo ||
                    Interaction.OpenableContainer.Of(pickup) is { IsOpen: false })
                    continue;
                float distance = Vector3.Distance(player.position, pickup.transform.position);
                if (distance >= best || distance < AmmoMarkerNear || !InSight(pickup, AmmoMarkerRange))
                    continue;
                best = distance;
                nearest = pickup;
            }
            return nearest;
        }

        private void UpdateAmmoMarker()
        {
            Camera view = markedAmmo && markedAmmo.isActiveAndEnabled ? Camera.main : null;
            Vector3 screen = view ? view.WorldToScreenPoint(markedAmmo.transform.position + Vector3.up * 0.35f) : default;
            bool show = view && screen.z > 0.5f && view.pixelRect.Contains(screen);
            if (ammoMarker.gameObject.activeSelf != show)
                ammoMarker.gameObject.SetActive(show);
            if (!show)
                return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)ammoMarker.parent, screen, null, out Vector2 local);
            ammoMarker.localPosition = local;
        }

        private const float AmmoMarkerRange = 11f, AmmoMarkerNear = 1.2f;
        private readonly System.Collections.Generic.List<Interaction.Pickup> ammoAround = new();
        private Interaction.Pickup markedAmmo;
        private RectTransform ammoMarker;
        private float nextAmmoSearch;

        /// <summary>The box of rounds that is marked on screen now, or null.</summary>
        public Interaction.Pickup MarkedAmmo => ammoMarker && ammoMarker.gameObject.activeInHierarchy ? markedAmmo : null;

        private bool FindMarkedItem()
        {
            string id = objectives && objectives.Current is { } step ? step.Id : null;
            // The axe already stands in view while the first movement hint is up.
            if (id == "fc_tut_move")
                id = Player.Inventory.AxeItemId;
            if (id != Player.Inventory.AxeItemId && id != Player.Inventory.WeaponItemId)
                return markedItem = null;
            if (!markedItem || !markedItem.Grants(id))
            {
                markedItem = null;
                markedName = id == Player.Inventory.AxeItemId ? "AXE" : "PISTOL";
                foreach (var pickup in FindObjectsByType<Interaction.Pickup>(FindObjectsSortMode.None))
                    if (pickup.Grants(id))
                        markedItem = pickup;
            }
            if (!player)
            {
                GameObject body = GameObject.FindWithTag("Player");
                player = body ? body.transform : null;
            }
            return markedItem && player;
        }

        private bool InSight(Interaction.Pickup pickup, float range)
        {
            Vector3 item = pickup.transform.position;
            Camera view = Camera.main;
            if (!view || Vector3.Distance(player.position, item) > range)
                return false;
            Vector3 from = view.transform.position;
            Vector3 way = item + Vector3.up * 0.15f - from;
            int count = Physics.RaycastNonAlloc(from, way.normalized, sightHits, way.magnitude - 0.2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!sightHits[i].transform.IsChildOf(player) && !sightHits[i].transform.IsChildOf(pickup.transform))
                    return false;
            return true;
        }

        private const float ItemMarkerRange = 32f;
        private readonly RaycastHit[] sightHits = new RaycastHit[8];
        private Interaction.Pickup markedItem;
        private string markedName;
        private Transform player;
        private RectTransform itemMarker;
        private Text itemMarkerText;
        private float nextMarkerCheck;
        private bool markerWanted;

        /// <summary>True while the marker over the axe or the pistol is on screen.</summary>
        public bool ItemMarkerVisible => itemMarker && itemMarker.gameObject.activeInHierarchy;
        private Image timerFill;
        private Text pauseChapter;
        private float chapterStart;
        private float objectiveFlashStart = -10f, objectiveFlashPeak;

        private GameObject pauseRoot;
        private RectTransform pauseMenu;
        private Text pauseObjective;
        private SettingsPanel settings;
        private ControlsPanel controls;
        private Button resume, restart, pauseSettings, pauseControls, pauseMainMenu;

        private GameObject endRoot;
        private RectTransform barTop, barBottom;
        private CanvasGroup endContent;
        private Text endTitle, endLine, endStats;
        private Image endTint;
        private Button endRestart, endMainMenu;
        private float endStart;

        private int shownSeconds = -1;
        private float survivalTotal;

        public bool PauseMenuOpen => pauseRoot && pauseRoot.activeSelf && pauseMenu.gameObject.activeSelf;
        public bool EndScreenOpen => endRoot && endRoot.activeSelf;
        public SettingsPanel Settings => settings;
        public Button ResumeButton => resume;
        public Button RestartButton => restart;
        public Button SettingsButton => pauseSettings;
        public Button ControlsButton => pauseControls;
        public ControlsPanel Controls => controls;
        public Button MainMenuButton => pauseMainMenu;
        public Button EndRestartButton => endRestart;
        public Button EndMainMenuButton => endMainMenu;
        /// <summary>Chapter number and name. Shown in the pause menu and on the end screens, not during play.</summary>
        public string ChapterTitle => pauseChapter ? pauseChapter.text : "";
        public string EndTitle => endTitle ? endTitle.text : "";
        public string ObjectiveText => objectiveText ? objectiveText.text : "";

        private void Awake()
        {
            if (!session)
                session = FindFirstObjectByType<GameSession>();
            if (!objectives)
                objectives = FindFirstObjectByType<ObjectiveSystem>();
            if (!session)
            {
                Debug.LogError("SessionHud requires a GameSession.", this);
                enabled = false;
                return;
            }
            chapter = Describe(gameObject.scene.name);
            UiTheme.EnsureEventSystem();
            BuildLayout();
        }

        private void OnEnable()
        {
            if (!session)
                return;
            session.StateChanged += HandleStateChanged;
            Interaction.WirePuzzle.PanelOpened += WirePuzzleView.Show;
            if (objectives)
            {
                objectives.StepStarted += HandleStepStarted;
                objectives.AllCompleted += HandleAllCompleted;
                objectives.NoteChanged += HandleNoteChanged;
            }
        }

        private void OnDestroy()
        {
            if (inventory) inventory.OnChanged -= HandleInventory;
        }

        private void OnDisable()
        {
            if (!session)
                return;
            session.StateChanged -= HandleStateChanged;
            Interaction.WirePuzzle.PanelOpened -= WirePuzzleView.Show;
            session.UiHandlesEscape = false;
            if (objectives)
            {
                objectives.StepStarted -= HandleStepStarted;
                objectives.AllCompleted -= HandleAllCompleted;
                objectives.NoteChanged -= HandleNoteChanged;
            }
        }

        // Snapshot after every Awake and Start so the first objective and state are shown.
        private void Start()
        {
            RefreshObjective(false);
            if (controlHint && hints.Count == 0 && objectives)
                QueueHint(objectives.CurrentIndex);
            GameObject owner = GameObject.FindWithTag("Player");
            // The hints belong to the first chapter, the mark over rounds to all of them.
            if (owner && owner.TryGetComponent(out inventory) && controlHint)
            {
                axeHinted = inventory.HasAxe;
                inventory.OnChanged += HandleInventory;
            }
            ShowState(session.State);
            // Only a full scene load comes from black. A chapter entered on foot changes nothing on screen.
            ScreenFader.FadeInFromBlack(1.4f);
            chapterStart = Time.time;
        }

        /// <summary>Continues in the chapter the player has just walked into: pause heading, objectives and end texts.</summary>
        internal void EnterChapter(string sceneName)
        {
            chapter = Describe(sceneName);
            pauseChapter.text = $"{chapter.Number}  ·  {chapter.Name}";
            chapterStart = Time.time;
            hints.Clear();
            hintUntil = 0f;
            lastHintStep = -1;
        }

        private void Update()
        {
            UpdateTimer();
            UpdateObjectiveFlash();
            UpdateControlHint();
            UpdateItemMarker();
            if (EndScreenOpen)
                AnimateEnd();

            // Esc closes the settings page first; the session only toggles pause when no page is open.
            session.UiHandlesEscape = settings.IsOpen || controls.IsOpen || Interaction.WirePuzzle.HoldsEscape;
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (settings.IsOpen) settings.Close();
                else if (controls.IsOpen) controls.Close();
            }
        }

        // ---------- State ----------

        /// <summary>The objective text in the corner. Panels over the game keep clear of it.</summary>
        internal RectTransform ObjectiveArea => objectivePanel;

        /// <summary>
        /// Hides objective and timer at the radio and during the evacuation shot. Pause and end screens still work.
        /// </summary>
        internal void SetCinematic(bool active)
        {
            if (cinematic && !active) hintUntil = Mathf.Max(hintUntil, Time.time + 0.8f); // nothing pops up on the cut
            cinematic = active;
            if (chrome) chrome.alpha = session && session.IsPlaying && !cinematic ? 1f : 0f;
        }

        private void HandleStepStarted(int index)
        {
            RefreshObjective(true);
            QueueHint(index);
        }
        private void HandleAllCompleted() => RefreshObjective(true);
        private void HandleNoteChanged()
        {
            RefreshObjective(true);
            objectiveFlashPeak = 0.12f; // the note itself is accent coloured and must stay readable on the flash
        }
        private void HandleStateChanged(GameState previous, GameState next) => ShowState(next);

        private void ShowState(GameState state)
        {
            // Objective and timer belong to play; the pause and end screens replace them.
            chrome.alpha = state == GameState.Playing && !cinematic ? 1f : 0f;
            pauseRoot.SetActive(state == GameState.Paused);
            if (state != GameState.Paused && settings.IsOpen)
                settings.Close();
            if (state != GameState.Paused && controls.IsOpen)
                controls.Close();
            if (state == GameState.Paused)
            {
                pauseObjective.text = objectiveText.text;
                pauseMenu.gameObject.SetActive(true);
                UiTheme.Select(resume);
            }

            bool over = state is GameState.Won or GameState.Lost;
            if (over && !endRoot.activeSelf)
                ShowEnd(state == GameState.Won);
            else if (!over)
                endRoot.SetActive(false);

            if (state == GameState.Playing && UnityEngine.EventSystems.EventSystem.current)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }

        private void ShowEnd(bool won)
        {
            endTitle.text = won ? "SIGNAL RECEIVED" : "SIGNAL LOST";
            endTitle.color = won ? UiTheme.Text : new Color(0.95f, 0.85f, 0.82f);
            endLine.text = won
                ? objectives && objectives.HasEvacuation
                    ? "You made it aboard. The signal brought you home."
                    : "The transmission went through. Evacuation is inbound."
                : $"Overrun in {System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(chapter.Name.ToLowerInvariant())}. The signal goes on without you.";
            int seconds = Mathf.FloorToInt(Time.time - chapterStart);
            endStats.text = $"{chapter.Number}  ·  {chapter.Name}      TIME  {seconds / 60}:{seconds % 60:00}";
            endTint.color = won ? new Color(0.012f, 0.018f, 0.022f, 0f) : new Color(0.16f, 0.01f, 0.01f, 0f);
            endRoot.SetActive(true);
            endStart = Time.unscaledTime;
            AnimateEnd();
            UiTheme.Select(endRestart);
        }

        private void AnimateEnd()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - endStart) / 1.2f);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            barTop.sizeDelta = new Vector2(0f, 140f * ease);
            barBottom.sizeDelta = new Vector2(0f, 140f * ease);
            Color tint = endTint.color;
            tint.a = 0.82f * ease;
            endTint.color = tint;
            endContent.alpha = Mathf.Clamp01((Time.unscaledTime - endStart - 0.35f) / 0.8f);
        }

        private void RefreshObjective(bool flash)
        {
            if (!objectives)
            {
                objectiveText.text = string.Empty;
                stepText.text = string.Empty;
                return;
            }

            if (objectives.Current is { } step)
            {
                objectiveText.text = objectives.Note.Length == 0 ? step.Description
                    : $"{step.Description}\n<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Accent)}>{objectives.Note}</color>";
                stepText.text = $"{objectives.CurrentIndex + 1} / {objectives.StepCount}";
                survivalTotal = step.Kind == Config.ObjectiveSequence.Kind.Survive ? Mathf.Max(1f, step.Duration) : 0f;
            }
            else
            {
                objectiveText.text = "All objectives complete";
                stepText.text = $"{objectives.StepCount} / {objectives.StepCount}";
            }
            if (flash)
            {
                objectiveFlashStart = Time.unscaledTime;
                objectiveFlashPeak = 0.35f;
            }
            // Grow the panel to the wrapped description so long objectives never spill out.
            Canvas.ForceUpdateCanvases();
            objectivePanel.sizeDelta = new Vector2(objectivePanel.sizeDelta.x, 26f + objectiveText.preferredHeight);
        }

        private void UpdateObjectiveFlash()
        {
            float t = (Time.unscaledTime - objectiveFlashStart) / 1.2f;
            Color c = UiTheme.Accent;
            c.a = t is >= 0f and < 1f ? objectiveFlashPeak * (1f - t) : 0f;
            objectiveFlash.color = c;
        }

        private void UpdateTimer()
        {
            // The timer is the only polled value: it changes every frame.
            bool survive = objectives && objectives.Current is { Kind: Config.ObjectiveSequence.Kind.Survive };
            if (timerRoot.gameObject.activeSelf != survive)
                timerRoot.gameObject.SetActive(survive);
            if (!survive)
                return;
            HudFactory.SetFill(timerFill, survivalTotal > 0f ? objectives.TimeRemaining / survivalTotal : 0f);
            int seconds = Mathf.CeilToInt(objectives.TimeRemaining);
            if (seconds == shownSeconds)
                return;
            shownSeconds = seconds;
            timerText.text = $"EVACUATION IN  {seconds / 60}:{seconds % 60:00}";
            timerText.color = seconds <= 10 ? UiTheme.Danger : UiTheme.Accent;
        }

        // ---------- Actions ----------

        private void OpenSettings()
        {
            pauseMenu.gameObject.SetActive(false);
            settings.Open();
        }

        private void CloseSettings()
        {
            if (session.State != GameState.Paused)
                return;
            pauseMenu.gameObject.SetActive(true);
            UiTheme.Select(pauseSettings);
        }

        private void OpenControls()
        {
            pauseMenu.gameObject.SetActive(false);
            controls.Open();
        }

        private void CloseControls()
        {
            if (session.State != GameState.Paused)
                return;
            pauseMenu.gameObject.SetActive(true);
            UiTheme.Select(pauseControls);
        }

        private static ChapterInfo Describe(string scene) => scene switch
        {
            "ForgottenCity" => new ChapterInfo { Number = "CHAPTER I", Name = "FORGOTTEN CITY" },
            "SilentHospital" => new ChapterInfo { Number = "CHAPTER II", Name = "SILENT HOSPITAL" },
            "Awakening" => new ChapterInfo { Number = "CHAPTER III", Name = "AWAKENING" },
            "LastSignal" => new ChapterInfo { Number = "CHAPTER IV", Name = "THE LAST SIGNAL" },
            _ => new ChapterInfo { Number = "CHAPTER", Name = scene.ToUpperInvariant() }
        };

        // ---------- Layout ----------

        private void BuildLayout()
        {
            // Above the gameplay HUD so overlays cover it.
            UiTheme.SetupCanvas(gameObject, 200);
            Transform root = transform;

            RectTransform chromeRoot = UiTheme.Rect("Chrome", root);
            UiTheme.Stretch(chromeRoot);
            chrome = chromeRoot.gameObject.AddComponent<CanvasGroup>();
            chrome.blocksRaycasts = false;
            chrome.interactable = false;
            Transform playLayer = chromeRoot;
            if (gameObject.scene.name == "ForgottenCity")
            {
                // A dark plate keeps the text readable over the bright sky and grass.
                RectTransform plate = UiTheme.Rect("Controls", playLayer);
                UiTheme.Place(plate, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 180), new Vector2(720, 54));
                hintPanel = plate.gameObject.AddComponent<CanvasGroup>();
                Image back = plate.gameObject.AddComponent<Image>();
                back.color = new Color(0f, 0f, 0f, 0.55f);
                back.raycastTarget = false;
                controlHint = UiTheme.Label("Text", plate, "", 27, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Bold);
                UiTheme.Stretch(controlHint.rectTransform);
                controlHint.horizontalOverflow = HorizontalWrapMode.Overflow;
                controlHint.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
                plate.gameObject.SetActive(false);
                hintUntil = Time.time + 1.5f; // Wait for the opening fade.
            }

            // Marker over the axe or pistol: a small diamond with the name and distance above it.
            itemMarker = UiTheme.Rect("ItemMarker", playLayer);
            itemMarker.sizeDelta = new Vector2(16f, 16f);
            Image diamond = UiTheme.Fill("Diamond", itemMarker, UiTheme.Accent);
            diamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            itemMarkerText = UiTheme.Label("Text", itemMarker, "", 20, TextAnchor.LowerCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(itemMarkerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(200f, 56f));
            itemMarkerText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            itemMarker.gameObject.SetActive(false);

            // The same diamond, smaller and without a distance, over rounds nearby.
            ammoMarker = UiTheme.Rect("AmmoMarker", playLayer);
            ammoMarker.sizeDelta = new Vector2(10f, 10f);
            Image dot = UiTheme.Fill("Diamond", ammoMarker, UiTheme.Accent);
            dot.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Text rounds = UiTheme.Label("Text", ammoMarker, "AMMO", 16, TextAnchor.LowerCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(rounds.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(120f, 24f));
            rounds.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            ammoMarker.gameObject.SetActive(false);

            // Objective panel, top left; its height follows the description.
            RectTransform objective = UiTheme.Rect("ObjectivePanel", playLayer);
            objectivePanel = objective;
            UiTheme.Place(objective, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -44f), new Vector2(600f, 60f));
            Image objectiveBack = objective.gameObject.AddComponent<Image>();
            objectiveBack.color = new Color(0f, 0f, 0f, 0.34f);
            objectiveBack.raycastTarget = false;
            objectiveFlash = UiTheme.Fill("Flash", objective, Color.clear);
            Image accent = UiTheme.Fill("Accent", objective, UiTheme.Accent);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.offsetMax = new Vector2(3f, 0f);
            stepText = UiTheme.Label("Step", objective, "", 18, TextAnchor.UpperRight, UiTheme.Muted);
            UiTheme.Stretch(stepText.rectTransform, 22f, 16f, 0f, 16f);
            stepText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            objectiveText = UiTheme.Label("Objective", objective, "", 25, TextAnchor.UpperLeft, UiTheme.Text);
            UiTheme.Stretch(objectiveText.rectTransform, 20f, 84f, 12f, 12f);
            objectiveText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);

            // Survival timer, top centre.
            timerRoot = UiTheme.Rect("Timer", playLayer);
            UiTheme.Place(timerRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(520f, 80f));
            timerText = UiTheme.Label("Text", timerRoot, "", 38, TextAnchor.UpperCenter, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Stretch(timerText.rectTransform, 0f, 0f, 20f, 0f);
            timerText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            HudFactory.CreateBar("Bar", timerRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f),
                new Vector2(420f, 5f), new Color(1f, 1f, 1f, 0.15f), UiTheme.Accent, out timerFill);
            timerRoot.gameObject.SetActive(false);

            BuildPause(root);
            BuildEnd(root);
        }

        private void BuildPause(Transform root)
        {
            Image dim = UiTheme.Fill("Pause", root, new Color(0.01f, 0.015f, 0.02f, 0.72f));
            dim.raycastTarget = true;
            pauseRoot = dim.gameObject;
            Image band = UiTheme.Gradient("Band", pauseRoot.transform, new Color(0f, 0f, 0f, 0.85f), true);
            band.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            UiTheme.FadeOnOpen((RectTransform)pauseRoot.transform);

            pauseMenu = UiTheme.Rect("Menu", pauseRoot.transform);
            UiTheme.Stretch(pauseMenu);
            RectTransform title = UiTheme.Spaced("Title", pauseMenu, "PAUSED", 72, 0.2f, TextAnchor.MiddleLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(144f, -176f), new Vector2(900f, 96f));
            pauseChapter = UiTheme.Label("Chapter", pauseMenu, $"{chapter.Number}  ·  {chapter.Name}", 24, TextAnchor.UpperLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(pauseChapter.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(146f, -140f), new Vector2(800f, 34f));
            pauseObjective = UiTheme.Label("Objective", pauseMenu, "", 26, TextAnchor.UpperLeft, UiTheme.Idle);
            UiTheme.Place(pauseObjective.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(146f, -286f), new Vector2(640f, 124f));

            RectTransform column = UiTheme.Column("Buttons", pauseMenu, 6f);
            // Hung from the top like the objective above it, so a low, wide screen cannot push the two together.
            UiTheme.Place(column, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(112f, -450f), new Vector2(560f, 5 * 70f));
            resume = UiTheme.Button("Resume", column, "RESUME", () => session.Resume(), 36);
            restart = UiTheme.Button("Restart", column, "RESTART CHAPTER", () => session.Restart(), 36);
            pauseSettings = UiTheme.Button("Settings", column, "SETTINGS", OpenSettings, 36);
            pauseControls = UiTheme.Button("Controls", column, "CONTROLS", OpenControls, 36);
            pauseMainMenu = UiTheme.Button("MainMenu", column, "MAIN MENU", SceneFlow.ToMainMenu, 36);
            UiTheme.LinkVertical(resume, restart, pauseSettings, pauseControls, pauseMainMenu);
            UiTheme.FadeOnOpen(pauseMenu);

            Text hint = UiTheme.Label("Hint", pauseMenu, "Esc  resume     R  restart chapter", 20, TextAnchor.LowerLeft, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, Vector2.zero, Vector2.zero, new Vector2(146f, 70f), new Vector2(800f, 30f));

            settings = SettingsPanel.Create(pauseRoot.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(112f, -30f), CloseSettings);
            controls = ControlsPanel.Create(pauseRoot.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(112f, -30f), CloseControls);
            pauseRoot.SetActive(false);
        }

        private void BuildEnd(Transform root)
        {
            endTint = UiTheme.Fill("End", root, Color.clear);
            endTint.raycastTarget = true;
            endRoot = endTint.gameObject;
            barTop = UiTheme.Fill("BarTop", endRoot.transform, Color.black).rectTransform;
            barTop.anchorMin = new Vector2(0f, 1f);
            barTop.anchorMax = Vector2.one;
            barTop.pivot = new Vector2(0.5f, 1f);
            barTop.offsetMin = barTop.offsetMax = Vector2.zero;
            barBottom = UiTheme.Fill("BarBottom", endRoot.transform, Color.black).rectTransform;
            barBottom.anchorMin = Vector2.zero;
            barBottom.anchorMax = new Vector2(1f, 0f);
            barBottom.pivot = new Vector2(0.5f, 0f);
            barBottom.offsetMin = barBottom.offsetMax = Vector2.zero;

            RectTransform content = UiTheme.Rect("Content", endRoot.transform);
            UiTheme.Stretch(content);
            endContent = content.gameObject.AddComponent<CanvasGroup>();
            endTitle = UiTheme.Label("Title", content, "", 120, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(endTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1700f, 150f));
            endTitle.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(0f, -4f);
            Image rule = UiTheme.Fill("Rule", content, UiTheme.Accent);
            UiTheme.Place(rule.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 64f), new Vector2(120f, 3f));
            endLine = UiTheme.Label("Line", content, "", 32, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Italic);
            UiTheme.Place(endLine.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1400f, 50f));
            endStats = UiTheme.Label("Stats", content, "", 22, TextAnchor.MiddleCenter, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(endStats.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -28f), new Vector2(1400f, 34f));

            RectTransform column = UiTheme.Column("Buttons", content, 6f);
            UiTheme.Place(column, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(460f, 2 * 70f));
            endRestart = UiTheme.Button("Restart", column, "RESTART CHAPTER", () => session.Restart(), 34);
            endMainMenu = UiTheme.Button("MainMenu", column, "MAIN MENU", SceneFlow.ToMainMenu, 34);
            UiTheme.LinkVertical(endRestart, endMainMenu);
            Text hint = UiTheme.Label("Hint", content, "Enter  confirm     R  restart", 20, TextAnchor.MiddleCenter, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 160f), new Vector2(800f, 30f));
            endRoot.SetActive(false);
        }
    }
}
