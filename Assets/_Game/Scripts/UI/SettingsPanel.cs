using System;
using TheLastSignal.Game;
using TheLastSignal.Story;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Shared audio, input and Windows display settings. Display changes persist immediately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPanel : MonoBehaviour
    {
        private Action onClosed;
        private Slider master, music, sfx, sensitivity;
        private Button back, mode, subtitles, language, fps;
        private Text modeValue, subtitlesValue, languageValue, fpsValue;
        private Slider resolution;
        private bool windowed;
        private System.Collections.Generic.List<Vector2Int> sizes;

        public bool IsOpen => gameObject.activeSelf;
        public Slider MasterSlider => master;
        public Slider MusicSlider => music;
        public Slider SfxSlider => sfx;
        public Slider SensitivitySlider => sensitivity;
        public Button BackButton => back;
        public Button FpsButton => fps;

        public static SettingsPanel Create(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position,
            Action onClosed)
        {
            RectTransform root = UiTheme.Rect("SettingsPanel", parent);
            UiTheme.Place(root, anchor, pivot, position, new Vector2(860f, 860f));
            var panel = root.gameObject.AddComponent<SettingsPanel>();
            panel.onClosed = onClosed;
            panel.Build();
            UiTheme.FadeOnOpen(root);
            root.gameObject.SetActive(false);
            return panel;
        }

        public void Open()
        {
            Refresh();
            gameObject.SetActive(true);
            UiTheme.Select(master);
        }

        public void Close()
        {
            if (!IsOpen)
                return;
            GameSettings.Save();
            gameObject.SetActive(false);
            onClosed?.Invoke();
        }

        private void Refresh()
        {
            windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            RefreshDisplay(new Vector2Int(Screen.width, Screen.height));
            ShowSubtitles();
            fpsValue.text = GameSettings.ShowFps ? "On" : "Off";
            master.SetValueWithoutNotify(GameSettings.MasterVolume);
            music.SetValueWithoutNotify(GameSettings.MusicVolume);
            sfx.SetValueWithoutNotify(GameSettings.SfxVolume);
            sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            master.onValueChanged.Invoke(master.value);
            music.onValueChanged.Invoke(music.value);
            sfx.onValueChanged.Invoke(sfx.value);
            sensitivity.onValueChanged.Invoke(sensitivity.value);
        }

        private void RefreshDisplay(Vector2Int selected)
        {
            sizes = DisplaySettings.Sizes(windowed);
            int index = sizes.IndexOf(selected);
            if (index < 0) index = sizes.Count - 1;
            modeValue.text = windowed ? "Windowed" : "Fullscreen Window";
            // Rebuilding the list must never apply an intermediate slider value.
            resolution.SetValueWithoutNotify(0);
            resolution.maxValue = sizes.Count - 1;
            resolution.SetValueWithoutNotify(index);
            resolution.transform.Find("Value").GetComponent<Text>().text = FormatSize(index);
        }

        private string FormatSize(float index)
        {
            if (sizes == null) return "";
            Vector2Int size = sizes[(int)index];
            return $"{size.x}×{size.y}";
        }

        // In one column with the values of the sliders.
        private static Text Value(Button row)
        {
            Text text = UiTheme.Label("Value", row.transform, "", 26, TextAnchor.MiddleRight, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Stretch(text.rectTransform, 330f, 24f);
            return text;
        }

        private void ToggleMode()
        {
            windowed = !windowed;
            RefreshDisplay(DisplaySettings.Desktop);
            DisplaySettings.Apply(windowed, sizes[(int)resolution.value]);
        }

        private void ToggleFps()
        {
            GameSettings.ShowFps = !GameSettings.ShowFps;
            GameSettings.Save();
            fpsValue.text = GameSettings.ShowFps ? "On" : "Off";
        }

        private void ToggleSubtitles()
        {
            DialogueOutput.Subtitles.Set(!DialogueOutput.Subtitles.Enabled);
            ShowSubtitles();
        }

        private void ToggleLanguage()
        {
            DialogueOutput.Subtitles.SetEnglish(!DialogueOutput.Subtitles.English);
            ShowSubtitles();
        }

        private void ShowSubtitles()
        {
            subtitlesValue.text = (DialogueOutput.Subtitles.Enabled ? "On" : "Off");
            languageValue.text = (DialogueOutput.Subtitles.English ? "English" : "Türkçe");
        }

        private void Build()
        {
            UiTheme.PanelFrame(transform, "SETTINGS");
            RectTransform column = UiTheme.Column("Rows", transform, 5f);
            UiTheme.Stretch(column, 20f, 20f, 30f, 120f);
            static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
            master = UiTheme.Slider("Master", column, "Master volume", 0f, 1f, GameSettings.MasterVolume, Percent,
                v => GameSettings.MasterVolume = v);
            music = UiTheme.Slider("Music", column, "Music volume", 0f, 1f, GameSettings.MusicVolume, Percent,
                v => GameSettings.MusicVolume = v);
            sfx = UiTheme.Slider("Sfx", column, "Effects volume", 0f, 1f, GameSettings.SfxVolume, Percent,
                v => GameSettings.SfxVolume = v);
            sensitivity = UiTheme.Slider("Sensitivity", column, "Mouse sensitivity", GameSettings.MinSensitivity,
                GameSettings.MaxSensitivity, GameSettings.MouseSensitivity, v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x",
                v => GameSettings.MouseSensitivity = v);
            mode = UiTheme.Button("DisplayMode", column, "Display mode", ToggleMode, 28);
            modeValue = Value(mode);
            resolution = UiTheme.Slider("Resolution", column, "Resolution", 0, 1, 0, FormatSize,
                index =>
                {
                    if (IsOpen) DisplaySettings.Apply(windowed, sizes[(int)index]);
                });
            resolution.wholeNumbers = true;
            Text size = resolution.transform.Find("Value").GetComponent<Text>();
            size.rectTransform.offsetMin = new Vector2(-140f, 0f);
            size.fontSize = 22;
            size.horizontalOverflow = HorizontalWrapMode.Overflow;
            subtitles = UiTheme.Button("Subtitles", column, "Subtitles", ToggleSubtitles, 28);
            subtitlesValue = Value(subtitles);
            language = UiTheme.Button("SubtitleLanguage", column, "Subtitle language", ToggleLanguage, 28);
            languageValue = Value(language);
            fps = UiTheme.Button("ShowFps", column, "Show FPS", ToggleFps, 28);
            fpsValue = Value(fps);
            UiTheme.Place(UiTheme.Rect("Gap", column), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            column.GetChild(column.childCount - 1).gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            back = UiTheme.Button("Back", column, "Back", Close, 30, 58f);
            UiTheme.LinkVertical(master, music, sfx, sensitivity, mode, resolution, subtitles, language, fps, back);

            Text hint = UiTheme.Label("Hint", transform, "↑↓ select    ←→ adjust    Esc back", 20, TextAnchor.LowerRight, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 18f), new Vector2(600f, 30f));
        }
    }
}
