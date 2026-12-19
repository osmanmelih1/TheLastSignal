using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Menu-level scene changes: new game, return to the main menu and quit. Fades to black on unscaled time, so
    /// it also works from the pause menu and the end screens. Chapter exits keep their instant load so the carried
    /// player state is exactly the state on the exit frame.
    /// </summary>
    public static class SceneFlow
    {
        public const string MainMenuScene = "MainMenu";
        public const string FirstChapter = "ForgottenCity";
        public const float FadeSeconds = 0.6f;

        /// <summary>True while a fade-out and load is running; further requests are ignored.</summary>
        public static bool IsTransitioning { get; private set; }

        /// <summary>Raised with the fade target (0..1) and duration; a screen fader draws it.</summary>
        public static event Action<float, float> FadeRequested;

        /// <summary>Forgets any carried chapter state and loads the first chapter with fresh player values.</summary>
        public static void NewGame()
        {
            ChapterCarryOver.Clear();
            LoadWithFade(FirstChapter);
        }

        /// <summary>Loads the main menu. The carried state stays until the next new game, as restarting does.</summary>
        public static void ToMainMenu() => LoadWithFade(MainMenuScene);

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public static void LoadWithFade(string scene)
        {
            if (IsTransitioning)
                return;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"SceneFlow: {scene} is not in Build Settings.");
                return;
            }
            IsTransitioning = true;
            Runner.Instance.StartCoroutine(FadeAndLoad(scene));
        }

        private static IEnumerator FadeAndLoad(string scene)
        {
            FadeRequested?.Invoke(1f, FadeSeconds);
            float end = Time.unscaledTime + FadeSeconds;
            while (Time.unscaledTime < end)
                yield return null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AsyncOperation load = SceneManager.LoadSceneAsync(scene);
            while (load != null && !load.isDone)
                yield return null;
            IsTransitioning = false;
            FadeRequested?.Invoke(0f, FadeSeconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => IsTransitioning = false;

        /// <summary>Persistent host for the transition coroutine.</summary>
        private sealed class Runner : MonoBehaviour
        {
            private static Runner instance;

            public static Runner Instance
            {
                get
                {
                    if (instance)
                        return instance;
                    var host = new GameObject("SceneFlow");
                    DontDestroyOnLoad(host);
                    host.hideFlags = HideFlags.HideInHierarchy;
                    return instance = host.AddComponent<Runner>();
                }
            }
        }
    }
}
