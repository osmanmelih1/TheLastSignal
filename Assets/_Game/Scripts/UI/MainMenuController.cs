using TheLastSignal.Audio;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Main menu of the MainMenu scene: title, New Game, Settings, Credits and Quit, built from code over a slowly
    /// drifting camera that looks at the LastSignal night sky. New Game clears the carried chapter state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] private Transform driftCamera;
        [SerializeField, Min(0f)] private float driftDegrees = 7f;
        [SerializeField, Min(1f)] private float driftPeriod = 70f;

        private RectTransform mainPage;
        private RectTransform creditsPage;
        private SettingsPanel settings;
        private Button newGame, settingsButton, credits, quit, creditsBack;
        private RectTransform[] signalBars;
        private Quaternion baseRotation;

        public Button NewGameButton => newGame;
        public Button SettingsButton => settingsButton;
        public Button CreditsButton => credits;
        public Button QuitButton => quit;
        public SettingsPanel Settings => settings;
        public bool CreditsOpen => creditsPage && creditsPage.gameObject.activeSelf;
        public bool MainPageOpen => mainPage && mainPage.gameObject.activeSelf;

        private void Awake()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (driftCamera)
                baseRotation = driftCamera.rotation;
            UiTheme.EnsureEventSystem();
            Build();
        }

        private void Start()
        {
            GameSettings.Apply();
            UiSounds.StartDrone();
            ScreenFader.FadeInFromBlack(1.2f);
            ShowMain();
        }

        private void OnDestroy() => UiSounds.StopDrone();

        private void Update()
        {
            if (driftCamera)
            {
                float phase = Time.unscaledTime * 2f * Mathf.PI / driftPeriod;
                driftCamera.rotation = baseRotation * Quaternion.Euler(Mathf.Sin(phase * 0.5f) * 1.2f,
                    Mathf.Sin(phase) * driftDegrees, 0f);
            }
            AnimateSignal();

            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (settings.IsOpen) settings.Close();
                else if (CreditsOpen) ShowMain();
            }
        }

        private void ShowMain()
        {
            creditsPage.gameObject.SetActive(false);
            mainPage.gameObject.SetActive(true);
            UiTheme.Select(newGame);
        }

        private void ShowSettings()
        {
            mainPage.gameObject.SetActive(false);
            settings.Open();
        }

        private void ShowCredits()
        {
            mainPage.gameObject.SetActive(false);
            creditsPage.gameObject.SetActive(true);
            UiTheme.Select(creditsBack);
        }

        private void StartNewGame()
        {
            SetInteractable(false);
            SceneFlow.NewGame();
        }

        private void SetInteractable(bool value)
        {
            foreach (Button button in new[] { newGame, settingsButton, credits, quit })
                button.interactable = value;
        }

        // A thin radio-signal trace under the title: bars breathe at slightly different rates.
        private void AnimateSignal()
        {
            float t = Time.unscaledTime;
            for (int i = 0; i < signalBars.Length; i++)
            {
                float x = i / (float)(signalBars.Length - 1);
                float burst = Mathf.Exp(-Mathf.Pow((x - Mathf.Repeat(t * 0.12f, 1.4f) + 0.2f) * 7f, 2f));
                float noise = Mathf.PerlinNoise(i * 0.37f, t * 1.7f);
                float height = 3f + 26f * burst * (0.4f + noise) + 5f * noise;
                signalBars[i].sizeDelta = new Vector2(4f, height);
            }
        }

        private void Build()
        {
            UiTheme.SetupCanvas(gameObject, 10);
            Transform root = transform;

            // Legibility: dark band on the left, darker floor, soft top fade.
            Image left = UiTheme.Fill("ShadeLeft", root, new Color(0f, 0f, 0f, 0.5f));
            left.rectTransform.anchorMax = new Vector2(0.3f, 1f);
            Image leftFade = UiTheme.Gradient("ShadeFade", root, new Color(0f, 0f, 0f, 0.5f), true);
            leftFade.rectTransform.anchorMin = new Vector2(0.3f, 0f);
            leftFade.rectTransform.anchorMax = new Vector2(0.75f, 1f);
            Image floor = UiTheme.Gradient("ShadeFloor", root, new Color(0f, 0f, 0f, 0.7f), false);
            floor.rectTransform.anchorMax = new Vector2(1f, 0.45f);
            Image top = UiTheme.Fill("LetterboxTop", root, Color.black);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.offsetMin = new Vector2(0f, -54f);
            Image bottom = UiTheme.Fill("LetterboxBottom", root, Color.black);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottom.rectTransform.offsetMax = new Vector2(0f, 54f);

            // Title block.
            Text kicker = UiTheme.Label("Kicker", root, "CORE EDITION", 22, TextAnchor.LowerLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, -170f), new Vector2(700f, 30f));
            Text title = UiTheme.Label("Title", root, "THE LAST\nSIGNAL", 128, TextAnchor.UpperLeft, UiTheme.Text, FontStyle.Bold);
            title.lineSpacing = 0.82f;
            UiTheme.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(142f, -206f), new Vector2(900f, 260f));
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(0f, -4f);

            RectTransform signal = UiTheme.Rect("Signal", root);
            UiTheme.Place(signal, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(150f, -548f), new Vector2(520f, 40f));
            signalBars = new RectTransform[64];
            for (int i = 0; i < signalBars.Length; i++)
            {
                Image bar = UiTheme.Rect("Bar" + i, signal).gameObject.AddComponent<Image>();
                bar.raycastTarget = false;
                bar.color = Color.Lerp(UiTheme.Accent, new Color(0.91f, 0.64f, 0.24f, 0.25f), Mathf.Abs(i - 32) / 32f);
                signalBars[i] = bar.rectTransform;
                UiTheme.Place(signalBars[i], new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(i * 8f + 2f, 0f), new Vector2(4f, 4f));
            }
            Text tagline = UiTheme.Label("Tagline", root, "The city went quiet. One transmitter still answers.", 26,
                TextAnchor.UpperLeft, UiTheme.Muted, FontStyle.Italic);
            UiTheme.Place(tagline.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, -474f), new Vector2(900f, 40f));

            // Main page.
            mainPage = UiTheme.Column("MainPage", root, 6f);
            UiTheme.Place(mainPage, Vector2.zero, Vector2.zero, new Vector2(116f, 150f), new Vector2(520f, 4 * 70f));
            newGame = UiTheme.Button("NewGame", mainPage, "NEW GAME", StartNewGame, 38, 64f);
            settingsButton = UiTheme.Button("Settings", mainPage, "SETTINGS", ShowSettings, 38, 64f);
            credits = UiTheme.Button("Credits", mainPage, "CREDITS", ShowCredits, 38, 64f);
            quit = UiTheme.Button("Quit", mainPage, "QUIT", SceneFlow.Quit, 38, 64f);
            UiTheme.LinkVertical(newGame, settingsButton, credits, quit);

            // Settings page.
            settings = SettingsPanel.Create(root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-116f, 130f), ShowMain);

            // Credits page.
            creditsPage = UiTheme.Rect("CreditsPage", root);
            UiTheme.Place(creditsPage, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-116f, 130f), new Vector2(860f, 640f));
            creditsPage.gameObject.AddComponent<Image>().color = UiTheme.Panel;
            Text creditsTitle = UiTheme.Label("Title", creditsPage, "CREDITS", 40, TextAnchor.UpperLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(creditsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -32f), new Vector2(600f, 50f));
            Text body = UiTheme.Label("Body", creditsPage,
                "<color=#E8A33D>DESIGN, CODE AND LEVELS</color>\nHayrunisa  ·  Osman\n\n" +
                "<color=#E8A33D>BUILT WITH</color>\nUnity 6.3 LTS  ·  Universal Render Pipeline  ·  Input System\n\n" +
                "<color=#E8A33D>AI-ASSISTED DEVELOPMENT</color>\nClaude Code  ·  Codex  ·  Antigravity\n(contributions recorded in Docs/AI_WORKFLOW.md)\n\n" +
                "<color=#8B8F94>Interface sounds and music are synthesised at runtime. No third-party assets.</color>",
                24, TextAnchor.UpperLeft, UiTheme.Text);
            body.lineSpacing = 1.05f;
            UiTheme.Stretch(body.rectTransform, 40f, 40f, 110f, 110f);
            RectTransform backRow = UiTheme.Column("BackRow", creditsPage, 0f);
            UiTheme.Place(backRow, Vector2.zero, Vector2.zero, new Vector2(20f, 24f), new Vector2(300f, 58f));
            creditsBack = UiTheme.Button("Back", backRow, "Back", ShowMain, 30, 58f);
            UiTheme.LinkVertical(creditsBack);
            creditsPage.gameObject.SetActive(false);

            Text footer = UiTheme.Label("Footer", root, "↑↓  select     Enter  confirm     Esc  back", 20, TextAnchor.MiddleRight, UiTheme.Muted);
            UiTheme.Place(footer.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 70f), new Vector2(800f, 30f));
            Text version = UiTheme.Label("Version", root, "v1.0-core  ·  Windows", 20, TextAnchor.MiddleLeft, UiTheme.Muted);
            UiTheme.Place(version.rectTransform, Vector2.zero, Vector2.zero, new Vector2(150f, 70f), new Vector2(500f, 30f));
        }
    }
}
