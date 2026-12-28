using System;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// The keys of the game on one page, for the main menu and the pause menu. The keys are those of the action map
    /// "Player" in InputSystem_Actions and of the few that are read directly; they cannot be changed in the game.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ControlsPanel : MonoBehaviour
    {
        private static readonly (string heading, (string key, string use)[] rows)[] Groups =
        {
            ("MOVEMENT", new[]
            {
                ("W A S D", "Move"), ("Mouse", "Look"), ("Left Shift", "Sprint (loud)"), ("C", "Crouch, stand up"), ("Space", "Jump"),
                ("Left Ctrl", "Hold to look around")
            }),
            ("COMBAT", new[]
            {
                ("Right mouse", "Aim"), ("Left mouse", "Fire, swing the axe"), ("R", "Reload"), ("G", "Throw a bottle"), ("H", "Use a first aid kit")
            }),
            ("EQUIPMENT", new[]
            {
                ("E", "Hold to take, open, use"), ("1", "Axe on, off"), ("2", "Pistol on, off"), ("Q", "Last used item"), ("Tab", "Hold for the wheel")
            }),
            ("GAME", new[]
            {
                ("Esc", "Pause, back"), ("X", "Skip a cinematic"), ("Backspace", "Leave radio or ladder"), ("R", "Restart, while paused")
            })
        };

        private Action onClosed;
        private Button back;

        public bool IsOpen => gameObject.activeSelf;
        public Button BackButton => back;

        public static ControlsPanel Create(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Action onClosed)
        {
            RectTransform root = UiTheme.Rect("ControlsPanel", parent);
            UiTheme.Place(root, anchor, pivot, position, new Vector2(1000f, 764f));
            var panel = root.gameObject.AddComponent<ControlsPanel>();
            panel.onClosed = onClosed;
            panel.Build();
            UiTheme.FadeOnOpen(root);
            root.gameObject.SetActive(false);
            return panel;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            UiTheme.Select(back);
        }

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            onClosed?.Invoke();
        }

        private void Build()
        {
            UiTheme.PanelFrame(transform, "CONTROLS");
            for (int g = 0; g < Groups.Length; g++)
            {
                (string heading, (string key, string use)[] rows) = Groups[g];
                float x = g % 2 == 0 ? 44f : 520f, y = g < 2 ? -128f : -412f;
                Text head = UiTheme.Label(heading, transform, heading, 20, TextAnchor.UpperLeft, UiTheme.Accent, FontStyle.Bold);
                UiTheme.Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(430f, 28f));
                for (int i = 0; i < rows.Length; i++)
                {
                    float row = y - 38f - 36f * i;
                    Text key = UiTheme.Label("Key", transform, rows[i].key, 23, TextAnchor.UpperLeft, UiTheme.Text, FontStyle.Bold);
                    UiTheme.Place(key.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, row), new Vector2(150f, 32f));
                    Text use = UiTheme.Label("Use", transform, rows[i].use, 23, TextAnchor.UpperLeft, UiTheme.Idle);
                    UiTheme.Place(use.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 150f, row), new Vector2(300f, 32f));
                }
            }
            RectTransform row0 = UiTheme.Column("BackRow", transform, 0f);
            UiTheme.Place(row0, Vector2.zero, Vector2.zero, new Vector2(20f, 24f), new Vector2(300f, 58f));
            back = UiTheme.Button("Back", row0, "Back", Close, 30, 58f);
            UiTheme.LinkVertical(back);
        }
    }
}
