#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.Audio;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Automated end-to-end playthrough of the Core chapters with checks for carry-over, objective order, pickups,
    /// doors, alarms, enemy waves, pause, restart, victory, defeat and softlocks. The bot plays through the real
    /// game (see <see cref="E2EPlayerBot"/>); rule probes and any artificial help are labelled in the report.
    /// Start it from the editor menu "The Last Signal/E2E", from code with <see cref="Launch"/>, or in a
    /// development build with the command line argument <c>-tlsE2E [all|full|awakening-direct|final]</c>
    /// (optionally <c>-tlsE2EReport &lt;path&gt;</c>). Not compiled into release builds.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed partial class E2ERunner : MonoBehaviour
    {
        public static readonly string[] ChapterOrder = { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" };
        private const float StepTimeout = 180f;
        private const float RunTimeout = 2400f;
        private const int CaptureFramerate = 50;
        public const string EditorRequestKey = "TLS.E2E.Request";

        public static E2ERunner Active { get; private set; }
        public static bool Finished { get; private set; }
        public static string LastSummary { get; private set; } = "";
        public static string LastReportPath { get; private set; } = "";
        /// <summary>Innermost running step and driver frame count, for diagnosing a stalled run.</summary>
        public static string Trace { get; private set; } = "";

        private string scenario = "all";
        private bool quitWhenDone;
        private string reportPath;
        private E2EReport report;
        private E2EPlayerBot bot;
        private bool aborted;
        private int sceneLoads;
        private int streamedEntries;
        private string lastPlayerState = "";
        private string leavingState;
        private int consoleErrors;
        private int consoleWarnings;
        private E2EInput input;
        private E2ENpcChecks npcs;
        private readonly HashSet<string> warningsSeen = new();
        private readonly List<Action> unsubscribe = new();
        private bool originalBackground;
        private float originalCaptureDelta;
        private bool started;
        private string lastNpcStates = "";
        private HashSet<string> pendingChecks;

        /// <summary>
        /// Starts a run. Scenario "all" runs "full" (ForgottenCity to LastSignal) then "awakening-direct". "terminal" and
        /// "rescue" exercise the interruptions of the finale.
        /// </summary>
        public static E2ERunner Launch(string scenario = "all", bool quitWhenDone = false, string reportPath = null)
        {
            if (Active)
                return Active;
            var host = new GameObject("E2ERunner");
            DontDestroyOnLoad(host);
            Active = host.AddComponent<E2ERunner>();
            Active.scenario = string.IsNullOrEmpty(scenario) ? "all" : scenario;
            Active.quitWhenDone = quitWhenDone;
            Active.reportPath = reportPath;
            Finished = false;
            LastSummary = LastReportPath = Trace = "";
            return Active;
        }

        private static readonly List<string> startupErrors = new();
        private static readonly List<string> startupWarnings = new();

        private static bool IsRequested()
        {
#if UNITY_EDITOR
            return !string.IsNullOrEmpty(UnityEditor.SessionState.GetString(EditorRequestKey, ""));
#else
            return Array.IndexOf(Environment.GetCommandLineArgs(), "-tlsE2E") >= 0;
#endif
        }

        // Errors logged while the first scene loads happen before the runner exists. When a run is requested
        // (command line or editor menu) they are buffered here and reported as failures when the run starts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CaptureStartupLogs()
        {
            startupErrors.Clear();
            startupWarnings.Clear();
            Application.logMessageReceived -= HandleStartupLog;
            if (IsRequested())
                Application.logMessageReceived += HandleStartupLog;
        }

        private static void HandleStartupLog(string message, string stackTrace, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
                startupErrors.Add($"{type}: {message}");
            else if (type == LogType.Warning)
                startupWarnings.Add(message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
#if UNITY_EDITOR
            string request = UnityEditor.SessionState.GetString(EditorRequestKey, "");
            if (!string.IsNullOrEmpty(request))
            {
                UnityEditor.SessionState.EraseString(EditorRequestKey);
                Launch(request, true);
            }
#else
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-tlsE2E");
            if (index < 0)
                return;
            string requested = index + 1 < args.Length && !args[index + 1].StartsWith("-") ? args[index + 1] : "all";
            int reportIndex = Array.IndexOf(args, "-tlsE2EReport");
            Launch(requested, true, reportIndex >= 0 && reportIndex + 1 < args.Length ? args[reportIndex + 1] : null);
#endif
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            ChapterStreamer.ChapterActivated += HandleChapterStreamed;
            ChapterStreamer.ChapterLeaving += HandleChapterLeaving;
            ChapterStreamer.DoorOpened += HandleDoorOpened;
            Application.logMessageReceived += HandleLog;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            ChapterStreamer.ChapterActivated -= HandleChapterStreamed;
            ChapterStreamer.ChapterLeaving -= HandleChapterLeaving;
            ChapterStreamer.DoorOpened -= HandleDoorOpened;
            Application.logMessageReceived -= HandleLog;
            Application.logMessageReceived -= HandleStartupLog;
            Cleanup();
            if (Active == this)
                Active = null;
        }

        private void ReleaseScene()
        {
            foreach (Action remove in unsubscribe) remove();
            unsubscribe.Clear();
            bot?.Release();
            if (npcs != null) lastNpcStates = npcs.States;
            npcs?.Reset();
            waveMeter?.Reset();
        }

        private void Cleanup()
        {
            if (!started) return;
            started = false;
            // Our explicit iterator stack must also run finally blocks on timeout, abort or Play Mode exit.
            while (steps.Count > 0) (steps.Pop() as IDisposable)?.Dispose();
            RestoreInputSettings();
            ReleaseScene();
            npcs?.Dispose();
            timeline?.Dispose();
            input?.Dispose();
            Time.captureDeltaTime = originalCaptureDelta;
            // A focusless standalone still needs another frame to process Application.Quit.
            if (!quitWhenDone || Application.isEditor)
                Application.runInBackground = originalBackground;
        }

        private InputSettings runInputSettings;
        private InputSettings.BackgroundBehavior savedBackground;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode savedEditorInput;
#endif

        // The virtual devices must not depend on which OS window has focus: an unfocused Editor would otherwise
        // reset and disable them mid-run. Two fields of the active settings are changed for the run and put back
        // afterwards; the settings object itself is never replaced, and the project has no InputSettings asset.
        private void UseFocusIndependentInput()
        {
            PlayerCamera.IgnoreWindowFocus = true;
            runInputSettings = InputSystem.settings;
            if (!runInputSettings) return;
            savedBackground = runInputSettings.backgroundBehavior;
            runInputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            savedEditorInput = runInputSettings.editorInputBehaviorInPlayMode;
            runInputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        }

        private void RestoreInputSettings()
        {
            PlayerCamera.IgnoreWindowFocus = false;
            if (runInputSettings)
            {
                runInputSettings.backgroundBehavior = savedBackground;
#if UNITY_EDITOR
                runInputSettings.editorInputBehaviorInPlayMode = savedEditorInput;
#endif
            }
            runInputSettings = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Additive loads are chapter preloads; the chapter counts once it is activated (HandleChapterStreamed).
            if (mode == LoadSceneMode.Additive)
                return;
            ReleaseScene();
            sceneLoads++;
        }

        // The old chapter ends on this frame. Its NPCs are switched off soon after, behind the closing door, and the
        // same objective system goes on with the next chapter's steps.
        private void HandleChapterLeaving(string scene)
        {
            if (npcs != null) lastNpcStates = npcs.States;
            npcs?.Reset();
            foreach (Action remove in unsubscribe) remove();
            unsubscribe.Clear();
            // The snapshot is stored on this frame, some steps past the door. A hit or a reload may finish between
            // the exit trigger and this frame, so the state to compare with is read here.
            leavingState = bot != null && bot.Player ? E2EPlayerBot.Describe(bot.Health, bot.Inventory) : null;
        }

        private string StateOnLeaving(string atDoor)
        {
            if (leavingState == null || leavingState == atDoor) return atDoor;
            report.Info($"player changed between the exit trigger and the hand-over: {atDoor} -> {leavingState}");
            return leavingState;
        }

        // Counted like a single load. Nothing is released: the player object and its input simply go on.
        private void HandleChapterStreamed(string scene)
        {
            sceneLoads++;
            streamedEntries++;
        }

        private void HandleLog(string message, string stackTrace, LogType type)
        {
            // Messages before the run started (report not created yet) belong to whatever launched it.
            if (report == null || type == LogType.Log)
                return;
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
            {
                consoleErrors++;
                report.Fail("console clean", $"{type}: {message}");
            }
            else if (type == LogType.Warning)
            {
                consoleWarnings++;
                // Unity's internal JobTempAlloc lines repeat with different ages; list each kind once.
                string key = message.StartsWith("Internal: deleting an allocation") ? "Internal: deleting an allocation" : message;
                if (warningsSeen.Add(key))
                    report.Info($"console warning: {message}");
            }
        }

        private void LateUpdate()
        {
            if (!started || Finished || aborted || quietObservers) return;
            if (bot.Player) lastPlayerState = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            // A direct hospital test ends on entry to Awakening, before its generator scenario starts.
            if ((scenario == "hospital" || scenario == "stealth") && SceneManager.GetActiveScene().name == "Awakening")
                return;
            npcs.Observe();
            timeline.Observe();
            waveMeter.Observe();
        }

        // ================================================================ run

        private readonly Stack<IEnumerator> steps = new();
        private float startTime;
        private int frames;

        private void Start()
        {
            report = new E2EReport();
            bot = new E2EPlayerBot(report);
            originalBackground = Application.runInBackground;
            originalCaptureDelta = Time.captureDeltaTime;
            UseFocusIndependentInput();
            started = true;
            Time.captureFramerate = CaptureFramerate;
#if !UNITY_EDITOR
            // A hidden development player can simulate hundreds of seconds while
            // loading and audio advance only a few seconds. Opt in for comparison
            // on a dedicated CLI run that exits immediately after its report.
            if (quitWhenDone && Array.IndexOf(Environment.GetCommandLineArgs(), "-tlsE2ERealtime") >= 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = CaptureFramerate;
                report.Info($"Standalone pacing requested at {CaptureFramerate} fps");
            }
#endif
            Application.runInBackground = true;
            report.Info($"scenario={scenario} unity={Application.unityVersion} platform={Application.platform} " +
                        $"captureFramerate={CaptureFramerate}");
            report.Info("Real = observed game outcome. VirtualAction = virtual device through Player actions. " +
                        "VirtualKey = direct device read. InputBypass = scripted controls. ApiProbe = direct rule call. " +
                        "Not covered: physical devices, animation, visuals, audio listening, HUD readability, FPS, second PC. " +
                        "Input focus: virtual devices and the player camera ignore OS window focus during the run (restored after). " +
                        $"The window was {(Application.isFocused ? "in front" : "behind another window")} at the start.");
            Application.logMessageReceived -= HandleStartupLog;
            foreach (string error in startupErrors)
                report.Fail("startup console clean", error);
            foreach (string warning in startupWarnings)
                report.Info("startup console warning: " + warning);
            consoleWarnings += startupWarnings.Count;
            consoleErrors += startupErrors.Count;
            startupErrors.Clear();
            startupWarnings.Clear();
            startTime = Time.unscaledTime;
            IEnumerator body = scenario switch
            {
                "full" => FullPlaythrough(),
                "city" => ChapterDirect(0),
                "hospital" => ChapterDirect(1),
                "stealth" => Stealth(),
                "awakening-direct" => AwakeningDirect(),
                "axe" => AxeChecks(),
                "final" => FinalDirect(),
                "terminal" => TerminalChecks(),
                "rescue" => RescueChecks(),
                "wave-cap" => WaveCap(),
                "defense" => DefenseScenario(),
                "npc" => NpcScenario(),
                "npc-audio" => NpcAudioScenario(),
                "steps" => StepsScenario(),
                "beds" => BedsScenario(),
                "low-gate" => LowGateScenario(),
                "defense-low" => DefenseLowScenario(),
                "perf" => PerfScenario(),
                "perf-play" => PerfPlayScenario(),
                "perf-awakening" => PerfAwakeningScenario(),
                "perf-rescue" => PerfRescueScenario(),
                "bottle-aim" => BottleAimScenario(),
                "hud" => HudScenario(),
                "combat" => CombatChecks(),
                "seamless" => SeamlessScenario(),
                "world" => WorldScenario(),
                "light" => LightScenario(),
                "framing" => FramingScenario(),
                "characters" => CharactersScenario(),
                "player-v2" => PlayerV2Scenario(),
                "camera-profiles" => CameraProfilesScenario(),
                "atmosphere" => AtmosphereScenario(),
                "equipment" => EquipmentScenario(),
                "wires" => WiresScenario(),
                "developer" => DeveloperScenario(),
                "feedback" => FeedbackScenario(),
                "power" => PowerScenario(),
                "hospital-power" => HospitalPowerScenario(),
                "runner-v2" => RunnerV2Scenario(),
                "runner-crowd" => RunnerCrowdScenario(),
                "fire-direction" => FireDirectionScenario(),
                "companion-city" => CompanionTour("ForgottenCity"),
                "companion-hospital" => CompanionTour("SilentHospital"),
                "companion-awakening" => CompanionTour("Awakening"),
                "companion-roof" => CompanionTour("LastSignal"),
                "companion-contact" => CompanionContact(),
                "companion-world" => CompanionWorld(),
                "companion-doors-city" or "companion-doors-hospital" or "companion-doors-awakening" or "companion-doors-start" => CompanionDoors(scenario.Substring("companion-doors-".Length)),
                "companion-jump" => CompanionJump(),
                "morgan" => MorganScenario(),
                _ when scenario.StartsWith("morgan-view") => MorganViewScenario(),
                "story" => StoryScenario(),
                "opening" => OpeningScenario(),
                "opening-live" => OpeningLiveScenario(),
                "still" => StillScenario(),
                "sight-morgan" => SightMorgan(),
                "sight-doors" => SightDoors(),
                "sight-swap" => SightSwap(),
                "sight-loot" => SightLoot(),
                "heads" => HeadsScenario(),
                "breath" => BreathScenario(),
                "city-revision" => CityRevisionScenario(),
                "package-clips" => PackageClipsScenario(),
                "opening-feet" => OpeningFeet(),
                "camera-final" => CameraFinalScenario(),
                "final-skip" => FinalSkipScenario(),
                "menus" => MenusScenario(),
                "perf-menu" => PerfMenuScenario(),
                "opening-skip" => OpeningSkipScenario(),
                "rescue-ladder" => RescueLadderScenario(),
                "listener-v2" => ListenerV2Scenario(),
                "companion-jump-stairs" => CompanionJumpStairs(),
                "companion-jump-world" => CompanionJumpWorld(),
                "doorway" => DoorwayScenario(),
                "solids" => SolidsScenario(),
                "reach" => ReachScenario(),
                "border" => BorderScenario(),
                "free-look" => FreeLookScenario(),
                "storage" => StorageScenario(),
                "passages" => PassagesScenario(),
                "aw-single-fresh" => AwakeningEntry(false, false),
                "aw-single-carried" => AwakeningEntry(false, true),
                "aw-stream-fresh" => AwakeningEntry(true, false),
                "aw-stream-carried" => AwakeningEntry(true, true),
                "aw-stream-restart" => AwakeningRestart(),
                "axe-duel" => AxeDuel(),
                "aim-body" => AimBodyScenario(),
                "close-camera" => CloseCameraScenario(),
                "door-return" => DoorReturnScenario(),
                "double-load" => DoubleLoadScenario(),
                "lamps" => LampScenario(),
                "display" => DisplayChecks(false),
                "display-restore" => DisplayChecks(true),
                "all" => All(),
                _ when System.Text.RegularExpressions.Regex.IsMatch(scenario, "^quit-(menu|restart|passages|loads)-[0-9]+$") => QuitScenario(),
                _ => null
            };
            if (body == null)
            {
                report.Fail("scenario", $"unknown scenario '{scenario}' (use all, full, city, hospital, stealth, awakening-direct, final, terminal, rescue, developer, feedback, power, doorway, solids, reach, free-look, equipment, wires, storage, combat, seamless, world, light, framing, characters, player-v2, camera-profiles, atmosphere, fire-direction, companion-city, companion-hospital, companion-awakening, companion-roof, companion-contact, companion-world, companion-doors-city, companion-doors-hospital, companion-doors-awakening, companion-doors-start, companion-jump, companion-jump-stairs, companion-jump-world, story, rescue-ladder, listener-v2, passages, aw-single-fresh, aw-single-carried, aw-stream-fresh, aw-stream-carried, aw-stream-restart, axe-duel, wave-cap, defense, npc, perf, perf-play, bottle-aim, hud, aim-body, close-camera, door-return, double-load, lamps, display, display-restore, quit-menu-N, quit-restart-N, quit-passages-N or quit-loads-N)");
                aborted = true;
                return;
            }
            steps.Push(body);
            npcs = new E2ENpcChecks(report);
            waveMeter = new WaveMeter(report, bot);
            timeline = new E2ETimeline(report, bot, scenario.StartsWith("aw-", StringComparison.Ordinal));
            try
            {
                input = new E2EInput(report, bot);
                bot.MeleeFight = MeleeFight;
                input.Connect();
            }
            catch (Exception error)
            {
                Abort("virtual input setup", error.ToString());
            }
        }

        // The scenario steps are iterators run on an explicit stack from Update, one frame per "yield return null".
        // Unity coroutines are not used: they did not resume while Time.timeScale was 0 (paused, won or lost)
        // during editor frame stepping, which stalled the first versions of this runner.
        private void Update()
        {
            if (Finished || steps.Count == 0 && report == null)
                return;
            WatchPassage();
            while (steps.Count > 0 && !aborted)
            {
                if (Time.unscaledTime - startTime > RunTimeout || frames > RunTimeout * CaptureFramerate)
                {
                    report.Fail("run timeout", $"{RunTimeout:F0}s exceeded");
                    aborted = true;
                    break;
                }
                IEnumerator top = steps.Peek();
                Trace = $"frame {frames} depth {steps.Count} {top.GetType().Name}";
                bool moved;
                try
                {
                    moved = top.MoveNext();
                }
                catch (Exception exception)
                {
                    report.Fail("runner exception", exception.ToString());
                    aborted = true;
                    break;
                }
                if (!moved)
                {
                    steps.Pop();
                    continue;
                }
                if (top.Current is IEnumerator nested)
                {
                    steps.Push(nested);
                    continue;
                }
                frames++;
                return;
            }
            Finish();
        }

        private IEnumerator All()
        {
            yield return FullPlaythrough();
            if (aborted)
                yield break;
            yield return AwakeningDirect();
        }

        private void Finish()
        {
            Cleanup();
            if (scenario == "all" && report.Passed < 95 && report.Failed == 0)
                report.Fail("minimum regression coverage", "fewer than 95 checks executed");
            report.Info($"totals: shots={bot.Shots} hits={bot.Hits} kills={bot.Kills} stuck={bot.StuckEvents} " +
                        $"teleports={bot.Teleports} consoleErrors={consoleErrors} consoleWarnings={consoleWarnings}");
            LastSummary = report.Summary;
            LastReportPath = reportPath ?? DefaultReportPath();
            try
            {
                report.WriteTo(LastReportPath);
            }
            catch (Exception exception)
            {
                report.Fail("report write", exception.Message);
                LastSummary = report.Summary;
                LastReportPath = "";
            }
            Debug.Log($"[E2E] {LastSummary}. Report: {LastReportPath}");
            Finished = true;
            enabled = false;
            if (!quitWhenDone)
            {
                Destroy(gameObject);
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(report.Success ? 0 : 1);
#endif
        }

        private static string DefaultReportPath()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
#if UNITY_EDITOR
            string folder = Path.Combine(Application.dataPath, "..", "Logs", "E2E");
#else
            string folder = Path.Combine(Application.dataPath, "..", "E2E");
#endif
            return Path.GetFullPath(Path.Combine(folder, $"e2e-report-{stamp}.txt"));
        }

        private void Abort(string check, string detail)
        {
            report.Fail(check, detail);
            timeline?.Dump();
            aborted = true;
        }

        // ================================================================ scenarios

        private IEnumerator FullPlaythrough()
        {
            report.Info("=== scenario full: MainMenu, settings, New Game, ForgottenCity to LastSignal victory, restart, " +
                        "defeat, restart, pause Main Menu");
            yield return MainMenuToNewGame();
            if (aborted)
                yield break;
            var bodies = gameObject.AddComponent<BodyWatch>();
            var breath = gameObject.AddComponent<BreathWatch>();
            bot.Hurries = true;

            for (int chapter = 0; chapter < ChapterOrder.Length && !aborted; chapter++)
            {
                string expected = ChapterOrder[chapter];
                report.Check(SceneManager.GetActiveScene().name == expected, "chapter order",
                    $"expected {expected}, active {SceneManager.GetActiveScene().name}");
                if (SceneManager.GetActiveScene().name != expected)
                {
                    aborted = true;
                    yield break;
                }

                yield return EnterChapter(chapter == 0 ? null : ChapterOrder[chapter]);
                if (aborted)
                    yield break;

                if (expected == "LastSignal")
                {
                    yield return FinalChapter();
                    BodyAndBreath(bodies, breath);
                    if (!aborted)
                        yield return AudioFinalChecks();
                    if (!aborted)
                        yield return PauseToMainMenu();
                    yield break;
                }

                int loadsBefore = sceneLoads;
                string exitState = null;
                leavingState = null;
                yield return RunObjectives(() => sceneLoads != loadsBefore, state => exitState = state);
                if (aborted)
                    yield break;
                yield return WaitFrames(3);
                if (sceneLoads == loadsBefore)
                {
                    Abort("chapter transition", $"{expected} completed but no scene was loaded");
                    yield break;
                }

                // Carry-over: what the exit stored must equal the player's state on the last frame of the chapter.
                exitState = StateOnLeaving(exitState);
                string next = SceneManager.GetActiveScene().name;
                ChapterCarryOver.TryGet(next, out PlayerSnapshot stored);
                report.Check(E2EPlayerBot.Describe(stored) == exitState, "carry-over stored at exit",
                    $"{expected} exit {exitState} -> stored {E2EPlayerBot.Describe(stored)}");
                yield return SeamlessChecks(expected, next);
            }
        }

        // The chapter was entered on foot: the old one is switched off, one of each system is left, and every frame of the
        // walk through the door passed (CheckPassage).
        private IEnumerator SeamlessChecks(string from, string to)
        {
            report.Check(streamedEntries > 0, "chapter entered on foot", $"{from} -> {to} entries={streamedEntries}");
            for (int i = 0; i < 900 && (ChapterStreamer.IsStreaming || !OnlyAwake(to) ||
                                        ChapterGradeFade.Progress < 1f); i++)
                yield return null;
            yield return WaitFrames(2);
            ChapterScene left = ChapterScene.Find(from);
            int awake = left ? left.gameObject.scene.GetRootGameObjects().Count(r => r.activeSelf && r != left.gameObject) : -1;
            report.Check(OnlyAwake(to) && awake == 0 && SceneManager.GetActiveScene().name == to && ChapterStreamer.Frontier == to,
                "previous chapter switched off and kept",
                $"awake={string.Join("+", ChapterScene.Loaded.Where(c => c.IsAwake).Select(c => c.Name))} active roots of {from}={awake} " +
                $"active={SceneManager.GetActiveScene().name}");
            int listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length;
            int sessions = FindObjectsByType<GameSession>(FindObjectsSortMode.None).Length;
            int systems = FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length;
            int cameras = FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled && c.targetTexture == null);
            report.Check(GameObject.FindGameObjectsWithTag("Player").Length == 1 && listeners == 1 && sessions == 1 &&
                         systems == 1 && cameras == 1 && AudioDirector.Instance, "single systems after stream",
                $"listeners={listeners} sessions={sessions} eventSystems={systems} cameras={cameras}");

            CheckPassage(from, to);
        }

        private IEnumerator FinalDirect()
        {
            report.Info("=== scenario final: LastSignal started directly (fresh player), victory, restart, defeat, restart");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "load LastSignal directly without carry-over");
            yield return LoadScene("LastSignal");
            yield return EnterChapter(null);
            if (!aborted)
                yield return FinalChapter();
        }

        private IEnumerator Stealth()
        {
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "start SilentHospital without carry-over");
            yield return LoadScene("SilentHospital");
            yield return EnterChapter(null);
            if (aborted) yield break;

            bot.CombatEnabled = false;
            var result = new E2EResult();
            var listeners = FindObjectsByType<ListenerBrain>(FindObjectsSortMode.None);
            report.Check(listeners.Length >= 2 && listeners.All(n => n.State == NpcState.Patrol || n.State == NpcState.Listen),
                "independent patrol at entry", string.Join(", ", listeners.Select(n => n.name + " " + n.State)));
            int before = sceneLoads;
            Vector3 origin = GameObject.Find("Gameplay").transform.position; // the hospital's place in the shared world
            IEnumerator Walk(Vector3 goal, bool sprint = false)
            {
                goal += origin;
                yield return bot.MoveTo(goal, .55f, 45f, sprint, result, () => sceneLoads != before);
                bool transitioned = sceneLoads != before && SceneManager.GetActiveScene().name == "Awakening";
                report.Check(result.Ok || transitioned, "stealth waypoint",
                    goal + " " + (transitioned ? "chapter changed" : result.Reason), E2EEvidence.InputBypass);
            }
            yield return Walk(new Vector3(-7, 0, 14));
            yield return Walk(new Vector3(-7, 0, 23));
            yield return Walk(new Vector3(-7, 0, 31));
            yield return Walk(new Vector3(0, 0, 32));
            yield return Walk(new Vector3(0, 4, 45));
            foreach (var npc in listeners)
                report.Info($"{npc.name}: {npc.State} at {npc.transform.position}, heard {npc.GetComponent<HearingSensor>().HeardCount}");
            yield return Walk(new Vector3(-7, 4, 45));
            yield return Walk(new Vector3(-7, 4, 31));
            yield return Walk(new Vector3(-15, 4, 26), true);
            var fuse = FindPickupFor("fuse");
            if (fuse && bot.Alive)
                yield return bot.Interact(fuse, fuse.GetComponent<Collider>(), result, false);
            report.Check(bot.Alive && bot.Inventory.HasQuestItem("fuse"), "nonlethal fuse", result.Reason);
            var door = FindFirstObjectByType<Door>();
            var panel = FindFirstObjectByType<ObjectiveSwitch>();
            report.Check(door && !door.TryInteract(bot.Inventory) && !door.IsOpen,
                "fuse alone cannot open service door", door ? door.Prompt : "missing door", E2EEvidence.ApiProbe);
            yield return Walk(new Vector3(-7, 4, 15), true);
            yield return Walk(new Vector3(7, 4, 15), true);
            yield return Walk(new Vector3(17, 4, 21), true);
            if (panel && bot.Alive)
                yield return bot.Interact(panel, panel.GetComponent<Collider>(), result, false);
            report.Check(panel && panel.IsActivated && bot.Inventory.HasQuestItem("fh_panel_online"),
                "nonlethal panel activation", result.Reason);
            if (door && bot.Alive)
                yield return bot.Interact(door, door.GetComponent<Collider>(), result, false);
            report.Check(door && door.IsOpen, "nonlethal service door", result.Reason);
            if (bot.Alive && door && door.IsOpen)
            {
                yield return WaitSeconds(.5f);
                yield return Walk(new Vector3(20, 0, 56), true);
                yield return Walk(new Vector3(16, -4, 41f), true);
                yield return WalkThrough(ActiveExit());
            }
            yield return WaitFrames(4);
            bool carried = ChapterCarryOver.TryGet("Awakening", out PlayerSnapshot entry);
            report.Check(SceneManager.GetActiveScene().name == "Awakening" && carried && entry.Health > 0 &&
                         bot.Shots == 0 && bot.Kills == 0,
                "chapter exit without firing or killing", $"shots={bot.Shots}, kills={bot.Kills}, hp={entry?.Health}");
        }

        private IEnumerator ChapterDirect(int index)
        {
            string scene = ChapterOrder[index];
            string next = ChapterOrder[index + 1];
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, $"load {scene} directly without carry-over");
            yield return LoadScene(scene);
            yield return EnterChapter(null);
            if (aborted) yield break;

            int before = sceneLoads;
            string exit = null;
            leavingState = null;
            yield return RunObjectives(() => sceneLoads != before, state => exit = state);
            if (aborted) yield break;
            yield return WaitFrames(3);
            exit = StateOnLeaving(exit);
            report.Check(SceneManager.GetActiveScene().name == next, "direct chapter transition", next);
            report.Check(ChapterCarryOver.TryGet(next, out PlayerSnapshot stored) &&
                         E2EPlayerBot.Describe(stored) == exit, "carry-over stored at exit",
                $"exit {exit} -> stored {(ChapterCarryOver.TryGet(next, out PlayerSnapshot kept) ? E2EPlayerBot.Describe(kept) : "nothing")}");
            if (index == 1)
            {
                var inventory = GameObject.FindGameObjectWithTag("Player").GetComponent<TheLastSignal.Player.Inventory>();
                report.Check(inventory.HasQuestItem("fh_panel_online") && inventory.HasQuestItem("fuse"),
                    "Awakening inherited powered circuit and fuse");
            }
            if (index == 0)
            {
                var player = GameObject.FindGameObjectWithTag("Player");
                string applied = player ? E2EPlayerBot.Describe(player.GetComponent<TheLastSignal.Combat.Health>(),
                    player.GetComponent<TheLastSignal.Player.Inventory>()) : "no player";
                report.Check(applied == exit, "hospital applied city snapshot", $"exit {exit} -> player {applied}");
            }
        }

        private IEnumerator AwakeningDirect()
        {
            report.Info("=== scenario awakening-direct: Awakening started without a carried fuse must not softlock");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "load Awakening directly without carry-over");
            yield return LoadScene("Awakening");
            yield return EnterChapter(null);
            if (aborted)
                yield break;
            Pickup backup = FindPickupFor("fuse");
            report.Check(!bot.Inventory.HasQuestItem("fuse") && backup, "backup fuse offered without carried fuse",
                backup ? backup.name : "no active fuse pickup");
            report.Info("Direct route checks backup fuse. Supplies are exercised in the full scenario.");
            int loadsBefore = sceneLoads;
            yield return RunObjectives(() => sceneLoads != loadsBefore, null);

            yield return WaitFrames(3);
            report.Check(SceneManager.GetActiveScene().name == "LastSignal", "direct Awakening completes",
                $"active {SceneManager.GetActiveScene().name}");
        }

        /// <summary>The final wave as configured in LastSignal.unity: fourteen enemies, at most three of them alive.</summary>
        private const int RoofEntries = 14, RoofCap = 3;

        // Targeted check of the LastSignal alive cap. The bot does not fight, so the cap actually fills; ApiProbe
        // keeps the player alive and kills chosen wave NPCs so each held-entry case is reached deterministically.
        private IEnumerator WaveCap()
        {
            report.Info("=== scenario wave-cap: LastSignal alive cap with held entries in play, pause, victory, defeat and restart");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "load LastSignal directly without carry-over");
            yield return LoadScene("LastSignal");
            yield return EnterChapter(null);
            if (aborted)
                yield break;
            string entry = lastPlayerState;
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            report.Check(spawner && spawner.EntryCount == RoofEntries && spawner.MaxAlive == RoofCap, "wave cap configured",
                spawner ? $"entries {spawner.EntryCount}, cap {spawner.MaxAlive}" : "no spawner");
            bot.CombatEnabled = false;
            bot.UseKits = false;
            try
            {
                if (!spawner || !(TryStartWave(out IEnumerator start)))
                    yield break;
                yield return start;
                if (aborted)
                    yield break;
                report.Intervention(E2EEvidence.ApiProbe, "keep player alive with Health.Heal while the cap is full");

                // Fourth entry (Stairhouse Runner, 23 s) is due while three wave NPCs live.
                yield return KeepAliveUntil(() => spawner.DueCount >= 4, 60f);
                yield return KeepAliveUntil(() => false, 0.5f);
                report.Check(spawner.DueCount == 4 && spawner.SpawnedCount == 3 && WaveAlive(spawner) == 3 &&
                             spawner.AliveCount == 3 && spawner.SkippedCount == 0, "fourth entry waits at cap",
                    WaveDetail(spawner));

                int framesToSpawn = KillOneWaveNpc(spawner);
                while (spawner.SpawnedCount < 4 && framesToSpawn < 10)
                {
                    framesToSpawn++;
                    KeepAlive();
                    yield return null;
                }
                NpcBrain newest = NewestWaveNpc(spawner);
                GameObject stair = GameObject.Find("Marker_EnemySpawn_Wave_04_PlayerStairhouse");
                float offset = newest && stair ? Vector3.Distance(newest.transform.position, stair.transform.position) : float.PositiveInfinity;
                report.Check(spawner.SpawnedCount == 4 && WaveAlive(spawner) == 3 && framesToSpawn <= 2 && offset < 2f,
                    "held entry spawns after a death", $"{framesToSpawn} frames, {offset:F1} m from Stairhouse, {WaveDetail(spawner)}",
                    E2EEvidence.ApiProbe);

                // Fifth entry (31 s) held, then paused: a death in pause must not release it until resume.
                yield return KeepAliveUntil(() => spawner.DueCount >= 5, 30f);
                yield return KeepAliveUntil(() => false, 0.5f);
                report.Check(spawner.DueCount == 5 && spawner.SpawnedCount == 4 && WaveAlive(spawner) == 3,
                    "fifth entry waits at cap", WaveDetail(spawner));
                yield return input.Tap(Key.Escape);
                float elapsed = spawner.Elapsed;
                KillOneWaveNpc(spawner);
                for (int i = 0; i < 60; i++)
                    yield return null;
                report.Check(session.State == GameState.Paused && spawner.SpawnedCount == 4 &&
                             Mathf.Approximately(elapsed, spawner.Elapsed), "held entry stays held in pause",
                    $"{session.State}, elapsed {elapsed:F2} -> {spawner.Elapsed:F2}, {WaveDetail(spawner)}", E2EEvidence.ApiProbe);
                yield return input.Tap(Key.Escape);
                int resumeFrames = 0;
                while (spawner.SpawnedCount < 5 && resumeFrames < 10)
                {
                    resumeFrames++;
                    KeepAlive();
                    yield return null;
                }
                report.Check(session.IsPlaying && spawner.SpawnedCount == 5 && WaveAlive(spawner) == 3,
                    "held entry spawns on resume", $"{resumeFrames} frames, {WaveDetail(spawner)}", E2EEvidence.VirtualKey);

                // The timer ends with entries 6-14 held. They stay held through the evacuation and after the victory.
                yield return KeepAliveUntil(() => session.IsOver || IsEvacuating(objectives), 70f);
                report.Check(session.IsPlaying && IsEvacuating(objectives), "timer end calls the helicopter and is no victory",
                    $"{session.State}, step {objectives.CurrentIndex + 1}/{objectives.StepCount}");
                yield return Evacuate(objectives, session, new E2EResult(), true);
                if (aborted)
                    yield break;
                int heldAtEnd = spawner.DueCount - spawner.SpawnedCount;
                report.Check(session.State == GameState.Won && objectives.IsComplete && spawner.DueCount == RoofEntries &&
                             spawner.SpawnedCount == 5 && heldAtEnd == 9 && !spawner.IsFinished && spawner.SkippedCount == 0,
                    "victory with held entries", $"{session.State}, held {heldAtEnd}, {WaveDetail(spawner)}");
                KillOneWaveNpc(spawner);
                for (int i = 0; i < 60; i++)
                    yield return null;
                report.Check(spawner.SpawnedCount == 5, "no held spawn after victory", WaveDetail(spawner), E2EEvidence.ApiProbe);

                yield return RestartAndCheck(session, entry, "after held victory");
                if (aborted)
                    yield break;

                // Defeat with the fourth entry held.
                session = FindFirstObjectByType<GameSession>();
                spawner = FindFirstObjectByType<EnemyWaveSpawner>();
                report.Check(spawner && WaveAlive(spawner) == 0 && spawner.SpawnedCount == 0, "restart clears held wave");
                if (!spawner || !(TryStartWave(out start)))
                    yield break;
                yield return start;
                if (aborted)
                    yield break;
                yield return KeepAliveUntil(() => spawner.DueCount >= 4, 60f);
                yield return KeepAliveUntil(() => false, 0.5f);
                report.Check(spawner.DueCount == 4 && spawner.SpawnedCount == 3 && WaveAlive(spawner) == 3,
                    "fourth entry waits before defeat", WaveDetail(spawner));
                report.Intervention(E2EEvidence.ApiProbe, "lethal damage to the player with an entry held");
                bot.Health.ApplyDamage(bot.Health.Maximum * 2);
                yield return WaitFrames(2);
                KillOneWaveNpc(spawner);
                for (int i = 0; i < 60; i++)
                    yield return null;
                report.Check(session.State == GameState.Lost && spawner.SpawnedCount == 3, "no held spawn after defeat",
                    $"{session.State}, {WaveDetail(spawner)}", E2EEvidence.ApiProbe);
                yield return RestartAndCheck(session, entry, "after held defeat");
                spawner = FindFirstObjectByType<EnemyWaveSpawner>();
                report.Check(spawner && WaveAlive(spawner) == 0 && !spawner.HasStarted, "restart clears held wave after defeat");
            }
            finally
            {
                bot.CombatEnabled = true;
                bot.UseKits = true;
            }
        }

        private bool TryStartWave(out IEnumerator routine)
        {
            var radio = FindFirstObjectByType<SignalTerminal>();
            routine = radio ? StartWave() : null;
            if (!radio)
                Abort("radio present", "no radio terminal in LastSignal");
            return radio;
        }

        private IEnumerator StartWave()
        {
            var result = new E2EResult();
            yield return Transmit(FindFirstObjectByType<ObjectiveSystem>(), result);
            if (!result.Ok)
                Abort("radio starts held-wave run", result.Reason);
            bot.Stop();
        }

        private int healed;

        private void KeepAlive()
        {
            if (!bot.Health || bot.Health.IsDead)
                return;
            healed += bot.Health.Maximum - bot.Health.Current;
            bot.Health.Heal(bot.Health.Maximum);
        }

        private IEnumerator KeepAliveUntil(Func<bool> done, float timeout)
        {
            float end = Time.time + timeout;
            while (!done() && Time.time < end && !aborted)
            {
                KeepAlive();
                yield return null;
            }
        }

        private static int WaveAlive(EnemyWaveSpawner spawner)
        {
            int alive = 0;
            foreach (NpcBrain npc in spawner.GetComponentsInChildren<NpcBrain>(true))
                if (!npc.IsDead) alive++;
            return alive;
        }

        private static NpcBrain NewestWaveNpc(EnemyWaveSpawner spawner)
        {
            NpcBrain[] all = spawner.GetComponentsInChildren<NpcBrain>(true);
            return all.Length > 0 ? all[^1] : null;
        }

        private static string WaveDetail(EnemyWaveSpawner spawner) =>
            $"elapsed {spawner.Elapsed:F1}s, due {spawner.DueCount}, spawned {spawner.SpawnedCount}, " +
            $"skipped {spawner.SkippedCount}, alive {WaveAlive(spawner)}/{spawner.MaxAlive}";

        /// <summary>Kills the oldest living wave NPC through its Health (ApiProbe). Returns 0 to start a frame count.</summary>
        private int KillOneWaveNpc(EnemyWaveSpawner spawner)
        {
            report.Intervention(E2EEvidence.ApiProbe, "kill one wave NPC with Health.ApplyDamage");
            foreach (NpcBrain npc in spawner.GetComponentsInChildren<NpcBrain>(true))
                if (!npc.IsDead && npc.TryGetComponent(out Combat.Health health))
                {
                    health.ApplyDamage(health.Maximum * 2);
                    return 0;
                }
            report.Fail("wave NPC to kill", "none alive");
            return 0;
        }

        // ================================================================ chapter flow

        private IEnumerator LoadScene(string name)
        {
            int before = sceneLoads;
            ChapterStreamer.RunWhenIdle(() => SceneManager.LoadScene(name));
            for (int i = 0; i < 300 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(3);
        }

        private static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++)
                yield return null;
        }

        // Counted in frames: game time stands still while the session is paused, won or lost.
        private static IEnumerator WaitSeconds(float seconds) => WaitFrames(Mathf.CeilToInt(seconds * CaptureFramerate));

        // The city was designed around its own origin before the chapters shared one world.
        private static float CityZ(Vector3 position) => position.z - GameObject.Find("Gameplay").transform.position.z;

        /// <summary>Binds the bot and checks the chapter's starting state.</summary>
        private IEnumerator EnterChapter(string carriedFromScene)
        {
            yield return WaitFrames(3);
            string scene = SceneManager.GetActiveScene().name;
            report.Info($"--- chapter {scene}");
            if (!bot.Bind())
            {
                Abort("player present", "no complete player in " + scene);
                yield break;
            }
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Check(GameObject.FindGameObjectsWithTag("Player").Length == 1, "single player");
            report.Check(session && session.IsPlaying && Mathf.Approximately(Time.timeScale, 1f), "session playing",
                session ? $"{session.State} timeScale={Time.timeScale}" : "no GameSession");
            report.Check(objectives && objectives.StepCount > 0, "objectives present");
            if (scene != "LastSignal")
                npcs.CheckResidents(scene);
            if (scene == "ForgottenCity")
                report.Check(CityZ(bot.Position) < -32f && !bot.Inventory.HasWeapon && bot.Inventory.Ammo == 0 &&
                             !bot.Weapon.TryFire(), "outside, unarmed and fire blocked", bot.Position.ToString(), E2EEvidence.ApiProbe);
            CheckChapterInterface(scene);
            yield return ChapterAudioChecks(scene);
            if (!session || !objectives)
            {
                aborted = true;
                yield break;
            }

            string state = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            lastPlayerState = state;
            if (carriedFromScene != null)
            {
                ChapterCarryOver.TryGet(scene, out PlayerSnapshot stored);
                report.Check(E2EPlayerBot.Describe(stored) == state, "carry-over applied at entry",
                    $"stored {E2EPlayerBot.Describe(stored)} -> player {state}");
            }
            else
                report.Info("entry state " + state);

            // Pickups for items already owned must be hidden (BUG-F01 and the backup fuse).
            int ownedFuses = 0;
            foreach (Pickup pickup in ChapterPickups())
                if (pickup.Config && pickup.Config.IsOwnedBy(bot.Inventory))
                {
                    if (pickup.Config.GrantsItem("fuse")) ownedFuses++;
                    report.Check(!pickup.gameObject.activeInHierarchy, "owned item pickup hidden", pickup.name);
                }
            if (scene == "Awakening" && carriedFromScene != null)
                report.Check(ownedFuses == 1 && bot.Inventory.HasQuestItem("fuse"), "carried fuse has a hidden backup");

            pendingChecks = RequiredChecks(scene, carriedFromScene != null);
            ProbeLockedInteractables();
            report.Info($"objectives start at step {objectives.CurrentIndex + 1}/{objectives.StepCount}");
        }

        // Objective completion alone cannot prove that the runner actually exercised each interaction.
        // The carried fuse auto-completes its step. The direct route must collect the backup instead.
        internal static HashSet<string> RequiredChecks(string scene, bool carried) => scene switch
        {
            "ForgottenCity" => new() { "axe", "weapon", "supplies" },
            "SilentHospital" => new() { "supplies", "fuse", "locked:fh_panel", "fh_panel", "locked:fh_service_door", "fh_service_door" },
            "Awakening" => new() { carried ? "supplies" : "fuse", "locked:aw_generator",
                                   "aw_generator", "locked:aw_stairwell_door", "aw_stairwell_door" },
            "LastSignal" => new() { "supplies", "ls_radio", "ls_survive", "ls_evacuate" },
            _ => throw new ArgumentException("Unexpected E2E chapter: " + scene)
        };

        /// <summary>Doors and switches whose prerequisite is missing must refuse to open (rule probe).</summary>
        private void ProbeLockedInteractables()
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
            {
                if (door.IsOpen || string.IsNullOrEmpty(door.EventId) || objectives.IsAvailable(door.EventId))
                    continue;
                report.Intervention(E2EEvidence.ApiProbe, "try a locked door directly");
                report.Check(!door.TryInteract(bot.Inventory), "door locked before its step", $"{door.name}: '{door.Prompt}'", E2EEvidence.ApiProbe);
                pendingChecks.Remove("locked:" + door.EventId);
            }
            foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
            {
                if (device.IsActivated || objectives.IsAvailable(device.EventId))
                    continue;
                report.Intervention(E2EEvidence.ApiProbe, "try a switch before its step");
                report.Check(!device.TryInteract(bot.Inventory), "switch refuses before its step", $"{device.name}: '{device.Prompt}'", E2EEvidence.ApiProbe);
                pendingChecks.Remove("locked:" + device.EventId);
            }
        }

        /// <summary>
        /// Completes the active chapter's objectives in order: collects useful pickups first, then handles each step.
        /// Ends when <paramref name="left"/> is true (next scene loaded) or the session ends.
        /// </summary>
        private IEnumerator RunObjectives(Func<bool> left, Action<string> onExitState)
        {
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            int expectedNext = objectives.CurrentIndex;
            bool orderOk = true;
            string scene = SceneManager.GetActiveScene().name;
            int stepCount = objectives.StepCount;
            void OnStep(int index)
            {
                if (index != expectedNext)
                {
                    orderOk = false;
                    report.Fail("objective order", $"completed step {index}, expected {expectedNext}");
                }
                expectedNext = index + 1;
            }
            objectives.StepCompleted += OnStep;
            unsubscribe.Add(() => objectives.StepCompleted -= OnStep);
            if (scene == "Awakening")
            {
                bot.CombatEnabled = false;
                var generator = FindFirstObjectByType<ObjectiveSwitch>();
                report.Check(generator && generator.EventId == "aw_generator", "generator present");
            }
            if (scene == "LastSignal" && bot.Health.Current < bot.Health.Maximum && bot.Inventory.HealthKits > 0)
            {
                int kits = bot.Inventory.HealthKits;
                int hp = bot.Health.Current;
                yield return input.Tap(Key.H);
                report.Check(bot.Inventory.HealthKits == kits - 1 && bot.Health.Current > hp, "H uses one kit",
                    $"HP {hp}->{bot.Health.Current}", E2EEvidence.VirtualKey);
            }
            else if (scene == "LastSignal")
                report.Info("H NOT RUN: requires damage and a kit");
            if (scene == "SilentHospital" || scene == "LastSignal")
                yield return CollectSupplies();
            if (scene == "SilentHospital")
                yield return input.Bottle();
            int lastIndex = -1;
            float stepStart = Time.time;
            var result = new E2EResult();

            while (!aborted && !left())
            {
                if (!session || session.IsOver)
                {
                    // Say why the chapter loop stopped; the transition check below then fails with a cause.
                    report.Info($"chapter loop ended in {scene}: session={(session ? session.State.ToString() : "destroyed")} " +
                                $"hp={(bot.Health ? bot.Health.Current : -1)} step={objectives.CurrentIndex + 1}");
                    break;
                }
                if (!bot.Alive)
                {
                    Abort("player survives chapter", $"died in {scene} at step {objectives.CurrentIndex}");
                    yield break;
                }
                if (objectives.IsComplete)
                {
                    yield return null;
                    continue;
                }
                ObjectiveSequence.Step step = objectives.Current.Value;
                if (objectives.CurrentIndex != lastIndex)
                {
                    lastIndex = objectives.CurrentIndex;
                    stepStart = Time.time;
                    report.Info($"step {lastIndex + 1}/{objectives.StepCount} {step.Kind} '{step.Id}'");
                }
                if (Time.time - stepStart > StepTimeout)
                {
                    Abort("no softlock", $"step '{step.Id}' not completed in {StepTimeout:F0}s");
                    yield break;
                }

                yield return HandleStep(step, objectives, session, left, onExitState, result);
                if (left())
                    break;
                if (!result.Ok && !session.IsOver)
                {
                    Abort($"step '{step.Id}'", result.Reason);
                    yield break;
                }
                yield return null;
            }

            foreach (string missing in pendingChecks)
                report.Fail("missing interaction check", $"{scene}: {missing}");
            report.Check(orderOk && expectedNext == stepCount, "objective order", $"{scene} {expectedNext}/{stepCount} in sequence");
            if (scene == "ForgottenCity")
                report.Check(input.Tutorials.SetEquals(new[] { "fc_tut_move", "fc_tut_run", "fc_tut_jump", "fc_tut_crouch", "fc_tut_look" }),
                    "all tutorial behaviors exercised");
            report.Info($"{scene} NPC states seen: {(left() ? lastNpcStates : npcs.States)}; shots={bot.Shots} hits={bot.Hits} " +
                        $"kills={bot.Kills}");
        }

        private IEnumerator HandleStep(ObjectiveSequence.Step step, ObjectiveSystem objectives, GameSession session,
            Func<bool> left, Action<string> onExitState, E2EResult result)
        {
            result.Reset();
            int index = objectives.CurrentIndex;
            bool StepDone() => objectives.CurrentIndex != index || session.IsOver || left();

            switch (step.Kind)
            {
                case ObjectiveSequence.Kind.CollectItem when step.Id == Inventory.AxeItemId:
                    yield return TakeCityAxe(result);
                    if (result.Ok) yield return RoadFight(result);
                    yield break;
                case ObjectiveSequence.Kind.CollectItem:
                {
                    Pickup source = FindPickupFor(step.Id);
                    if (!source)
                    {
                        result.Reason = $"no pickup provides '{step.Id}' and the player lacks it (softlock)";
                        yield break;
                    }
                    if (step.Id == "weapon")
                    {
                        if (SceneManager.GetActiveScene().name == "ForgottenCity")
                        {
                            // The old security desk was at city z 25. The pistol now waits deeper in the city.
                            report.Check(CityZ(bot.Position) > 50f && CityZ(source.transform.position) > 90f && bot.Alive &&
                                         !bot.Inventory.HasWeapon && bot.Teleports == 0, "walked past the depot unarmed", bot.Position.ToString());
                            meleeKillsBeforePistol = bot.MeleeKills;
                        }
                        yield return bot.Interact(source, source.GetComponent<Collider>(), result, false, () => input.Weapon(source));
                        if (SceneManager.GetActiveScene().name == "ForgottenCity")
                            report.Check(meleeKillsBeforePistol > 0, "melee fights come before the pistol",
                                $"kills with the axe={bot.MeleeKills}, hp={bot.Health.Current}/{bot.Health.Maximum}", E2EEvidence.VirtualAction);
                        if (result.Ok && SceneManager.GetActiveScene().name == "ForgottenCity")
                        {
                            yield return WaitFrames(3);
                            npcs.CheckResidents("ForgottenCity", true);
                            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                                if (npc.IsDead) npcs.CheckBodyLiesDown(npc);
                        }
                        if (result.Ok) yield return CollectSupplies();
                    }
                    else
                    {
                        yield return bot.Interact(source, source.GetComponent<Collider>(), result);
                        report.Check(result.Ok && !source.gameObject.activeSelf && bot.Inventory.HasItem(step.Id),
                            "objective pickup", step.Id, E2EEvidence.InputBypass);
                    }
                    if (result.Ok) pendingChecks.Remove(step.Id);
                    yield break;
                }
                case ObjectiveSequence.Kind.Survive:
                    yield return Survive(objectives, session, result);
                    if (result.Ok) pendingChecks.Remove(step.Id);
                    yield break;
                case ObjectiveSequence.Kind.Transmit:
                    yield return Transmit(objectives, result);
                    if (result.Ok) pendingChecks.Remove(step.Id);
                    yield break;
                case ObjectiveSequence.Kind.Evacuate:
                    yield return Evacuate(objectives, session, result, false);
                    if (result.Ok) pendingChecks.Remove(step.Id);
                    yield break;
            }

            // Event step: find whatever reports this id.
            foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
                if (device.EventId == step.Id)
                {
                    if (step.Id == "fh_panel")
                    {
                        var serviceDoor = FindFirstObjectByType<Door>();
                        report.Check(bot.Inventory.HasQuestItem("fuse") && serviceDoor &&
                            !serviceDoor.TryInteract(bot.Inventory) && !serviceDoor.IsOpen,
                            "service door stays locked after collecting fuse", step.Id, E2EEvidence.ApiProbe);
                    }
                    bool wired = device.TryGetComponent(out WirePuzzle puzzle);
                    // Scenarios about the alarm press the button with everyone alive, as before the panel existed.
                    if (wired && scenario is "awakening-direct" or "aw-single-fresh" or "aw-single-carried")
                    {
                        yield return bot.Interact(device, device.GetComponent<Collider>(), result, true, () => StartGenerator(device));
                        result.Ok = device.IsActivated;
                        result.Reason = result.Ok ? "" : "generator did not start";
                        wired = false;
                    }
                    else if (wired)
                    {
                        // Nobody works on cables with an enemy at the back: reach the device, then deal with who followed.
                        yield return ShakeOff(device.transform.position);
                        yield return bot.Interact(device, device.GetComponent<Collider>(), result);
                    }
                    else
                        yield return bot.Interact(device, device.GetComponent<Collider>(), result);
                    // The generator opens its cable panel first. An enemy hit closes it, like for any player.
                    if (result.Ok && wired)
                    {
                        for (int attempt = 0; attempt < 6 && !device.IsActivated && bot.Alive; attempt++)
                        {
                            if (!puzzle.IsOpen)
                            {
                                yield return ShakeOff(device.transform.position);
                                yield return bot.Interact(device, device.GetComponent<Collider>(), result);
                            }
                            yield return ConnectCables(puzzle);
                            yield return WaitSeconds(1.2f);
                        }
                        result.Ok = device.IsActivated;
                        result.Reason = result.Ok ? "" : $"cable panel not finished, {puzzle.ConnectedCount}/{WirePuzzle.WireCount}";
                    }
                    if (step.Id == "fh_panel")
                        report.Check(device.IsActivated && bot.Inventory.HasQuestItem("fh_panel_online"),
                            "installed fuse recorded in inventory");
                    if (result.Ok) pendingChecks.Remove(step.Id);
                    if (step.Id == "aw_generator")
                    {
                        // Hold fire: gunshots would lure the receivers away from the alarm being measured. The bot
                        // still heals from its own kits here, by the same rule it follows everywhere else.
                        bot.Stop();
                        while (npcs.Waiting && !session.IsOver)
                        {
                            bot.MaybeUseKit();
                            yield return null;
                        }
                        npcs.CheckGenerator();
                        bot.CombatEnabled = true;
                        if (ChapterCarryOver.HasState)
                            yield return CollectSupplies();
                    }
                    yield break;
                }
            foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
                if (door.EventId == step.Id)
                {
                    var probe = new NavMeshPath();
                    // Slide moves the panel vertically. Both probes must use the same points on the floor.
                    bool sampled = DoorEndpoints(door, out Vector3 from, out Vector3 to);
                    bool blocked = sampled && NavMesh.CalculatePath(from, to, NavMesh.AllAreas, probe) &&
                                   (probe.status == NavMeshPathStatus.PathPartial || E2EPlayerBot.PathLength(probe) > 10f);
                    string before = sampled ? probe.status.ToString() : "no endpoints";
                    yield return bot.Interact(door, door.GetComponent<Collider>(), result);
                    if (result.Ok)
                    {
                        yield return WaitSeconds(1f);
                        report.Check(door.IsOpen, "door opens", door.name);
                        bool cleared = sampled && NavMesh.CalculatePath(from, to, NavMesh.AllAreas, probe) &&
                                       probe.status == NavMeshPathStatus.PathComplete && E2EPlayerBot.PathLength(probe) <= 10f;
                        report.Check(blocked && cleared, "door clears NavMesh path",
                            $"{door.name} {from:F1} to {to:F1}: {before} -> {probe.status}");
                        pendingChecks.Remove(step.Id);
                    }
                    yield break;
                }
            foreach (ObjectiveZone zone in FindObjectsByType<ObjectiveZone>(FindObjectsSortMode.None))
                if (zone.EventId == step.Id)
                {
                    if (step.Id == "fc_tut_move")
                    {
                        yield return WaitForTitle();
                        yield return AxeInView(FindPickupFor(Inventory.AxeItemId), "axe is in the first view of the game", "axe-first-view");
                    }
                    if (step.Id.StartsWith("fc_tut_", StringComparison.Ordinal))
                        yield return input.Tutorial(step.Id);
                    yield return WalkInto(zone.GetComponent<Collider>(), StepDone, result, step.Id == "fc_tut_run");
                    yield break;
                }
            foreach (ChapterExit exit in FindObjectsByType<ChapterExit>(FindObjectsSortMode.None))
                if (exit.EventId == step.Id)
                {
                    if (exit.gameObject.scene != SceneManager.GetActiveScene()) continue;
                    // Walk up to the closed door like any other place, then on through it.
                    Vector3 front = exit.PassageOrigin - exit.PassageForward * 3f;
                    if (!bot.TryReachablePoint(front, 3f, out Vector3 point, out _))
                    {
                        result.Reason = $"{exit.name} has no reachable point before its door";
                        yield break;
                    }
                    yield return bot.MoveTo(point, 0.5f, 120f, false, result, left);
                    if (!result.Ok) yield break;
                    onExitState?.Invoke(lastPlayerState);
                    yield return WalkThrough(exit);
                    result.Ok = left();
                    if (!result.Ok) result.Reason = $"the door of {step.Id} did not lead into the next chapter";
                    yield break;
                }

            result.Reason = $"nothing in the scene reports event '{step.Id}' (softlock)";
        }

        private IEnumerator WalkInto(Collider volume, Func<bool> done, E2EResult result, bool sprint)
        {
            Vector3 centre = volume.bounds.center;
            if (!bot.TryReachablePoint(centre, 3f, out Vector3 point, out _))
            {
                result.Reset();
                result.Reason = $"{volume.name} has no reachable NavMesh point";
                yield break;
            }
            yield return bot.MoveTo(point, 0.4f, 120f, sprint, result, done);
            if (!result.Ok)
                yield break;
            // Inside the walkable part but the trigger has not fired: step towards the volume centre.
            for (float t = 0f; t < 3f && !done(); t += Time.deltaTime)
            {
                Vector3 offset = centre - bot.Position;
                bot.Look(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 12f);
                bot.Motor.ScriptedMove = E2EPlayerBot.Flat(offset) > 0.3f ? Vector2.up : Vector2.zero;
                yield return null;
            }
            bot.Stop();
            result.Ok = done();
            if (!result.Ok)
                result.Reason = $"entered {volume.name} area but its event did not fire";
        }

        private static bool DoorEndpoints(Door door, out Vector3 from, out Vector3 to)
        {
            // Probe across the panel: along its thinnest horizontal axis.
            Vector3 scale = door.transform.lossyScale;
            Vector3 across = Mathf.Abs(scale.x) < Mathf.Abs(scale.z) ? door.transform.right : door.transform.forward;
            Vector3 a = door.transform.position + across * 2f;
            Vector3 b = door.transform.position - across * 2f;
            from = to = default;
            if (!NavMesh.SamplePosition(a, out NavMeshHit ha, 1.5f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(b, out NavMeshHit hb, 1.5f, NavMesh.AllAreas))
                return false;
            from = ha.position;
            to = hb.position;
            return Vector3.Dot(from - door.transform.position, across) > 0 &&
                   Vector3.Dot(to - door.transform.position, across) < 0;
        }

        // Aim at the visible front of a drawer or door leaf, not at an inner panel hidden behind the carcass.
        private static Collider StorageFace(OpenableContainer box)
        {
            foreach (string name in new[] { "Front", "Leaf" })
            {
                Transform face = box.transform.Find(name);
                if (face && face.TryGetComponent(out Collider collider))
                    return collider;
            }
            return box.GetComponentInChildren<Collider>();
        }

        private static OpenableContainer FindOwner(Pickup pickup)
        {
            foreach (var box in FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None))
                if (box.Owns(pickup)) return box;
            return null;
        }

        private Pickup FindPickupFor(string itemId)
        {
            foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                if (pickup.isActiveAndEnabled && pickup.Config && pickup.Config.GrantsItem(itemId))
                    return pickup;
            return null;
        }

        private int meleeKillsBeforePistol;

        // The axe stands on a stump beside the road just after the start, well before the pistol in the market.
        private IEnumerator TakeCityAxe(E2EResult result)
        {
            Pickup source = null;
            foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                if (pickup.Config && pickup.Config.ItemKind == PickupConfig.Kind.Axe) source = pickup;
            Pickup pistol = FindPickupFor("weapon");
            report.Check(source && pistol && !bot.Inventory.HasAxe && !bot.Inventory.HasWeapon &&
                         source.transform.position.z < pistol.transform.position.z - 50f, "axe comes well before the pistol",
                source ? source.transform.position.ToString() : "no axe pickup");
            if (!source) yield break;
            yield return AxeInView(source, "axe is marked on the way", "axe-from-the-road");
            yield return bot.Interact(source, source.GetComponent<Collider>(), result, false, () => input.Axe(source));
            report.Check(result.Ok && bot.Inventory.HasAxe && bot.Teleports == 0, "axe taken on the road", result.Reason);
            if (result.Ok) pendingChecks.Remove("axe");
        }

        /// <summary>The axe must be marked on screen, not only exist. The picture is what the player sees, HUD included.</summary>
        private IEnumerator AxeInView(Pickup axe, string label, string picture)
        {
            var hud = FindFirstObjectByType<UI.SessionHud>();
            if (picture == "axe-from-the-road") // a player looks at what the objective names
                for (int i = 0; i < 12; i++)
                {
                    bot.AimAt(axe.transform.position);
                    yield return null;
                }
            yield return WaitSeconds(0.4f);
            Vector3 at = Camera.main.WorldToViewportPoint(axe.transform.position);
            bool inFrame = at.z > 0f && at.x > 0.05f && at.x < 0.95f && at.y > 0.05f && at.y < 0.95f;
            report.Check(hud && hud.ItemMarkerVisible && inFrame, label,
                $"{Vector3.Distance(bot.Position, axe.transform.position):F1} m away, in the picture at {at.x:F2}, {at.y:F2}");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "E2E"));
            Directory.CreateDirectory(folder);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, picture + ".png"));
            yield return WaitFrames(3);
        }

        /// <summary>Pickups of the running chapter, inactive ones included. Older chapters stay in memory, switched off.</summary>
        private static IEnumerable<Pickup> ChapterPickups()
        {
            Scene scene = SceneManager.GetActiveScene();
            return FindObjectsByType<Pickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(p => p.gameObject.scene == scene);
        }

        /// <summary>Fights whoever is after the player near a place, until nobody has been for a second.</summary>
        private IEnumerator ShakeOff(Vector3 place)
        {
            bool before = bot.CombatEnabled;
            bot.CombatEnabled = true;
            float quietSince = Time.time;
            int kills = bot.Kills;
            // Fights on the way as well. Walking through the whole basement without hitting back got the bot killed
            // on Windows by two enemies who caught up with it, which no player would let happen.
            yield return bot.MoveTo(place, 3f, 90f, false, new E2EResult());
            quietSince = Time.time;
            yield return bot.Hold(place, () =>
            {
                if (bot.FindThreat()) quietSince = Time.time;
                return Time.time - quietSince > 1f;
            }, 40f);
            bot.Stop();
            bot.CombatEnabled = before;
            if (bot.Kills <= kills) yield break;
            npcs.ReceiversKilled = true;
            report.Info($"fought before the cable panel: {bot.Kills - kills} kills, {E2EPlayerBot.Describe(bot.Health, bot.Inventory)}");
        }

        // Every supply must be tried. A full inventory must explicitly refuse without consuming the pickup.
        private IEnumerator CollectSupplies()
        {
            var pending = new List<Pickup>();
            foreach (Pickup pickup in ChapterPickups())
            {
                if (!pickup.Config)
                    report.Fail("pickup config", pickup.name);
                else if (pickup.Config.ItemKind is not (PickupConfig.Kind.QuestItem or PickupConfig.Kind.Weapon or PickupConfig.Kind.Axe))
                    pending.Add(pickup);
            }
            string scene = SceneManager.GetActiveScene().name;
            // One pack more in the hospital, in Awakening and on the roof since TLS-FINAL-HUMAN-PLAYTEST-POLISH-01 (6, 4 and 14 before).
            int expected = scene switch { "SilentHospital" => 7, "Awakening" => 5, "LastSignal" => 15, _ => 12 };
            report.Check(pending.Count == expected, "supply count", $"{pending.Count}/{expected}");
            var result = new E2EResult();
            while (pending.Count > 0)
            {
                Pickup best = null;
                float shortest = float.PositiveInfinity;
                foreach (var pickup in pending)
                    if (pickup.isActiveAndEnabled &&
                        bot.TryReachablePoint(pickup.transform.position, 2f, out _, out float length) && length < shortest)
                    {
                        best = pickup;
                        shortest = length;
                    }
                if (!best || !bot.Alive)
                {
                    foreach (var pickup in pending) report.Fail("unreachable or inactive supply", pickup.name);
                    yield break;
                }
                pending.Remove(best);
                // Storage loot (OVERNIGHT-PRODUCTION-01): the part must refuse to hand out loot while closed,
                // open through the real Interactor, then give exactly its own pickup.
                var box = best.GetComponentInParent<OpenableContainer>() ?? FindOwner(best);
                if (box && !box.IsOpen)
                {
                    Collider lootCollider = best.GetComponent<Collider>();
                    report.Check(lootCollider && !lootCollider.enabled, "closed storage hides loot", best.name);
                    Collider face = StorageFace(box);
                    yield return bot.Interact(box, face, result, false);
                    for (float t = 0f; t < 1.5f && box.IsMoving; t += Time.deltaTime) yield return null;
                    report.Check(result.Ok && box.IsOpen && lootCollider.enabled, "storage part opens", box.name + " " + result.Reason);
                }
                // The count baseline is sampled by the bot at the take, after any fight. Loot of a cabinet is taken from
                // in front, because an open door leaf hides the shelf from the side.
                yield return bot.Interact(best, best.GetComponent<Collider>(), result, false);
                int before = bot.CountBeforeInteract;
                var kind = best.Config.ItemKind;
                int after = bot.SupplyCount(kind);
                int cap = kind switch
                {
                    PickupConfig.Kind.Ammo => bot.Inventory.AmmoCapacity,
                    PickupConfig.Kind.HealthKit => bot.Inventory.KitCapacity,
                    _ => bot.Inventory.BottleCapacity
                };
                int grant = kind == PickupConfig.Kind.Ammo ? best.Config.AmmoAmount : 1;
                bool full = before == cap;
                bool ok = full ? !result.Ok && after == cap && best.isActiveAndEnabled :
                    before >= 0 && result.Ok && after > before && after == Mathf.Min(before + grant, cap) && !best.gameObject.activeSelf;
                report.Check(ok, full ? "pickup refused at capacity" : "pickup collected",
                    $"{best.name}: {before}->{after}/{cap} {result.Reason}", E2EEvidence.InputBypass);
            }
            pendingChecks.Remove("supplies");
        }

        // ================================================================ final chapter

        private IEnumerator Survive(ObjectiveSystem objectives, GameSession session, E2EResult result)
        {
            result.Reset();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            var radio = FindFirstObjectByType<SignalTerminal>();
            Vector3 holdPoint = spawner && spawner.RallyPoint ? spawner.RallyPoint.position : bot.Position;
            report.Check(objectives.TimeRemaining > 0f, "survival timer started", $"{objectives.TimeRemaining:F0}s");

            report.Check(radio && spawner && spawner.HasStarted && spawner.EntryCount == RoofEntries && spawner.MaxAlive == RoofCap,
                "radio starts configured wave", spawner ? $"entries {spawner.EntryCount}, max alive {spawner.MaxAlive}" : "no spawner");
            if (radio && spawner)
            {
                int spawned = spawner.SpawnedCount;
                report.Intervention(E2EEvidence.ApiProbe, "repeat radio activation and spawner Begin");
                report.Check(!radio.TryInteract(bot.Inventory), "radio activates once", radio.Prompt, E2EEvidence.ApiProbe);
                spawner.Begin();
                report.Check(spawner.SpawnedCount == spawned, "wave starts once", $"spawned {spawner.SpawnedCount}", E2EEvidence.ApiProbe);
            }

            float pauseAt = Time.time + 8f;
            yield return bot.Hold(holdPoint, () => session.IsOver || objectives.IsComplete || Time.time >= pauseAt, 30f);
            if (session.IsPlaying)
                yield return PauseProbe(session, objectives, spawner);
            else
                report.Fail("pause coverage", "session ended before pause");

            yield return bot.Hold(holdPoint, () => session.IsOver || objectives.IsComplete || IsEvacuating(objectives), 400f);
            result.Ok = session.IsOver || IsEvacuating(objectives);
            if (!result.Ok)
                result.Reason = "survival ended without evacuation or defeat";
            CheckWave(spawner);
        }

        private void CheckWave(EnemyWaveSpawner spawner)
        {
            if (!spawner)
            {
                report.Fail("wave", "missing spawner");
                return;
            }
            report.Check(spawner.SpawnedCount + spawner.SkippedCount <= spawner.EntryCount, "wave bounded",
                $"spawned {spawner.SpawnedCount}, skipped {spawner.SkippedCount}, entries {spawner.EntryCount}");
            report.Check(spawner.SkippedCount == 0, "no unreachable spawn points", $"skipped {spawner.SkippedCount}");
            npcs.CheckWave(spawner, true);
        }

        private IEnumerator PauseProbe(GameSession session, ObjectiveSystem objectives, EnemyWaveSpawner spawner)
        {
            yield return input.Tap(Key.Escape);
            float timer = objectives.TimeRemaining;
            int spawned = spawner ? spawner.SpawnedCount : 0;
            var positions = new Dictionary<NpcBrain, Vector3>();
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                if (!npc.IsDead) positions[npc] = npc.transform.position;
            for (int i = 0; i < 100; i++)
                yield return null;
            float moved = 0f;
            foreach (var pair in positions)
                moved = !pair.Key || pair.Key.IsDead ? float.PositiveInfinity :
                    Mathf.Max(moved, Vector3.Distance(pair.Value, pair.Key.transform.position));
            report.Check(session.State == GameState.Paused && Time.timeScale == 0f, "pause state", $"{session.State} timeScale={Time.timeScale}", E2EEvidence.VirtualKey);
            report.Check(Mathf.Approximately(timer, objectives.TimeRemaining), "timer frozen in pause", $"{timer:F2} -> {objectives.TimeRemaining:F2}");
            report.Check(positions.Count > 0 && moved < 0.01f, "NPCs frozen in pause", $"max move {moved:F3} m over 100 frames");
            report.Check(spawner && spawner.SpawnedCount == spawned, "no spawns in pause");
            yield return PauseMenuChecks(session);
            yield return input.Tap(Key.Escape);
            bool resumed = session.IsPlaying && Time.timeScale == 1f;
            report.Check(resumed, "resume", $"{session.State}", E2EEvidence.VirtualKey);
            if (!resumed) aborted = true;
            else
            {
                yield return WaitFrames(2);
                CheckResumed();
            }
        }

        private void TrackStates(GameSession session, List<string> states)
        {
            void Changed(GameState previous, GameState next) => states.Add(next.ToString());
            session.StateChanged += Changed;
            unsubscribe.Add(() => session.StateChanged -= Changed);
        }

        private IEnumerator FinalChapter()
        {
            string entry = lastPlayerState;
            int loadsBefore = sceneLoads;
            var session = FindFirstObjectByType<GameSession>();
            var states = new List<string>();
            TrackStates(session, states);
            yield return RunObjectives(() => sceneLoads != loadsBefore, null);
            if (aborted)
                yield break;
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Check(session.State == GameState.Won && objectives.IsComplete && objectives.TimeRemaining == 0 && states.FindAll(s => s == "Won").Count == 1, "single victory at the final objective", $"{session.State}, timer {objectives.TimeRemaining:F1}");
            report.Check(!states.Contains("Lost"), "no defeat with victory", string.Join(">", states));
            yield return WaitFrames(3);
            CheckEndScreen(true);
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage after victory");
            int hp = bot.Health.Current;
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(2);
            report.Check(session.State == GameState.Won, "victory is final", $"{session.State} (player hp before {hp})", E2EEvidence.ApiProbe);

            yield return RestartAndCheck(session, entry, "after victory");
            if (aborted)
                yield break;

            // Deliberate defeat: transmit, then stand still without fighting or healing.
            session = FindFirstObjectByType<GameSession>();
            objectives = FindFirstObjectByType<ObjectiveSystem>();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            states.Clear();
            TrackStates(session, states);
            var result = new E2EResult();
            yield return Transmit(objectives, result);
            if (!result.Ok)
            {
                Abort("radio before defeat run", result.Reason);
                yield break;
            }
            bot.CombatEnabled = false;
            bot.UseKits = false;
            bot.Stop();
            float end = Time.time + 200f;
            while (!session.IsOver && Time.time < end)
                yield return null;
            bot.CombatEnabled = true;
            bot.UseKits = true;
            if (session.State == GameState.Won)
                report.Fail("defeat run", "idle player survived the whole timer; defeat not exercised");
            else
            {
                npcs.CheckWave(spawner, false);
                report.Check(session.State == GameState.Lost && states.FindAll(s => s == "Lost").Count == 1 && bot.Health.IsDead, "defeat on death", $"{session.State}");
                float timer = objectives.TimeRemaining;
                int spawned = spawner.SpawnedCount;
                yield return WaitSeconds(0.5f);
                for (int i = 0; i < 150; i++)
                    yield return null;
                report.Check(!objectives.IsComplete && Mathf.Approximately(timer, objectives.TimeRemaining),
                    "timer stops after defeat", $"{timer:F1} -> {objectives.TimeRemaining:F1}");
                report.Check(spawner.SpawnedCount == spawned, "no spawns after defeat", $"{spawned} -> {spawner.SpawnedCount}");
                report.Check(!states.Contains("Won"), "no victory with defeat", string.Join(">", states));
                CheckEndScreen(false);
            }
            // The defeat restart uses the end screen's Restart Chapter button; the victory restart used R.
            yield return RestartAndCheck(session, entry, "after defeat", Key.Enter);
        }

        private IEnumerator RestartAndCheck(GameSession session, string entry, string label, Key key = Key.R)
        {
            string scene = SceneManager.GetActiveScene().name;
            int before = sceneLoads;
            yield return input.Tap(key);
            for (int i = 0; i < 300 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(4);
            if (!bot.Bind())
            {
                Abort("restart " + label, "no player after restart");
                yield break;
            }
            var newSession = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            var radio = FindFirstObjectByType<ObjectiveSwitch>();
            var terminal = FindFirstObjectByType<SignalTerminal>();
            string state = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            report.Check(sceneLoads == before + 1 && session != newSession && SceneManager.GetActiveScene().name == scene,
                "restart reloads chapter " + label, key == Key.R ? "R" : "Restart Chapter button (Enter)", E2EEvidence.VirtualKey);
            report.Check(!bot.Weapon.IsReloading && state == entry, "restart restores entry state " + label, $"entry {entry} -> {state}");
            report.Check(newSession.IsPlaying && Time.timeScale == 1f, "restart resumes play " + label);
            report.Check(objectives.CurrentIndex == 0 && (!radio || !radio.IsActivated) && (!spawner || !spawner.HasStarted) &&
                         (scene != "LastSignal" || terminal && !terminal.IsOpen && objectives.CanTransmit(terminal)),
                "restart resets objectives " + label);
            RestartAudioCheck(scene, label);
        }
    }
}
#endif
