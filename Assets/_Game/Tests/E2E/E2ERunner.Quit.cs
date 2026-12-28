#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// Scenarios "quit-*": the game must close cleanly, so the exit code of the process is part of the result.
        /// quit-menu-N goes from the city to the main menu and closes N tenths of a second after it is there.
        /// quit-restart-N closes N tenths of a second after a hospital restart with the city seen before.
        /// quit-passages-N walks through every chapter door five times first, as the scenario "passages" does.
        /// quit-loads-N starts the city N times over, as after N deaths, and then closes from the main menu.
        /// </summary>
        private IEnumerator QuitScenario()
        {
            string[] words = scenario.Split('-');
            int number = int.Parse(words[2]);
            float wait = words[1] == "loads" ? 1f : number / 10f;
            report.Info($"=== scenario {scenario}: the game closes {wait:F1} s after the scene change. Look at the exit code as well");
            ChapterCarryOver.Clear();
            yield return LoadScene(SceneFlow.FirstChapter);
            if (!bot.Bind()) { Abort("player present", SceneFlow.FirstChapter); yield break; }
            bot.CombatEnabled = false;
            yield return WaitReal(() => false, 3f);
            for (int i = 1; words[1] == "loads" && i <= number; i++)
            {
                if (i > 1) yield return LoadScene(SceneFlow.FirstChapter);
                yield return WaitReal(() => false, 2f);
                report.Info($"start {i}: graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB, " +
                    $"used {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20} MB, reserved {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20} MB, " +
                    $"textures {Texture.currentTextureMemory >> 20} MB, script heap {GC.GetTotalMemory(false) >> 20} MB");
            }
            if (words[1] == "passages")
            {
                yield return PassagesScenario();
            }
            else if (words[1] == "restart")
            {
                yield return DeathInTheDoorway();
            }
            else
            {
                SceneFlow.ToMainMenu();
                yield return WaitReal(() => !SceneFlow.IsTransitioning, 30f);
                report.Check(!SceneFlow.IsTransitioning && SceneManager.GetActiveScene().name == SceneFlow.MainMenuScene,
                    "main menu reached from the city", SceneManager.GetActiveScene().name);
            }
            yield return WaitReal(() => false, wait);
        }
    }
}
#endif
