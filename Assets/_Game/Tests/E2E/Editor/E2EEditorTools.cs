using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheLastSignal.Tests.E2E.Editor
{
    /// <summary>
    /// Editor entry points for the automated end-to-end run and the Windows development build. Also usable
    /// from the command line: -executeMethod TheLastSignal.Tests.E2E.Editor.E2EEditorTools.BuildWindowsDevelopment
    /// </summary>
    public static class E2EEditorTools
    {
        public const string BuildFolder = "Builds/Windows-Dev";
        public const string ExecutableName = "TheLastSignal.exe";

        [MenuItem("The Last Signal/E2E/Run all scenarios (Play Mode)")]
        public static void RunAll() => RunInPlayMode("all");

        [MenuItem("The Last Signal/E2E/Run full playthrough (Play Mode)")]
        public static void RunFull() => RunInPlayMode("full");

        [MenuItem("The Last Signal/E2E/Run Awakening direct start (Play Mode)")]
        public static void RunAwakeningDirect() => RunInPlayMode("awakening-direct");

        [MenuItem("The Last Signal/E2E/Run combat checks (Play Mode)")]
        public static void RunCombat() => RunInPlayMode("combat");

        [MenuItem("The Last Signal/E2E/Run axe checks (Play Mode)")]
        public static void RunAxe() => RunInPlayMode("axe");

        [MenuItem("The Last Signal/E2E/Run LastSignal wave cap check (Play Mode)")]
        public static void RunWaveCap() => RunInPlayMode("wave-cap");

        /// <summary>Opens the MainMenu scene and enters Play Mode; the runner starts itself and exits Play Mode when done.</summary>
        public static void RunInPlayMode(string scenario)
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            // Runs start where players start: the first build scene, MainMenu.
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/" + TheLastSignal.Game.SceneFlow.MainMenuScene + ".unity");
            SessionState.SetString(E2ERunner.EditorRequestKey, scenario);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("The Last Signal/E2E/Build Windows Development")]
        public static void BuildWindowsDevelopmentMenu() => Debug.Log(BuildWindowsDevelopment());

        /// <summary>Builds the enabled Build Settings scenes as a Windows 64-bit development player.</summary>
        public static string BuildWindowsDevelopment()
        {
            var scenes = new System.Collections.Generic.List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
                if (scene.enabled)
                    scenes.Add(scene.path);

            var options = new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = Path.Combine(BuildFolder, ExecutableName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            return $"Build {summary.result}: {summary.outputPath}, {summary.totalSize / (1024 * 1024)} MB, " +
                   $"{summary.totalErrors} errors, {summary.totalWarnings} warnings, {summary.totalTime.TotalSeconds:F0} s, " +
                   $"scenes {string.Join(", ", scenes)}";
        }
    }
}
