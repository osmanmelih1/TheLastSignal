#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using TheLastSignal.Game;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        // Run display, quit, then display-restore on a Windows test profile.
        // The first run saves a window. The second leaves the profile at desktop fullscreen.
        private IEnumerator DisplayChecks(bool restore)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer)
            {
                Abort("display", "Windows standalone required");
                yield break;
            }

            Vector2Int desktop = DisplaySettings.Desktop;
            var sizes = DisplaySettings.Sizes(true);
            var window = new Vector2Int(1280, 720);
            if (!sizes.Contains(window)) window = sizes[0];
            int fps = Application.targetFrameRate;
            int vsync = QualitySettings.vSyncCount;
            int quality = QualitySettings.GetQualityLevel();
            float sensitivity = GameSettings.MouseSensitivity;

            // A window resize can generate a pointer-enter event under the desktop cursor.
            // Re-focus the display control before sending keys to the real UI module.
            IEnumerator Adjust(SettingsPanel panel, int steps)
            {
                var slider = panel.transform.Find("Rows/Resolution").GetComponent<Slider>();
                for (int i = 0; i < Mathf.Abs(steps); i++)
                {
                    if (Selected != slider.gameObject) UiTheme.Select(slider);
                    if (Selected != slider.gameObject)
                    {
                        Abort("resolution focus", SelectedName);
                        yield break;
                    }
                    yield return Press(steps > 0 ? Key.RightArrow : Key.LeftArrow);
                }
            }

            IEnumerator Capture(string label, bool windowed, Vector2Int size)
            {
                var mode = windowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
                bool Matches() => Screen.fullScreenMode == mode && Screen.width == size.x && Screen.height == size.y;
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!Matches() && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield return WaitFrames(12);
                report.Check(Matches(), label, $"{Screen.fullScreenMode} {Screen.width}x{Screen.height}, expected {mode} {size}, desktop {desktop}");
                string path = Path.GetFullPath(reportPath ?? DefaultReportPath()) + "-" + label + ".png";
                ScreenCapture.CaptureScreenshot(path);
                yield return WaitFrames(12);
            }

            float menuStart = Time.unscaledTime;
            yield return WaitReal(() => Time.unscaledTime - menuStart > 1.3f, 5f);
            yield return Capture("menu", restore, restore ? window : desktop);
            var menu = FindFirstObjectByType<MainMenuController>();
            if (!restore)
            {
                yield return Press(Key.DownArrow);
                yield return Press(Key.Enter);
                for (int i = 0; i < 4; i++) yield return Press(Key.DownArrow);
                report.Check(menu.Settings.IsOpen && SelectedName == "DisplayMode", "main mode selected", SelectedName, E2EEvidence.VirtualKey);
                yield return Capture("settings", false, desktop);
                yield return Press(Key.Enter);
                yield return Capture("window", true, sizes[^1]);
                UiTheme.Select(menu.Settings.transform.Find("Rows/DisplayMode").GetComponent<Button>());
                yield return Press(Key.DownArrow);
                var slider = menu.Settings.transform.Find("Rows/Resolution").GetComponent<Slider>();
                report.Check(Selected == slider.gameObject, "resolution selected", SelectedName, E2EEvidence.VirtualKey);
                int steps = sizes.Count - 1 - sizes.IndexOf(window);
                yield return Adjust(menu.Settings, -steps);
                yield return Capture("resolution", true, window);
                yield return Press(Key.Escape);
            }
            else
            {
                yield return Press(Key.Enter);
                yield return WaitForScene(SceneFlow.FirstChapter);
                yield return PassOpening();
                yield return WaitForTitle();
                yield return Capture("hud-window", true, window);
                yield return input.Tap(Key.Escape);
                yield return WaitFrames(8);
                yield return Press(Key.DownArrow);
                yield return Press(Key.DownArrow);
                yield return Press(Key.Enter);
                var hud = FindFirstObjectByType<SessionHud>();
                for (int i = 0; i < 4; i++) yield return Press(Key.DownArrow);
                report.Check(hud.Settings.IsOpen && SelectedName == "DisplayMode", "pause mode selected", SelectedName, E2EEvidence.VirtualKey);
                yield return Capture("pause", true, window);
                var compact = new Vector2Int(1024, 768);
                if (sizes.Contains(compact) && compact.x < window.x)
                {
                    yield return Press(Key.DownArrow);
                    int steps = sizes.IndexOf(window) - sizes.IndexOf(compact);
                    yield return Adjust(hud.Settings, -steps);
                    yield return Capture("pause-compact", true, compact);
                }
                UiTheme.Select(hud.Settings.transform.Find("Rows/DisplayMode").GetComponent<Button>());
                yield return Press(Key.Enter);
                yield return Capture("pause-full", false, desktop);
                yield return Press(Key.DownArrow);
                var fullSizes = DisplaySettings.Sizes(false);
                if (fullSizes.Count > 1)
                {
                    yield return Adjust(hud.Settings, -1);
                    yield return Capture("scaled", false, fullSizes[^2]);
                    yield return Adjust(hud.Settings, 1);
                }
                yield return Press(Key.Escape);
                yield return Press(Key.Escape);
                yield return Capture("hud-full", false, desktop);
                report.Check(FindFirstObjectByType<GameSession>().IsPlaying, "resume after resolution change");
            }
            report.Check(Mathf.Approximately(sensitivity, GameSettings.MouseSensitivity),
                "mouse sensitivity preserved", $"{sensitivity} -> {GameSettings.MouseSensitivity}");
            report.Check(fps == Application.targetFrameRate && vsync == QualitySettings.vSyncCount &&
                quality == QualitySettings.GetQualityLevel(), "frame and quality settings preserved",
                $"fps={fps}, vSync={vsync}, quality={quality}");
        }
    }
}
#endif
