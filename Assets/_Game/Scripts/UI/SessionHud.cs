using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Temporary functional UI for the game state and objectives, built from code. Shows the current objective,
    /// the survival timer and the Paused, Game Over and Victory overlays. Not the final TASK-U01 menus.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionHud : MonoBehaviour
    {
        [SerializeField] private GameSession session;
        [SerializeField] private ObjectiveSystem objectives;

        private Text objectiveText;
        private Text timerText;
        private GameObject overlay;
        private Text overlayTitle;
        private Text overlayHint;
        private int shownSeconds = -1;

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
            if (objectives)
            {
                objectives.StepStarted -= HandleStepStarted;
                objectives.AllCompleted -= HandleAllCompleted;
            }
        }

        // Snapshot after every Awake and Start so the first objective and state are shown.
        private void Start()
        {
            RefreshObjective();
            ShowState(session.State);
        }

        private void Update()
        {
            // The timer is the only polled value: it changes every frame.
            if (!objectives || objectives.Current is not { Kind: Config.ObjectiveSequence.Kind.Survive })
            {
                if (timerText.enabled)
                    timerText.enabled = false;
                return;
            }

            int seconds = Mathf.CeilToInt(objectives.TimeRemaining);
            if (seconds == shownSeconds && timerText.enabled)
                return;
            shownSeconds = seconds;
            timerText.enabled = true;
            timerText.text = $"EVACUATION IN {seconds / 60}:{seconds % 60:00}";
        }

        private void HandleStepStarted(int index) => RefreshObjective();
        private void HandleAllCompleted() => RefreshObjective();
        private void HandleStateChanged(GameState previous, GameState next) => ShowState(next);

        private void RefreshObjective()
        {
            if (!objectives)
            {
                objectiveText.text = string.Empty;
                return;
            }

            objectiveText.text = objectives.Current is { } step
                ? $"OBJECTIVE {objectives.CurrentIndex + 1}/{objectives.StepCount}: {step.Description}"
                : "ALL OBJECTIVES COMPLETE";
        }

        private void ShowState(GameState state)
        {
            switch (state)
            {
                case GameState.Paused:
                    SetOverlay("PAUSED", "Esc  resume      R  restart", new Color(0f, 0f, 0f, 0.6f));
                    break;
                case GameState.Lost:
                    SetOverlay("GAME OVER", "R  restart", new Color(0.35f, 0f, 0f, 0.65f));
                    break;
                case GameState.Won:
                    SetOverlay("SIGNAL RECEIVED - EVACUATED", "R  restart", new Color(0f, 0.2f, 0.1f, 0.65f));
                    break;
                default:
                    overlay.SetActive(false);
                    break;
            }
        }

        private void SetOverlay(string title, string hint, Color tint)
        {
            overlay.GetComponent<Image>().color = tint;
            overlayTitle.text = title;
            overlayHint.text = hint;
            overlay.SetActive(true);
        }

        private void BuildLayout()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Above the gameplay HUD so overlays cover it.
            canvas.sortingOrder = 200;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = transform;
            Vector2 top = new(0.5f, 1f);
            objectiveText = HudFactory.CreateText("Objective", root, top, top, new Vector2(0f, -30f),
                new Vector2(1200f, 40f), 28, TextAnchor.UpperCenter);
            timerText = HudFactory.CreateText("Timer", root, top, top, new Vector2(0f, -75f),
                new Vector2(600f, 50f), 40, TextAnchor.UpperCenter);
            timerText.color = new Color(1f, 0.75f, 0.3f);
            timerText.enabled = false;

            Vector2 centre = new(0.5f, 0.5f);
            Image dim = HudFactory.CreateImage("Overlay", root, centre, centre, Vector2.zero, Vector2.zero, Color.clear);
            RectTransform dimRect = dim.rectTransform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
            overlay = dim.gameObject;
            overlayTitle = HudFactory.CreateText("Title", overlay.transform, centre, centre, new Vector2(0f, 40f),
                new Vector2(1400f, 90f), 72, TextAnchor.MiddleCenter);
            overlayHint = HudFactory.CreateText("Hint", overlay.transform, centre, centre, new Vector2(0f, -50f),
                new Vector2(1000f, 50f), 32, TextAnchor.MiddleCenter);
            overlay.SetActive(false);
        }
    }
}
