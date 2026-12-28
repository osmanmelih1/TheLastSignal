#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Game;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    // Every page of the interface once, with a picture: does the text fit, can the pointer reach each button, do the keys lead round?
    public sealed partial class E2ERunner
    {
        private static Rect OnScreen(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        /// <summary>Text larger than its box, outside the picture, or a button the pointer cannot hit.</summary>
        private void JudgePage(string page, int buttons)
        {
            Canvas.ForceUpdateCanvases();
            var wrong = new List<string>(); int texts = 0; Rect screen = new(-1f, -1f, Screen.width + 2f, Screen.height + 2f);
            foreach (Text text in FindObjectsByType<Text>(FindObjectsSortMode.None))
            {
                if (text.canvas && text.canvas.rootCanvas.renderMode == RenderMode.WorldSpace) continue; // signs in the street
                if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text) || text.color.a < 0.05f || text.GetComponentsInParent<CanvasGroup>().Any(g => g.alpha < 0.05f)) continue;
                texts++; RectTransform box = text.rectTransform; Rect at = OnScreen(box);
                if (text.preferredHeight > box.rect.height + 2f) wrong.Add($"{text.name} {text.preferredHeight:F0} high in {box.rect.height:F0}");
                if (text.horizontalOverflow == HorizontalWrapMode.Overflow && text.preferredWidth > box.rect.width + 2f) wrong.Add($"{text.name} {text.preferredWidth:F0} wide in {box.rect.width:F0}");
                if (at.xMin < screen.xMin || at.yMin < screen.yMin || at.xMax > screen.xMax || at.yMax > screen.yMax) wrong.Add($"{text.name} outside {at}");
            }
            report.Check(texts > 0 && wrong.Count == 0, $"{page}: every text fits", wrong.Count == 0 ? $"{texts} texts" : string.Join("; ", wrong.Take(6)));
            var lost = new List<string>(); int found = 0; var hits = new List<RaycastResult>();
            foreach (Button button in FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (!button.isActiveAndEnabled || !button.interactable) continue;
                found++; hits.Clear();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = OnScreen((RectTransform)button.transform).center }, hits);
                if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button) lost.Add($"{button.name} behind {(hits.Count > 0 ? hits[0].gameObject.name : "nothing")}");
            }
            report.Check(found >= buttons && lost.Count == 0, $"{page}: the pointer reaches every button", lost.Count == 0 ? $"{found} buttons" : string.Join("; ", lost));
        }

        /// <summary>Only the chosen row is lit, also after pages were opened and closed.</summary>
        private void JudgeMark(string page)
        {
            var lit = FindObjectsByType<MenuItemVisual>(FindObjectsSortMode.None).Where(v => v.isActiveAndEnabled && v.IsSelected).ToList();
            report.Check(lit.Count == 1 && lit[0].gameObject == Selected, $"{page}: one row is lit, the chosen one", $"{string.Join(" ", lit.Select(v => v.name))}; chosen {SelectedName}");
        }

        private static void Click(Button button)
        {
            var pointer = new PointerEventData(EventSystem.current) { position = OnScreen((RectTransform)button.transform).center, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private IEnumerator Settle(float seconds = 0.8f)
        {
            float from = Time.unscaledTime; while (Time.unscaledTime - from < seconds) yield return null; // pages fade on the real clock
        }

        /// <summary>Scenario "perf-menu": real frame times of the main menu with its moving picture. Judges nothing.</summary>
        private IEnumerator PerfMenuScenario()
        {
            report.Info($"=== scenario perf-menu at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}");
            yield return LoadScene(SceneFlow.MainMenuScene);
            yield return Settle(2f);
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate; float capture = Time.captureDeltaTime;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 0f;
            yield return Settle(0.5f);
            var log = new FrameLog();
            for (float t = 0f; t < 8f; t += Time.unscaledDeltaTime) { log.Add(); yield return null; }
            report.Info(log.Report("main menu"));
            report.Check(log.Report("main menu").Length > 0, "the menu was measured");
            QualitySettings.vSyncCount = vsync; Application.targetFrameRate = limit; Time.captureDeltaTime = capture;
        }

        /// <summary>Scenario "menus": all pages of menu, pause, loading and both last screens.</summary>
        private IEnumerator MenusScenario()
        {
            report.Info($"=== scenario menus at {Screen.width}x{Screen.height}");
            yield return LoadScene(SceneFlow.MainMenuScene);
            var menu = FindFirstObjectByType<MainMenuController>();
            report.Check(menu && menu.MainPageOpen && Selected == menu.NewGameButton.gameObject, "the menu opens with New Game chosen", SelectedName);
            if (!menu) yield break;
            yield return Settle(1.5f); yield return Picture("menu-main"); JudgePage("main menu", 5);
            var round = new List<string>(); for (int i = 0; i < 6; i++) { round.Add(SelectedName); yield return Press(Key.DownArrow); }
            report.Check(round.Distinct().Count() == 5, "the arrow keys lead through all five entries", string.Join(" ", round), E2EEvidence.VirtualKey);
            foreach ((Button button, string page) in new[] { (menu.SettingsButton, "settings"), (menu.ControlsButton, "controls"), (menu.CreditsButton, "credits") })
            {
                Click(button); yield return Settle();
                report.Check(!menu.MainPageOpen, $"{page} opens with the pointer");
                yield return Picture("menu-" + page); JudgePage(page, 1);
                yield return Press(Key.Escape); yield return Settle(0.4f);
                report.Check(menu.MainPageOpen, $"Esc leaves {page}", SelectedName, E2EEvidence.VirtualKey);
                JudgeMark("main menu after " + page);
            }
            Click(menu.NewGameButton);
            float limit = Time.unscaledTime + 20f; while (Time.unscaledTime < limit && !FindFirstObjectByType<LoadingCard>()) yield return null;
            var card = FindFirstObjectByType<LoadingCard>(); bool seen = false;
            for (limit = Time.unscaledTime + 6f; card && !seen && Time.unscaledTime < limit;)
            {
                yield return null;
                if (!card || !card.TryGetComponent(out CanvasGroup group) || group.alpha < 0.9f) continue;
                seen = true; yield return Picture("loading");
                if (card) JudgePage("loading", 0);
            }
            report.Check(seen, "chapter name and tip while loading");
            limit = Time.unscaledTime + 60f; while (Time.unscaledTime < limit && (SceneFlow.IsTransitioning || !bot.Bind())) yield return null;
            yield return PassOpening();
            var session = FindFirstObjectByType<GameSession>(); var hud = FindFirstObjectByType<SessionHud>();
            yield return Settle(1f); yield return Picture("play");
            yield return Press(Key.Escape); yield return Settle();
            report.Check(session.State == GameState.Paused && hud.PauseMenuOpen && Time.timeScale == 0f && Cursor.visible, "Esc pauses", $"{session.State}, time {Time.timeScale}", E2EEvidence.VirtualKey);
            yield return Picture("pause"); JudgePage("pause", 5);
            Click(hud.SettingsButton); yield return Settle(); yield return Picture("pause-settings"); JudgePage("pause settings", 1); yield return Press(Key.Escape); yield return Settle(0.4f); JudgeMark("pause after settings");
            Click(hud.ControlsButton); yield return Settle(); yield return Picture("pause-controls"); JudgePage("pause controls", 1); yield return Press(Key.Escape); yield return Settle(0.4f); JudgeMark("pause after controls");
            Click(hud.ResumeButton); yield return Settle(0.4f);
            report.Check(session.IsPlaying && Time.timeScale == 1f && !Cursor.visible && InPlayersHands(out _), "the game goes on after the pause", $"{session.State}, time {Time.timeScale}");
            bot.Health.ApplyDamage(bot.Health.Maximum * 2); yield return Settle(3f);
            report.Check(session.State == GameState.Lost && hud.EndScreenOpen, "defeat screen", session.State.ToString());
            yield return Picture("lost"); JudgePage("defeat", 2);
            yield return Press(Key.R);
            limit = Time.unscaledTime + 40f; while (Time.unscaledTime < limit && (session || SceneFlow.IsTransitioning || !bot.Bind())) yield return null;
            yield return WaitFrames(30); session = FindFirstObjectByType<GameSession>();
            report.Check(session.IsPlaying && !(Opening && Opening.Now == Cinematics.OpeningCinematic.Part.Playing) && InPlayersHands(out _), "R begins the chapter again without the opening", session.State.ToString());
        }
    }
}
#endif
