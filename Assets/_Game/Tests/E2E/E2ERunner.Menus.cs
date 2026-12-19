#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    // Menu, settings, pause and end-screen coverage. Every menu action goes through the virtual keyboard and the
    // Input System UI module (VirtualKey); only test setup and cleanup use ApiProbe.
    public sealed partial class E2ERunner
    {
        private static GameObject Selected => EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        private static string SelectedName => Selected ? Selected.name : "none";

        private IEnumerator Press(Key key)
        {
            yield return input.Tap(key);
            yield return WaitFrames(3);
        }

        private IEnumerator WaitForScene(string name, int maxFrames = 900)
        {
            for (int i = 0; i < maxFrames && SceneManager.GetActiveScene().name != name; i++)
                yield return null;
            yield return WaitFrames(5);
        }

        /// <summary>From the first build scene: menu navigation, settings, credits, then New Game with a stale carry-over.</summary>
        private IEnumerator MainMenuToNewGame()
        {
            if (SceneManager.GetActiveScene().name != SceneFlow.MainMenuScene)
            {
                report.Intervention(E2EEvidence.ApiProbe, "load MainMenu (run not started from the first build scene)");
                yield return LoadScene(SceneFlow.MainMenuScene);
            }
            yield return WaitFrames(5);
            Scene active = SceneManager.GetActiveScene();
            report.Check(active.name == SceneFlow.MainMenuScene && active.buildIndex == 0, "MainMenu is the first build scene",
                $"{active.name} index {active.buildIndex}");
            var menu = FindFirstObjectByType<MainMenuController>();
            if (!menu)
            {
                Abort("main menu present", "no MainMenuController");
                yield break;
            }
            report.Check(menu.MainPageOpen && Selected == menu.NewGameButton.gameObject && menu.SettingsButton &&
                         menu.CreditsButton && menu.QuitButton && Cursor.visible && Cursor.lockState == CursorLockMode.None &&
                         Mathf.Approximately(Time.timeScale, 1f), "main menu ready",
                $"selected {SelectedName}, cursor {Cursor.lockState}/{Cursor.visible}");
            yield return MenuAudioChecks();

            // Settings page through the keyboard.
            float master = GameSettings.MasterVolume, music = GameSettings.MusicVolume, sfx = GameSettings.SfxVolume,
                sensitivity = GameSettings.MouseSensitivity;
            yield return Press(Key.DownArrow);
            report.Check(Selected == menu.SettingsButton.gameObject, "menu keyboard navigation", SelectedName, E2EEvidence.VirtualKey);
            yield return Press(Key.Enter);
            SettingsPanel panel = menu.Settings;
            report.Check(panel.IsOpen && !menu.MainPageOpen && Selected == panel.MasterSlider.gameObject, "settings opens from menu",
                SelectedName, E2EEvidence.VirtualKey);

            bool down = master > 0.5f;
            yield return Press(down ? Key.LeftArrow : Key.RightArrow);
            float expectedMaster = master + (down ? -0.1f : 0.1f);
            float decibels = float.NaN;
            bool mixer = GameSettings.Mixer && GameSettings.Mixer.GetFloat(GameSettings.MasterParameter, out decibels);
            report.Check(Mathf.Abs(GameSettings.MasterVolume - expectedMaster) < 0.002f && mixer &&
                         Mathf.Abs(decibels - GameSettings.ToDecibels(GameSettings.MasterVolume)) < 0.05f,
                "master volume drives AudioMixer", $"{master:F2} -> {GameSettings.MasterVolume:F2}, mixer {decibels:F1} dB",
                E2EEvidence.VirtualKey);

            for (int i = 0; i < 3; i++)
                yield return Press(Key.DownArrow);
            bool slower = sensitivity > 1.5f;
            float step = (GameSettings.MaxSensitivity - GameSettings.MinSensitivity) * 0.1f;
            yield return Press(slower ? Key.LeftArrow : Key.RightArrow);
            float expectedSensitivity = sensitivity + (slower ? -step : step);
            report.Check(Selected == panel.SensitivitySlider.gameObject &&
                         Mathf.Abs(GameSettings.MouseSensitivity - expectedSensitivity) < 0.002f, "mouse sensitivity setting",
                $"{sensitivity:F2} -> {GameSettings.MouseSensitivity:F2}", E2EEvidence.VirtualKey);

            yield return Press(Key.Escape);
            bool saved = Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.MasterKey, -1f), GameSettings.MasterVolume) &&
                         Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.SensitivityKey, -1f), GameSettings.MouseSensitivity);
            report.Check(!panel.IsOpen && menu.MainPageOpen && Selected == menu.NewGameButton.gameObject && saved,
                "settings close with Esc and persist", $"selected {SelectedName}, saved {saved}", E2EEvidence.VirtualKey);
            report.Intervention(E2EEvidence.ApiProbe, "restore the player's original settings");
            GameSettings.MasterVolume = master;
            GameSettings.MusicVolume = music;
            GameSettings.SfxVolume = sfx;
            GameSettings.MouseSensitivity = sensitivity;
            GameSettings.Save();

            // Credits page.
            yield return Press(Key.DownArrow);
            yield return Press(Key.DownArrow);
            report.Check(Selected == menu.CreditsButton.gameObject, "credits selected", SelectedName, E2EEvidence.VirtualKey);
            yield return Press(Key.Enter);
            bool creditsOpen = menu.CreditsOpen && !menu.MainPageOpen;
            yield return Press(Key.Escape);
            report.Check(creditsOpen && menu.MainPageOpen && !menu.CreditsOpen && Selected == menu.NewGameButton.gameObject,
                "credits open and close", $"opened {creditsOpen}, selected {SelectedName}", E2EEvidence.VirtualKey);

            // New Game must forget a carried state left by an earlier session.
            report.Intervention(E2EEvidence.ApiProbe, "store a stale carry-over before New Game");
            var stale = new GameObject("StaleState");
            Health health = stale.AddComponent<Health>();
            Inventory inventory = stale.AddComponent<Inventory>();
            inventory.TryAddQuestItem("fuse");
            ChapterCarryOver.Store(SceneFlow.FirstChapter, PlayerSnapshot.Capture(health, inventory));
            Destroy(stale);
            yield return Press(Key.Enter);
            report.Check(SceneFlow.IsTransitioning || SceneManager.GetActiveScene().name == SceneFlow.FirstChapter,
                "New Game starts the transition", SceneManager.GetActiveScene().name, E2EEvidence.VirtualKey);
            yield return WaitForScene(SceneFlow.FirstChapter);
            GameObject player = GameObject.FindWithTag("Player");
            Inventory fresh = player ? player.GetComponent<Inventory>() : null;
            report.Check(SceneManager.GetActiveScene().name == SceneFlow.FirstChapter && !ChapterCarryOver.HasState && fresh &&
                         !fresh.HasWeapon && fresh.QuestItemCount == 0, "New Game clears carry-over",
                fresh ? $"weapon={fresh.HasWeapon} ammo={fresh.Ammo} items={fresh.QuestItemCount}" : "no player");
        }

        /// <summary>Title card and HUD values on chapter entry.</summary>
        private void CheckChapterInterface(string scene)
        {
            var hud = FindFirstObjectByType<SessionHud>();
            var gameHud = FindFirstObjectByType<SandboxHud>();
            string title = scene switch
            {
                "ForgottenCity" => "FORGOTTEN CITY",
                "SilentHospital" => "SILENT HOSPITAL",
                "Awakening" => "AWAKENING",
                "LastSignal" => "THE LAST SIGNAL",
                _ => scene
            };
            string ammo = bot.Inventory.HasWeapon ? bot.Inventory.Ammo.ToString() : "--";
            report.Check(hud && gameHud && hud.TitleCardText == title && gameHud.HealthDisplay == bot.Health.Current.ToString() &&
                         gameHud.AmmoDisplay == ammo && gameHud.Visible && hud.ObjectiveText.Length > 0,
                "chapter title card and HUD",
                hud && gameHud ? $"'{hud.TitleCardText}', hp {gameHud.HealthDisplay}, ammo {gameHud.AmmoDisplay}" : "missing HUD");
        }

        /// <summary>Called while paused: menu focus, settings page and Esc order. Leaves the game paused.</summary>
        private IEnumerator PauseMenuChecks(GameSession session)
        {
            var hud = FindFirstObjectByType<SessionHud>();
            var gameHud = FindFirstObjectByType<SandboxHud>();
            if (!hud)
            {
                report.Fail("pause menu", "no SessionHud");
                yield break;
            }
            report.Check(hud.PauseMenuOpen && Selected == hud.ResumeButton.gameObject && Cursor.visible &&
                         Cursor.lockState == CursorLockMode.None && gameHud && !gameHud.Visible, "pause menu open",
                $"selected {SelectedName}, cursor {Cursor.lockState}/{Cursor.visible}", E2EEvidence.VirtualKey);
            PauseAudioCheck();
            yield return Press(Key.DownArrow);
            yield return Press(Key.DownArrow);
            report.Check(Selected == hud.SettingsButton.gameObject, "pause menu navigation", SelectedName, E2EEvidence.VirtualKey);
            yield return Press(Key.Enter);
            report.Check(hud.Settings.IsOpen && !hud.PauseMenuOpen && Selected == hud.Settings.MasterSlider.gameObject,
                "pause settings opens", SelectedName, E2EEvidence.VirtualKey);
            yield return Press(Key.Escape);
            report.Check(!hud.Settings.IsOpen && session.State == GameState.Paused && hud.PauseMenuOpen &&
                         Selected == hud.SettingsButton.gameObject, "Esc closes settings before resuming",
                $"{session.State}, selected {SelectedName}", E2EEvidence.VirtualKey);
        }

        private void CheckResumed()
        {
            var gameHud = FindFirstObjectByType<SandboxHud>();
            report.Check(gameHud && gameHud.Visible && Selected == null && Cursor.lockState == CursorLockMode.Locked &&
                         !Cursor.visible, "resume restores cursor lock and HUD",
                $"cursor {Cursor.lockState}/{Cursor.visible}, selected {SelectedName}");
            ResumeAudioCheck();
        }

        private void CheckEndScreen(bool won)
        {
            var hud = FindFirstObjectByType<SessionHud>();
            var gameHud = FindFirstObjectByType<SandboxHud>();
            string title = won ? "SIGNAL RECEIVED" : "SIGNAL LOST";
            report.Check(hud && hud.EndScreenOpen && hud.EndTitle == title && Selected == hud.EndRestartButton.gameObject &&
                         hud.EndMainMenuButton && gameHud && !gameHud.Visible && Cursor.visible,
                won ? "victory screen" : "defeat screen", hud ? $"'{hud.EndTitle}', selected {SelectedName}" : "no SessionHud");
            if (won)
                report.Check(gameHud && gameHud.HitmarkersShown > 0 && gameHud.NotificationsShown > 0, "hitmarker and notifications shown",
                    gameHud ? $"hitmarkers {gameHud.HitmarkersShown}, notifications {gameHud.NotificationsShown}" : "no HUD");
            EndAudioCheck(won);
        }

        /// <summary>Pause, choose Main Menu with the keyboard and land in the menu with play state reset.</summary>
        private IEnumerator PauseToMainMenu()
        {
            var session = FindFirstObjectByType<GameSession>();
            var hud = FindFirstObjectByType<SessionHud>();
            yield return Press(Key.Escape);
            if (!session || session.State != GameState.Paused || !hud)
            {
                report.Fail("pause before main menu", session ? session.State.ToString() : "no session");
                yield break;
            }
            for (int i = 0; i < 3; i++)
                yield return Press(Key.DownArrow);
            report.Check(Selected == hud.MainMenuButton.gameObject, "Main Menu selected in pause", SelectedName, E2EEvidence.VirtualKey);
            yield return Press(Key.Enter);
            yield return WaitForScene(SceneFlow.MainMenuScene);
            var menu = FindFirstObjectByType<MainMenuController>();
            report.Check(SceneManager.GetActiveScene().name == SceneFlow.MainMenuScene && menu && menu.MainPageOpen &&
                         Mathf.Approximately(Time.timeScale, 1f) && !AudioListener.pause && Cursor.visible &&
                         Cursor.lockState == CursorLockMode.None, "pause Main Menu returns to menu",
                $"{SceneManager.GetActiveScene().name}, timeScale {Time.timeScale}, cursor {Cursor.lockState}/{Cursor.visible}",
                E2EEvidence.VirtualKey);
            yield return MenuReturnAudioCheck();
        }
    }
}
#endif
