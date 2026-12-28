using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// The small frame rate line in the top left corner, off until the player switches on "Show FPS" in the settings. It lives
    /// beside the scenes, so it stays through menus, chapters and loading. It shows a number and accepts no input.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FpsCounter : MonoBehaviour
    {
        private const float Interval = 0.5f;

        private Canvas canvas;
        private Text line;
        private int frames, shown = -1;
        private float seconds;

        public bool Visible => canvas && canvas.enabled;
        public string Reading => line ? line.text : "";
        public static FpsCounter Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            if (Instance) return;
            var host = new GameObject("FpsCounter");
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<FpsCounter>();
        }

        private void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            line = UiTheme.Label("Fps", transform, "", 18, TextAnchor.UpperLeft, new Color(0.86f, 0.88f, 0.86f, 0.8f), FontStyle.Bold);
            UiTheme.Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(120f, 24f));
            line.raycastTarget = false;
            line.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            GameSettings.Changed += Follow;
            Follow();
        }

        private void OnDestroy() => GameSettings.Changed -= Follow;

        private void Follow()
        {
            canvas.enabled = GameSettings.ShowFps;
            enabled = GameSettings.ShowFps;
            frames = 0;
            seconds = 0f;
        }

        // Real frames over real time, so a pause or slow motion does not change what it says.
        private void Update()
        {
            frames++;
            seconds += Time.unscaledDeltaTime;
            if (seconds < Interval) return;
            int rate = Mathf.RoundToInt(frames / seconds);
            frames = 0;
            seconds = 0f;
            if (rate == shown) return;
            shown = rate;
            line.text = rate + " FPS";
        }
    }
}
