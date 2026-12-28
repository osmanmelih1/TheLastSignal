#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        private static DeveloperPanel Dev => DeveloperPanel.Instance;

        private IEnumerator DevShortcut()
        {
            input.Hold(Key.LeftCtrl, Key.LeftShift);
            yield return null;
            input.Hold(Key.LeftCtrl, Key.LeftShift, Key.F10);
            yield return null;
            input.Hold();
            yield return WaitFrames(2);
        }

        private IEnumerator DevClick(Button button)
        {
            var corners = new Vector3[4];
            ((RectTransform)button.transform).GetWorldCorners(corners);
            yield return input.ClickAt((corners[0] + corners[2]) * 0.5f);
            yield return WaitFrames(2);
        }

        private IEnumerator DevJump(int index, string from)
        {
            DeveloperPanel.Jump jump = DeveloperPanel.Jumps[index];
            if (!Dev.IsOpen) yield return DevShortcut();
            int before = sceneLoads;
            yield return DevClick(Dev.JumpButton(index));
            report.Check(!Dev.IsOpen && SceneFlow.IsTransitioning && !Dev.JumpTo(0), $"jump to {jump.Scene} starts once {from}", "",
                E2EEvidence.VirtualAction);
            // The scene may be the same one, so wait for the load and not for the name.
            float start = Time.unscaledTime;
            while ((sceneLoads == before || SceneFlow.IsTransitioning) && Time.unscaledTime - start < 20f) yield return null;
            yield return WaitFrames(5);
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var session = FindFirstObjectByType<GameSession>();
            bool ready = sceneLoads == before + 1 && SceneManager.GetActiveScene().name == jump.Scene && SceneManager.loadedSceneCount == 1 &&
                bot.Bind() && objectives && session;
            report.Check(ready && objectives.CurrentIndex == 0 && session.IsPlaying && Time.timeScale == 1f && !AudioListener.pause &&
                WorldState.CommittedCount == 0 && WorldState.PendingCount == 0 && ChapterStreamer.Current == jump.Scene,
                $"{jump.Scene} starts at its first objective in a fresh world {from}",
                $"active {SceneManager.GetActiveScene().name}, loads {sceneLoads - before}, step {(objectives ? objectives.CurrentIndex : -1)}");
            if (!ready)
            {
                Abort("jump to " + jump.Scene, "scene, player or session missing");
                yield break;
            }
            string expected = jump.Loadout == null
                ? "hp=100 ammo=0 loaded=0 kits=0 bottles=0 weapon=False axe=False equipped=None items=[]"
                : E2EPlayerBot.Describe(jump.Loadout());
            string state = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            report.Check(state == expected, $"{jump.Scene} starts with its equipment {from}", state);
            yield return WaitReal(() => Sound && Sound.MusicPlaying && Sound.CalmClip == jump.Scene + "Calm", AudioTimeout);
            report.Check(Sound && Sound.MusicPlaying && Sound.CalmClip == jump.Scene + "Calm", $"{jump.Scene} plays its own music {from}",
                Sound ? Sound.CalmClip : "no AudioDirector");
            Vector3 spawn = session.PlayerSpawn.position;
            report.Check(Vector3.Distance(spawn, bot.Position) < 1.5f, $"{jump.Scene} starts at its entrance {from}",
                $"{Vector3.Distance(spawn, bot.Position):F2} m");
        }

        /// <summary>Scenario "developer": shortcut, jumps, supplies, weapons, immunity, and that none of it outlives its use.</summary>
        private IEnumerator DeveloperScenario()
        {
            report.Info($"=== scenario developer: developer panel at {Screen.width}x{Screen.height}");
            string settings = $"{GameSettings.MasterVolume} {GameSettings.MusicVolume} {GameSettings.SfxVolume} {GameSettings.MouseSensitivity}";
            yield return LoadScene(SceneFlow.MainMenuScene);
            yield return input.Tap(Key.F10);
            input.Hold(Key.LeftCtrl);
            yield return null;
            input.Hold(Key.LeftCtrl, Key.F10);
            yield return null;
            input.Hold();
            yield return WaitFrames(2);
            report.Check(Dev && !Dev.IsOpen, "F10 and Ctrl+F10 do nothing", "", E2EEvidence.VirtualKey);
            yield return DevShortcut();
            report.Check(Dev.IsOpen && !Dev.RefillButton.interactable && !Dev.WeaponsButton.interactable && !Dev.Refill() && !Dev.GiveWeapons(),
                "panel opens in the main menu, without a player to supply", "", E2EEvidence.VirtualKey);

            // ---------- chapter I: weapons and the objective that asks for them
            yield return DevJump(0, "from the menu");
            if (aborted) yield break;
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            string fresh = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            yield return DevShortcut();
            report.Check(Dev.IsOpen && session.State == GameState.Paused && Cursor.lockState != CursorLockMode.Locked, "panel pauses the game and frees the cursor",
                session.State.ToString(), E2EEvidence.VirtualKey);
            yield return WaitReal(() => Dev.StatusText.Contains("FPS"), 3f);
            report.Check(Dev.StatusText.Contains("FPS") && Dev.StatusText.Contains("ForgottenCity") && Dev.StatusText.Contains(objectives.Current.Value.Id),
                "panel shows frame rate, chapter and objective", Dev.StatusText.Replace("\n", " | "));
            report.Check(FitsScreen(Dev.Plate) && InsideParents(Dev.Plate), "panel fits the screen", $"{Screen.width}x{Screen.height}");
            yield return Picture("developer-panel");
            yield return DevClick(Dev.WeaponsButton);
            report.Check(bot.Inventory.HasAxe && bot.Inventory.HasWeapon && bot.Inventory.Loaded == bot.Inventory.MagazineCapacity &&
                objectives.CurrentIndex == 0, "axe and loaded pistol without skipping the current objective",
                E2EPlayerBot.Describe(bot.Health, bot.Inventory), E2EEvidence.VirtualAction);
            report.Check(!Dev.GiveWeapons() && Dev.IsOpen, "weapons are given once", "", E2EEvidence.ApiProbe);
            yield return DevShortcut();
            yield return WaitFrames(2);
            report.Check(!Dev.IsOpen && session.IsPlaying && Time.timeScale == 1f && bot.Camera.HasControl, "shortcut closes the panel and the game goes on",
                session.State.ToString(), E2EEvidence.VirtualKey);
            report.Intervention(E2EEvidence.ApiProbe, "complete the movement step to reach the axe step");
            objectives.Report("fc_tut_move");
            report.Check(objectives.Current is { Id: "fc_tut_run" }, "a given axe counts for the axe step", objectives.Current?.Id);
            yield return input.Tap(Key.Escape); // R restarts from the pause only
            yield return RestartAndCheck(session, fresh, "after the panel gave weapons");
            if (aborted) yield break;

            // ---------- chapter II: supplies
            yield return DevJump(1, "from play");
            if (aborted) yield break;
            string loadout = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            session = FindFirstObjectByType<GameSession>();
            bot.Health.ApplyDamage(60);
            bot.Inventory.TrySpendBottle();
            yield return DevShortcut();
            yield return DevClick(Dev.RefillButton);
            Inventory bag = bot.Inventory;
            report.Check(bot.Health.Current == bot.Health.Maximum && bag.Ammo == bag.AmmoCapacity && bag.HealthKits == bag.KitCapacity &&
                bag.Bottles == bag.BottleCapacity, "refill fills everything to its limit", E2EPlayerBot.Describe(bot.Health, bag), E2EEvidence.VirtualAction);
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(2);
            report.Check(!Dev.IsOpen && session.IsPlaying, "Esc resumes the game and closes the panel", session.State.ToString(), E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Escape);
            yield return RestartAndCheck(session, loadout, "after a refill");
            if (aborted) yield break;

            // ---------- chapter III: immunity
            yield return DevJump(2, "from play");
            if (aborted) yield break;
            loadout = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            session = FindFirstObjectByType<GameSession>();
            yield return DevShortcut();
            yield return DevClick(Dev.ImmunityButton);
            yield return DevClick(Dev.CloseButton);
            bool hurt = bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            report.Check(!Dev.IsOpen && Dev.IsImmune && !hurt && bot.Health.Current == bot.Health.Maximum && session.IsPlaying && Dev.StripVisible,
                "immunity refuses lethal damage and stays marked on the screen", $"hp {bot.Health.Current}", E2EEvidence.ApiProbe);
            yield return WaitSeconds(0.5f);
            yield return Picture("developer-immune");
            yield return input.Tap(Key.Escape);
            yield return RestartAndCheck(session, loadout, "while immune");
            if (aborted) yield break;
            yield return WaitFrames(2);
            report.Check(!bot.Health.ApplyDamage(10), "immunity also covers the player of the restarted chapter", "", E2EEvidence.ApiProbe);
            yield return DevShortcut();
            yield return DevClick(Dev.ImmunityButton);
            yield return DevShortcut();
            yield return WaitFrames(2);
            report.Check(!Dev.IsImmune && !Dev.StripVisible && bot.Health.ApplyDamage(10) && bot.Health.Current == bot.Health.Maximum - 10,
                "without immunity damage counts again", $"hp {bot.Health.Current}", E2EEvidence.ApiProbe);

            // ---------- chapter IV: over another panel, after a defeat
            yield return DevJump(3, "from play");
            if (aborted) yield break;
            var terminal = FindFirstObjectByType<SignalTerminal>();
            var result = new E2EResult();
            yield return OpenTerminal(terminal, result);
            if (!result.Ok) { Abort("open terminal", result.Reason); yield break; }
            float remaining = terminal.Attempt.Remaining;
            yield return DevShortcut();
            remaining = terminal.Attempt.Remaining;
            yield return WaitFrames(10);
            report.Check(Dev.IsOpen && terminal.IsOpen && !terminal.PanelVisible && terminal.Attempt.Remaining == remaining,
                "the radio waits behind the panel", $"{remaining:F1} s", E2EEvidence.VirtualKey);
            yield return DevShortcut();
            yield return WaitFrames(2);
            report.Check(!Dev.IsOpen && terminal.IsOpen && terminal.PanelVisible, "the radio returns after the panel", "", E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Backspace);
            session = FindFirstObjectByType<GameSession>();
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage, then the panel over the defeat screen");
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(5);
            yield return DevShortcut();
            report.Check(session.State == GameState.Lost && Dev.IsOpen && !Dev.Refill(), "no supplies for the dead", session.State.ToString(), E2EEvidence.ApiProbe);
            yield return DevJump(3, "after a defeat");
            if (aborted) yield break;
            report.Check(settings == $"{GameSettings.MasterVolume} {GameSettings.MusicVolume} {GameSettings.SfxVolume} {GameSettings.MouseSensitivity}",
                "saved settings are untouched", settings);
        }
    }
}
#endif
