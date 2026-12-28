using TheLastSignal.Audio;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Main menu of the MainMenu scene: title, New Game, Settings, Controls, Credits and Quit, built from code over a
    /// slowly drifting picture of the game. New Game clears the carried chapter state. There is no save file, so there is no
    /// Continue: a chapter is repeated from the pause menu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] private Transform driftCamera;
        [SerializeField, Min(0f)] private float driftDegrees = 7f;
        [SerializeField, Min(1f)] private float driftPeriod = 70f;
        [Tooltip("A picture taken in the game. Without one the menu looks into the sky of the last chapter.")]
        [SerializeField] private Texture2D picture;

        private RectTransform mainPage;
        private RectTransform creditsPage;
        private CanvasGroup titleBlock;
        private SettingsPanel settings;
        private ControlsPanel controls;
        private Button newGame, settingsButton, controlsButton, credits, quit, creditsBack;
        private RectTransform[] signalBars;
        private RectTransform pictureView;
        private Quaternion baseRotation;

        public Button NewGameButton => newGame;
        public Button SettingsButton => settingsButton;
        public Button ControlsButton => controlsButton;
        public Button CreditsButton => credits;
        public Button QuitButton => quit;
        public SettingsPanel Settings => settings;
        public ControlsPanel Controls => controls;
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
            AnimatePicture();
            titleBlock.alpha = Mathf.MoveTowards(titleBlock.alpha, MainPageOpen ? 1f : 0f, Time.unscaledDeltaTime * 5f);

            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (settings.IsOpen) settings.Close();
                else if (controls.IsOpen) controls.Close();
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

        private void ShowControls()
        {
            mainPage.gameObject.SetActive(false);
            controls.Open();
        }

        // Attribution that the licences ask for. Full records: Docs/ASSET_REGISTRY.md and Docs/Licenses.
        private static readonly (string title, string author, string id)[] thirdParty =
        {
            ("9mm Pistol", "TORI106", "43bc09f5aace4346a8a2b6e1580fc03f"),
            ("Tactical First Aid Kit", "ruskoschey", "011c33c121284bc88bb765a85511dae1"),
            ("Old Filing Cabinet", "Mik Santos", "89729ff6718840d6a10e5ea20d6904ce"),
            ("Ammocans gameready animated PBR free", "Alexandr Chub", "4d14272e44bd4bb6898d91b223296606"),
            ("First Aid Kit", "vtomioka", "114f9961147a408a8b4af0a70a799221"),
            (".25 ammo box", "pavito", "06e8b2daf267410985a98081ce1379e4"),
            ("Realistic HD Northern red oak (18/138)", "PlantCatalog", "3bef4db57fd5492caccf4bb9059b05f2"),
            ("Old hospital bed (PBR|GR)", "tris.blend", "3b2ccb0cc5fc4dda8c929300ccd3d49c"),
            ("Fairheaven LT '80 - Low poly model", "Daniel Zhabotinsky", "e2678da920cc4be68dbc193727919ffb"),
            ("Shvan '92 - Low poly model", "Daniel Zhabotinsky", "09d718c9cf72401b8534d265a06a803f"),
            ("Riverside '88 - Low poly model", "Daniel Zhabotinsky", "8509a7f82665442592627940b7a1cfab"),
            ("Rusty Abandoned Truck with Interior - Game Ready", "Rashad Ibrahimli", "68f715c39c07464db59e099bb8dc2d4e"),
            ("Abandoned Generic Sedan 1 - Game Ready", "Rashad Ibrahimli", "6a2169dafc254f399387a679305bb1bf"),
            ("Crashed Abandoned Car - Game Ready", "Rashad Ibrahimli", "66ef51a84c9843dda53bf0b4b9020011"),
            ("Old Soviet backpack", "twilightfox", "old-soviet-backpack-bb89dfa7ec13478e85645497dfeafdcd")
        };

        private static string ThirdParty()
        {
            var text = new System.Text.StringBuilder();
            foreach ((string title, string author, string id) in thirdParty)
                text.Append($"\"{title}\" by {author}<color=#8B8F94>    sketchfab.com/3d-models/{id}</color>\n");
            return text.ToString();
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
            foreach (Button button in new[] { newGame, settingsButton, controlsButton, credits, quit })
                button.interactable = value;
        }

        // The picture breathes a little, slower than anything a player would notice as movement.
        private void AnimatePicture()
        {
            if (!pictureView) return;
            float phase = Time.unscaledTime * 2f * Mathf.PI / driftPeriod;
            pictureView.localScale = Vector3.one * (1.05f + 0.02f * Mathf.Sin(phase * 0.7f));
            pictureView.anchoredPosition = new Vector2(24f * Mathf.Sin(phase), 6f * Mathf.Cos(phase * 0.6f));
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

            if (picture)
            {
                RawImage view = UiTheme.Rect("Picture", root).gameObject.AddComponent<RawImage>();
                view.texture = picture;
                view.raycastTarget = false;
                pictureView = UiTheme.Stretch(view.rectTransform);
                // Fills the screen at every aspect ratio without stretching.
                var fit = view.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectRatio = picture.width / (float)picture.height;
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            }

            // Legibility: dark band on the left, darker floor.
            UiTheme.Stretch(UiTheme.Fill("ShadeAll", root, new Color(0.01f, 0.015f, 0.03f, 0.22f)).rectTransform);
            Image left = UiTheme.Gradient("ShadeLeft", root, new Color(0f, 0f, 0f, 0.88f), true);
            left.rectTransform.anchorMax = new Vector2(0.72f, 1f);
            Image floor = UiTheme.Gradient("ShadeFloor", root, new Color(0f, 0f, 0f, 0.6f), false);
            floor.rectTransform.anchorMax = new Vector2(1f, 0.45f);
            Image top = UiTheme.Fill("LetterboxTop", root, Color.black);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.offsetMin = new Vector2(0f, -54f);
            Image bottom = UiTheme.Fill("LetterboxBottom", root, Color.black);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottom.rectTransform.offsetMax = new Vector2(0f, 54f);

            // Title block. It leaves the screen while a page is open, so pages may use the width.
            titleBlock = UiTheme.Rect("TitleBlock", root).gameObject.AddComponent<CanvasGroup>();
            UiTheme.Stretch((RectTransform)titleBlock.transform);
            titleBlock.blocksRaycasts = false;
            Transform head = titleBlock.transform;
            RectTransform title = UiTheme.Spaced("Title", head, "THE LAST SIGNAL", 88, 0.2f, TextAnchor.MiddleLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(148f, -196f), new Vector2(1500f, 110f));
            RectTransform signal = UiTheme.Rect("Signal", head);
            UiTheme.Place(signal, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(150f, -338f), new Vector2(520f, 40f));
            signalBars = new RectTransform[64];
            for (int i = 0; i < signalBars.Length; i++)
            {
                Image bar = UiTheme.Rect("Bar" + i, signal).gameObject.AddComponent<Image>();
                bar.raycastTarget = false;
                bar.color = Color.Lerp(UiTheme.Accent, new Color(0.91f, 0.64f, 0.24f, 0.25f), Mathf.Abs(i - 32) / 32f);
                signalBars[i] = bar.rectTransform;
                UiTheme.Place(signalBars[i], new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(i * 8f + 2f, 0f), new Vector2(4f, 4f));
            }
            Text tagline = UiTheme.Label("Tagline", head, "The city went quiet. One transmitter still answers.", 27, TextAnchor.UpperLeft, UiTheme.Idle);
            UiTheme.Place(tagline.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, -376f), new Vector2(900f, 40f));
            tagline.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);

            // Main page.
            mainPage = UiTheme.Column("MainPage", root, 4f);
            UiTheme.Place(mainPage, Vector2.zero, Vector2.zero, new Vector2(116f, 146f), new Vector2(520f, 5 * 66f));
            newGame = UiTheme.Button("NewGame", mainPage, "NEW GAME", StartNewGame, 36, 62f);
            settingsButton = UiTheme.Button("Settings", mainPage, "SETTINGS", ShowSettings, 36, 62f);
            controlsButton = UiTheme.Button("Controls", mainPage, "CONTROLS", ShowControls, 36, 62f);
            credits = UiTheme.Button("Credits", mainPage, "CREDITS", ShowCredits, 36, 62f);
            quit = UiTheme.Button("Quit", mainPage, "QUIT", SceneFlow.Quit, 36, 62f);
            UiTheme.LinkVertical(newGame, settingsButton, controlsButton, credits, quit);
            UiTheme.FadeOnOpen(mainPage);

            // Settings page.
            settings = SettingsPanel.Create(root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-116f, 130f), ShowMain);

            controls = ControlsPanel.Create(root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-116f, 130f), ShowMain);

            // Credits page.
            creditsPage = UiTheme.Rect("CreditsPage", root);
            UiTheme.Place(creditsPage, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-116f, 130f), new Vector2(1160f, 896f));
            UiTheme.PanelFrame(creditsPage, "CREDITS");
            UiTheme.FadeOnOpen(creditsPage);
            Text body = UiTheme.Label("Body", creditsPage,
                "<size=30><b>Osman Melih Karadağ</b></size>    project setup, gameplay, integration, playtests\n" +
                "<size=30><b>Hayrunisa Öztürk</b></size>    level layouts, environments, characters, animation\n" +
                "<color=#E8A33D>BUILT WITH</color>    Unity 6.3 LTS  ·  Universal Render Pipeline  ·  Input System  ·  Cinemachine\n" +
                "<color=#E8A33D>PRODUCTION TOOLS</color>    Blender  ·  AI tools for code, assets and tests, listed in the README\n" +
                "<color=#E8A33D>SOUND</color>    Original, synthesised for this project, and CC0 recordings. Voices: Qwen3-TTS by Qwen, Apache-2.0\n" +
                "<color=#E8A33D>THIRD-PARTY WORKS</color>\n<size=15>Licensed under CC BY 4.0, creativecommons.org/licenses/by/4.0. All modified: simplified, " +
                "re-textured, damage and LODs added.\n" + ThirdParty() +
                "Characters and helicopter pilot: Microsoft Rocketbox, MIT License, © 2020 Microsoft.\n" +
                "Morgan: \"mindfront_male_trousers_1\" and \"mindfront_shoes_biker_boots_female\" by Mindfront, MakeHuman Community, CC BY 4.0, modified: reshaped, retopologised, repainted. " +
                "Face and expressions based on ICT-FaceKit, © 2020 USC Institute for Creative Technologies, MIT License. Base body: MakeHuman Community; T-shirt base: Margaret Toigo, CC0.\n" +
                "Player, Morgan, Runner and Listener movement: \"The 100STYLE Dataset\" by Ian Mason, Sebastian Starke, Taku Komura, CC BY 4.0. Retargeted by Daniel Holden, " +
                "github.com/orangeduck/100style-retarget. Modified: trimmed, looped, retargeted, adjusted. Also: Universal Animation Library 1 and 2 by Quaternius, Listener base body by MakeHuman Community, CC0.\n" +
                "Further textures and models are CC0 from Poly Haven, ambientCG and others. Enemy voices and Morgan's footsteps are edited CC0 recordings from OpenGameArt by " +
                "artisticdude, ianzazz, Ogrebane, rubberduck, AntumDeluge, Fantozzi and TinyWorlds.</size>",
                22, TextAnchor.UpperLeft, UiTheme.Text);
            UiTheme.Stretch(body.rectTransform, 40f, 40f, 88f, 108f);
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
