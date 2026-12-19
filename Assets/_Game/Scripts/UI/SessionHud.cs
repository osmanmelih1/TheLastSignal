using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Chapter-level interface built from code: chapter title card with a fade from black, objective panel,
    /// survival timer, pause menu (Resume, Restart Chapter, Settings, Main Menu) and the cinematic Won and Lost
    /// screens (Restart Chapter, Main Menu). Restart keeps the chapter entry state; R still restarts from the
    /// pause and end screens.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionHud : MonoBehaviour
    {
        [SerializeField] private GameSession session;
        [SerializeField] private ObjectiveSystem objectives;
        [SerializeField, Min(0.5f)] private float titleCardSeconds = 4f;

        private struct ChapterInfo
        {
            public string Number, Name, Line;
        }

        private ChapterInfo chapter;
        private CanvasGroup chrome;
        private RectTransform objectivePanel;
        private Text objectiveTitle, objectiveText, stepText;
        private Image objectiveFlash;
        private RectTransform timerRoot;
        private Text timerText;
        private Image timerFill;
        private CanvasGroup titleCard;
        private Text titleNumber, titleName, titleLine;
        private float titleStart = -1f;
        private float objectiveFlashStart = -10f;

        private GameObject pauseRoot;
        private RectTransform pauseMenu;
        private Text pauseObjective;
        private SettingsPanel settings;
        private Button resume, restart, pauseSettings, pauseMainMenu;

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
        public Button MainMenuButton => pauseMainMenu;
        public Button EndRestartButton => endRestart;
        public Button EndMainMenuButton => endMainMenu;
        public string TitleCardText => titleName ? titleName.text : "";
        public bool TitleCardVisible => titleCard && titleCard.alpha > 0.01f;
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
            if (objectives)
            {
                objectives.StepStarted += HandleStepStarted;
                objectives.AllCompleted += HandleAllCompleted;
            }
        }

        private void OnDisable()
        {
            if (!session)
                return;
            session.StateChanged -= HandleStateChanged;
            session.UiHandlesEscape = false;
            if (objectives)
            {
                objectives.StepStarted -= HandleStepStarted;
                objectives.AllCompleted -= HandleAllCompleted;
            }
        }

        // Snapshot after every Awake and Start so the first objective and state are shown.
        private void Start()
        {
            RefreshObjective(false);
            ShowState(session.State);
            ScreenFader.FadeInFromBlack(1.4f);
            titleStart = Time.unscaledTime;
        }

        private void Update()
        {
            UpdateTitleCard();
            UpdateTimer();
            UpdateObjectiveFlash();
            if (EndScreenOpen)
                AnimateEnd();

            // Esc closes the settings page first; the session only toggles pause when no page is open.
            session.UiHandlesEscape = settings.IsOpen;
            if (settings.IsOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                settings.Close();
        }

        // ---------- State ----------

        private void HandleStepStarted(int index) => RefreshObjective(true);
        private void HandleAllCompleted() => RefreshObjective(true);
        private void HandleStateChanged(GameState previous, GameState next) => ShowState(next);

        private void ShowState(GameState state)
        {
            // Objective, timer and title card belong to play; the pause and end screens replace them.
            chrome.alpha = state == GameState.Playing ? 1f : 0f;
            pauseRoot.SetActive(state == GameState.Paused);
            if (state != GameState.Paused && settings.IsOpen)
                settings.Close();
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
                ? "The transmission went through. Evacuation is inbound."
                : $"Overrun in {System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(chapter.Name.ToLowerInvariant())}. The signal goes on without you.";
            int seconds = Mathf.FloorToInt(Time.timeSinceLevelLoad);
            endStats.text = $"{chapter.Number}  ·  {chapter.Name}      TIME  {seconds / 60}:{seconds % 60:00}";
            endTint.color = won ? new Color(0.02f, 0.06f, 0.07f, 0f) : new Color(0.16f, 0.01f, 0.01f, 0f);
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
                objectiveText.text = step.Description;
                stepText.text = $"{objectives.CurrentIndex + 1} / {objectives.StepCount}";
                survivalTotal = step.Kind == Config.ObjectiveSequence.Kind.Survive ? Mathf.Max(1f, step.Duration) : 0f;
            }
            else
            {
                objectiveText.text = "All objectives complete";
                stepText.text = $"{objectives.StepCount} / {objectives.StepCount}";
            }
            if (flash)
                objectiveFlashStart = Time.unscaledTime;
            // Grow the panel to the wrapped description so long objectives never spill out.
            Canvas.ForceUpdateCanvases();
            objectivePanel.sizeDelta = new Vector2(objectivePanel.sizeDelta.x, 58f + objectiveText.preferredHeight);
        }

        private void UpdateObjectiveFlash()
        {
            float t = (Time.unscaledTime - objectiveFlashStart) / 1.2f;
            Color c = UiTheme.Accent;
            c.a = t is >= 0f and < 1f ? 0.35f * (1f - t) : 0f;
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

        private void UpdateTitleCard()
        {
            if (titleStart < 0f)
                return;
            float t = Time.unscaledTime - titleStart;
            float alpha = t < 0.6f ? 0f : t < 1.4f ? (t - 0.6f) / 0.8f : t < titleCardSeconds ? 1f :
                1f - (t - titleCardSeconds) / 0.9f;
            titleCard.alpha = Mathf.Clamp01(alpha);
            if (t > titleCardSeconds + 1f)
            {
                titleCard.alpha = 0f;
                titleStart = -1f;
            }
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

        private static ChapterInfo Describe(string scene) => scene switch
        {
            "ForgottenCity" => new ChapterInfo { Number = "CHAPTER I", Name = "FORGOTTEN CITY", Line = "The streets remember every sound." },
            "SilentHospital" => new ChapterInfo { Number = "CHAPTER II", Name = "SILENT HOSPITAL", Line = "Something in the dark is listening." },
            "Awakening" => new ChapterInfo { Number = "CHAPTER III", Name = "AWAKENING", Line = "Bring the power back. Everything will hear it." },
            "LastSignal" => new ChapterInfo { Number = "CHAPTER IV", Name = "THE LAST SIGNAL", Line = "Transmit. Then hold the roof." },
            _ => new ChapterInfo { Number = "CHAPTER", Name = scene.ToUpperInvariant(), Line = "" }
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

            // Objective panel, top left; its height follows the description.
            RectTransform objective = UiTheme.Rect("ObjectivePanel", playLayer);
            objectivePanel = objective;
            UiTheme.Place(objective, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -44f), new Vector2(620f, 112f));
            Image objectiveBack = objective.gameObject.AddComponent<Image>();
            objectiveBack.color = new Color(0f, 0f, 0f, 0.38f);
            objectiveBack.raycastTarget = false;
            objectiveFlash = UiTheme.Fill("Flash", objective, Color.clear);
            Image accent = UiTheme.Fill("Accent", objective, UiTheme.Accent);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.offsetMax = new Vector2(4f, 0f);
            objectiveTitle = UiTheme.Label("Chapter", objective, $"{chapter.Number}  ·  {chapter.Name}", 18,
                TextAnchor.UpperLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Stretch(objectiveTitle.rectTransform, 22f, 90f, 0f, 12f);
            stepText = UiTheme.Label("Step", objective, "", 18, TextAnchor.UpperRight, UiTheme.Muted);
            UiTheme.Stretch(stepText.rectTransform, 22f, 18f, 0f, 12f);
            objectiveText = UiTheme.Label("Objective", objective, "", 25, TextAnchor.UpperLeft, UiTheme.Text);
            UiTheme.Stretch(objectiveText.rectTransform, 22f, 18f, 12f, 42f);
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

            // Chapter title card, lower centre.
            RectTransform card = UiTheme.Rect("TitleCard", playLayer);
            UiTheme.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1400f, 260f));
            titleCard = card.gameObject.AddComponent<CanvasGroup>();
            titleCard.blocksRaycasts = false;
            titleCard.interactable = false;
            titleNumber = UiTheme.Label("Number", card, chapter.Number, 26, TextAnchor.UpperCenter, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(titleNumber.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(1200f, 40f));
            titleName = UiTheme.Label("Name", card, chapter.Name, 96, TextAnchor.UpperCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(titleName.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(1400f, 120f));
            titleName.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(0f, -3f);
            Image titleRule = UiTheme.Fill("Rule", card, UiTheme.Accent);
            UiTheme.Place(titleRule.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -172f), new Vector2(90f, 3f));
            titleLine = UiTheme.Label("Line", card, chapter.Line, 28, TextAnchor.UpperCenter, UiTheme.Muted, FontStyle.Italic);
            UiTheme.Place(titleLine.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -192f), new Vector2(1200f, 44f));
            titleCard.alpha = 0f;

            BuildPause(root);
            BuildEnd(root);
        }

        private void BuildPause(Transform root)
        {
            Image dim = UiTheme.Fill("Pause", root, new Color(0.01f, 0.015f, 0.02f, 0.8f));
            dim.raycastTarget = true;
            pauseRoot = dim.gameObject;
            Image band = UiTheme.Fill("Band", pauseRoot.transform, new Color(0f, 0f, 0f, 0.6f));
            band.rectTransform.anchorMax = new Vector2(0.3f, 1f);
            Image bandFade = UiTheme.Gradient("BandFade", pauseRoot.transform, new Color(0f, 0f, 0f, 0.6f), true);
            bandFade.rectTransform.anchorMin = new Vector2(0.3f, 0f);
            bandFade.rectTransform.anchorMax = new Vector2(0.6f, 1f);

            pauseMenu = UiTheme.Rect("Menu", pauseRoot.transform);
            UiTheme.Stretch(pauseMenu);
            Text title = UiTheme.Label("Title", pauseMenu, "PAUSED", 92, TextAnchor.UpperLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(140f, -170f), new Vector2(800f, 110f));
            Text where = UiTheme.Label("Chapter", pauseMenu, $"{chapter.Number}  ·  {chapter.Name}", 24, TextAnchor.UpperLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(where.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(146f, -140f), new Vector2(800f, 34f));
            pauseObjective = UiTheme.Label("Objective", pauseMenu, "", 26, TextAnchor.UpperLeft, UiTheme.Muted, FontStyle.Italic);
            UiTheme.Place(pauseObjective.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(146f, -286f), new Vector2(640f, 80f));

            RectTransform column = UiTheme.Column("Buttons", pauseMenu, 6f);
            UiTheme.Place(column, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(112f, 90f), new Vector2(560f, 4 * 70f));
            resume = UiTheme.Button("Resume", column, "RESUME", () => session.Resume(), 36);
            restart = UiTheme.Button("Restart", column, "RESTART CHAPTER", () => session.Restart(), 36);
            pauseSettings = UiTheme.Button("Settings", column, "SETTINGS", OpenSettings, 36);
            pauseMainMenu = UiTheme.Button("MainMenu", column, "MAIN MENU", SceneFlow.ToMainMenu, 36);
            UiTheme.LinkVertical(resume, restart, pauseSettings, pauseMainMenu);

            Text hint = UiTheme.Label("Hint", pauseMenu, "Esc  resume     R  restart chapter", 20, TextAnchor.LowerLeft, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, Vector2.zero, Vector2.zero, new Vector2(146f, 70f), new Vector2(800f, 30f));

            settings = SettingsPanel.Create(pauseRoot.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(112f, -30f), CloseSettings);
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
