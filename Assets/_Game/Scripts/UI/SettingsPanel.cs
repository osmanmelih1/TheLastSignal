using System;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Settings page shared by the main menu and the pause menu: master, music and SFX volume and mouse
    /// sensitivity. Changes apply immediately; closing the page writes them to PlayerPrefs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPanel : MonoBehaviour
    {
        private Action onClosed;
        private Slider master, music, sfx, sensitivity;
        private Button back;

        public bool IsOpen => gameObject.activeSelf;
        public Slider MasterSlider => master;
        public Slider MusicSlider => music;
        public Slider SfxSlider => sfx;
        public Slider SensitivitySlider => sensitivity;
        public Button BackButton => back;

        public static SettingsPanel Create(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position,
            Action onClosed)
        {
            RectTransform root = UiTheme.Rect("SettingsPanel", parent);
            UiTheme.Place(root, anchor, pivot, position, new Vector2(860f, 560f));
            var panel = root.gameObject.AddComponent<SettingsPanel>();
            panel.onClosed = onClosed;
            panel.Build();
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
            master.SetValueWithoutNotify(GameSettings.MasterVolume);
            music.SetValueWithoutNotify(GameSettings.MusicVolume);
            sfx.SetValueWithoutNotify(GameSettings.SfxVolume);
            sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            master.onValueChanged.Invoke(master.value);
            music.onValueChanged.Invoke(music.value);
            sfx.onValueChanged.Invoke(sfx.value);
            sensitivity.onValueChanged.Invoke(sensitivity.value);
        }

        private void Build()
        {
            Image background = gameObject.AddComponent<Image>();
            background.color = UiTheme.Panel;
            Text title = UiTheme.Label("Title", transform, "SETTINGS", 40, TextAnchor.UpperLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -32f), new Vector2(600f, 50f));
            Image rule = UiTheme.Fill("Rule", transform, UiTheme.Accent);
            UiTheme.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -90f), new Vector2(64f, 3f));

            RectTransform column = UiTheme.Column("Rows", transform, 10f);
            UiTheme.Stretch(column, 20f, 20f, 30f, 120f);
            static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
            master = UiTheme.Slider("Master", column, "Master volume", 0f, 1f, GameSettings.MasterVolume, Percent,
                v => GameSettings.MasterVolume = v);
            music = UiTheme.Slider("Music", column, "Music volume", 0f, 1f, GameSettings.MusicVolume, Percent,
                v => GameSettings.MusicVolume = v);
            sfx = UiTheme.Slider("Sfx", column, "Effects volume", 0f, 1f, GameSettings.SfxVolume, Percent,
                v => GameSettings.SfxVolume = v);
            sensitivity = UiTheme.Slider("Sensitivity", column, "Mouse sensitivity", GameSettings.MinSensitivity,
                GameSettings.MaxSensitivity, GameSettings.MouseSensitivity, v => $"{v:0.00}x",
                v => GameSettings.MouseSensitivity = v);
            UiTheme.Place(UiTheme.Rect("Gap", column), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            column.GetChild(column.childCount - 1).gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            back = UiTheme.Button("Back", column, "Back", Close, 30, 58f);
            UiTheme.LinkVertical(master, music, sfx, sensitivity, back);

            Text hint = UiTheme.Label("Hint", transform, "↑↓ select    ←→ adjust    Esc back", 20, TextAnchor.LowerRight, UiTheme.Muted);
            UiTheme.Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 18f), new Vector2(600f, 30f));
        }
    }
}
