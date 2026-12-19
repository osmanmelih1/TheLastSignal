#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;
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
    public sealed class E2ERunner : MonoBehaviour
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
        private string lastPlayerState = "";
        private int consoleErrors;
        private int consoleWarnings;
        private readonly Dictionary<HearingSensor, int> heardBaseline = new();
        private readonly List<(HearingSensor sensor, int baseline, float due, string label)> pendingHearing = new();
        private readonly List<(NpcBrain npc, Vector3 source, float startDistance, float due)> pendingReaction = new();
        private bool collectSuppliesFirst = true;
        private readonly HashSet<NpcBrain> trackedNpcs = new();
        private readonly HashSet<string> npcStatesSeen = new();
        private readonly HashSet<string> warningsSeen = new();
        private float nextNpcScan;

        /// <summary>Starts a run. Scenario "all" runs "full" (ForgottenCity to LastSignal) then "awakening-direct".</summary>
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
            Application.logMessageReceived += HandleLog;
            SoundBus.Subscribe(HandleSound);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            Application.logMessageReceived -= HandleLog;
            SoundBus.Unsubscribe(HandleSound);
            if (Active == this)
                Active = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => sceneLoads++;

        private void HandleLog(string message, string stackTrace, LogType type)
        {
            // Messages before the run started (report not created yet) belong to whatever launched it.
            if (report == null || message.StartsWith("[E2E]"))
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

        // Every NPC that can hear an alarm must register it (checked half a second later against last frame's count).
        private void HandleSound(SoundEvent sound)
        {
            if (sound.Kind != SoundKind.Alarm || report == null)
                return;
            int alive = 0, inRange = 0;
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
            {
                if (npc.IsDead || !npc.TryGetComponent(out HearingSensor sensor))
                    continue;
                alive++;
                if (!sensor.CanHear(sound))
                    continue;
                inRange++;
                heardBaseline.TryGetValue(sensor, out int baseline);
                pendingHearing.Add((sensor, baseline, Time.time + 0.5f, $"{npc.name} hears alarm from {sound.Source?.name}"));
                // Only the first alarm source is a meaningful reaction test; the wave cues repeat at the rally point.
                if (!(sound.Source && sound.Source.GetComponent<EnemyWaveSpawner>()))
                    pendingReaction.Add((npc, sound.Position, Vector3.Distance(npc.transform.position, sound.Position), Time.time + 8f));
            }
            report.Info($"alarm from {sound.Source?.name} radius {sound.Radius:F0}: {inRange} of {alive} living NPCs in hearing range");
        }

        private void LateUpdate()
        {
            if (bot != null && bot.Player)
                lastPlayerState = E2EPlayerBot.Describe(bot.Health, bot.Inventory);

            for (int i = pendingHearing.Count - 1; i >= 0; i--)
            {
                var entry = pendingHearing[i];
                if (!entry.sensor)
                {
                    pendingHearing.RemoveAt(i);
                    continue;
                }
                if (Time.time < entry.due)
                    continue;
                report.Check(entry.sensor.HeardCount > entry.baseline, "alarm heard", entry.label);
                pendingHearing.RemoveAt(i);
            }

            for (int i = pendingReaction.Count - 1; i >= 0; i--)
            {
                var entry = pendingReaction[i];
                if (!entry.npc || entry.npc.IsDead)
                {
                    pendingReaction.RemoveAt(i);
                    report.Info("alarm reaction not measured: NPC died first");
                    continue;
                }
                float distance = Vector3.Distance(entry.npc.transform.position, entry.source);
                bool reacted = distance < entry.startDistance - 2f || entry.npc.State is NpcState.Chase or NpcState.Attack;
                if (!reacted && Time.time < entry.due)
                    continue;
                pendingReaction.RemoveAt(i);
                report.Check(reacted, "alarm draws NPC",
                    $"{entry.npc.name} {entry.startDistance:F1} m -> {distance:F1} m from the alarm, {entry.npc.State}");
            }

            if (Time.time >= nextNpcScan)
            {
                nextNpcScan = Time.time + 0.5f;
                heardBaseline.Clear();
                foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                {
                    if (trackedNpcs.Add(npc))
                    {
                        npcStatesSeen.Add(npc.State.ToString());
                        npc.StateChanged += (_, next) => npcStatesSeen.Add(next.ToString());
                    }
                }
            }
            foreach (NpcBrain npc in trackedNpcs)
                if (npc && npc.TryGetComponent(out HearingSensor sensor))
                    heardBaseline[sensor] = sensor.HeardCount;
        }

        // ================================================================ run

        private readonly Stack<IEnumerator> steps = new();
        private float startTime;
        private int frames;

        private void Start()
        {
            report = new E2EReport();
            bot = new E2EPlayerBot(report);
            Time.captureFramerate = CaptureFramerate;
            Application.runInBackground = true;
            report.Info($"scenario={scenario} unity={Application.unityVersion} platform={Application.platform} " +
                        $"captureFramerate={CaptureFramerate}");
            report.Info("Coverage: gameplay rules, AI, physics, triggers, objectives, carry-over, pause, restart and outcomes " +
                        "with bot input below the device layer. Not covered: keyboard/mouse devices, Hold E timing, " +
                        "Escape/R keys, animation, visuals, audio, HUD readability, frame rate, second PC.");
            Application.logMessageReceived -= HandleStartupLog;
            foreach (string error in startupErrors)
                report.Fail("startup console clean", error);
            foreach (string warning in startupWarnings)
                report.Info("startup console warning: " + warning);
            startupErrors.Clear();
            startupWarnings.Clear();
            startTime = Time.unscaledTime;
            IEnumerator body = scenario switch
            {
                "full" => FullPlaythrough(),
                "awakening-direct" => AwakeningDirect(),
                "final" => FinalDirect(),
                "all" => All(),
                _ => null
            };
            if (body == null)
            {
                report.Fail("scenario", $"unknown scenario '{scenario}' (use all, full, awakening-direct or final)");
                aborted = true;
                return;
            }
            steps.Push(body);
        }

        // The scenario steps are iterators run on an explicit stack from Update, one frame per "yield return null".
        // Unity coroutines are not used: they did not resume while Time.timeScale was 0 (paused, won or lost)
        // during editor frame stepping, which stalled the first versions of this runner.
        private void Update()
        {
            if (Finished || steps.Count == 0 && report == null)
                return;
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
            steps.Clear();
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
            bot?.Release();
            Time.captureFramerate = 0;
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
                Debug.LogWarning("[E2E] could not write report: " + exception.Message);
            }
            Debug.Log($"[E2E] {LastSummary}. Report: {LastReportPath}");
            Finished = true;

            if (!quitWhenDone)
                return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(report.Failed == 0 ? 0 : 1);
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
            aborted = true;
        }

        // ================================================================ scenarios

        private IEnumerator FullPlaythrough()
        {
            report.Info("=== scenario full: new game from ForgottenCity to LastSignal victory, restart, defeat, restart");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "load ForgottenCity as a new game");
            yield return LoadScene(ChapterOrder[0]);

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
                    yield break;
                }

                int loadsBefore = sceneLoads;
                string exitState = null;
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
                string next = SceneManager.GetActiveScene().name;
                ChapterCarryOver.TryGet(next, out PlayerSnapshot stored);
                report.Check(E2EPlayerBot.Describe(stored) == exitState, "carry-over stored at exit",
                    $"{expected} exit {exitState} -> stored {E2EPlayerBot.Describe(stored)}");
            }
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
            // Keep the Awakening NPCs alive until the generator alarm so the alarm reaction is exercised:
            // no detour for supplies and no shooting until the generator runs.
            var generator = FindFirstObjectByType<ObjectiveSwitch>();
            bot.CombatEnabled = false;
            collectSuppliesFirst = false;
            if (generator)
                generator.Activated += () => bot.CombatEnabled = true;
            report.Info("awakening-direct: bot holds fire and skips supplies until the generator alarm");
            int loadsBefore = sceneLoads;
            yield return RunObjectives(() => sceneLoads != loadsBefore, null);
            bot.CombatEnabled = true;
            collectSuppliesFirst = true;
            yield return WaitFrames(3);
            report.Check(SceneManager.GetActiveScene().name == "LastSignal", "direct Awakening completes",
                $"active {SceneManager.GetActiveScene().name}");
        }

        // ================================================================ chapter flow

        private IEnumerator LoadScene(string name)
        {
            int before = sceneLoads;
            SceneManager.LoadScene(name);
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

        /// <summary>Binds the bot and checks the chapter's starting state.</summary>
        private IEnumerator EnterChapter(string carriedFromScene)
        {
            yield return WaitFrames(3);
            string scene = SceneManager.GetActiveScene().name;
            report.Info($"--- chapter {scene}");
            npcStatesSeen.Clear();
            trackedNpcs.Clear();
            pendingHearing.Clear();
            pendingReaction.Clear();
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
            foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (pickup.Config && pickup.Config.IsOwnedBy(bot.Inventory))
                    report.Check(!pickup.gameObject.activeInHierarchy, "owned item pickup hidden", pickup.name);

            ProbeLockedInteractables();
            report.Info($"objectives start at step {objectives.CurrentIndex + 1}/{objectives.StepCount}");
        }

        /// <summary>Doors and switches whose prerequisite is missing must refuse to open (rule probe).</summary>
        private void ProbeLockedInteractables()
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
            {
                if (door.IsOpen || string.IsNullOrEmpty(door.EventId) || objectives.IsAvailable(door.EventId))
                    continue;
                report.Intervention(E2EEvidence.ApiProbe, "try a locked door directly");
                report.Check(!door.TryInteract(bot.Inventory), "door locked before its step", $"{door.name}: '{door.Prompt}'");
            }
            foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
            {
                if (device.IsActivated || objectives.IsAvailable(device.EventId))
                    continue;
                report.Intervention(E2EEvidence.ApiProbe, "try a switch before its step");
                report.Check(!device.TryInteract(bot.Inventory), "switch refuses before its step", $"{device.name}: '{device.Prompt}'");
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
            objectives.StepCompleted += index =>
            {
                if (index != expectedNext)
                {
                    orderOk = false;
                    report.Fail("objective order", $"completed step {index}, expected {expectedNext}");
                }
                expectedNext = index + 1;
            };

            if (collectSuppliesFirst)
                yield return CollectSupplies(35f);
            string scene = SceneManager.GetActiveScene().name;
            int lastIndex = -1;
            float stepStart = Time.time;
            var result = new E2EResult();

            while (!aborted && !left())
            {
                if (!session || session.IsOver)
                    break;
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

            report.Check(orderOk, "objective order", $"{scene} steps completed in sequence");
            report.Info($"{scene} NPC states seen: {string.Join(",", npcStatesSeen)}; shots={bot.Shots} hits={bot.Hits} " +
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
                case ObjectiveSequence.Kind.CollectItem:
                {
                    Pickup source = FindPickupFor(step.Id);
                    if (!source)
                    {
                        result.Reason = $"no pickup provides '{step.Id}' and the player lacks it (softlock)";
                        yield break;
                    }
                    yield return bot.Interact(source, source.GetComponent<Collider>(), result);
                    yield break;
                }
                case ObjectiveSequence.Kind.Survive:
                    yield return Survive(objectives, session, result);
                    yield break;
            }

            // Event step: find whatever reports this id.
            foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
                if (device.EventId == step.Id)
                {
                    yield return bot.Interact(device, device.GetComponent<Collider>(), result);
                    yield break;
                }
            foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
                if (door.EventId == step.Id)
                {
                    var probe = new NavMeshPath();
                    bool blockedBefore = DoorBlocksPath(door, probe);
                    yield return bot.Interact(door, door.GetComponent<Collider>(), result);
                    if (result.Ok)
                    {
                        yield return WaitSeconds(1f);
                        report.Check(door.IsOpen, "door opens", door.name);
                        if (blockedBefore)
                            report.Check(!DoorBlocksPath(door, probe), "door clears NavMesh path", door.name);
                        else
                            report.Info($"{door.name}: NavMesh path through the closed door was not blocked; path check skipped");
                    }
                    yield break;
                }
            foreach (ObjectiveZone zone in FindObjectsByType<ObjectiveZone>(FindObjectsSortMode.None))
                if (zone.EventId == step.Id)
                {
                    yield return WalkInto(zone.GetComponent<Collider>(), StepDone, result, step.Id == "fc_tut_run");
                    yield break;
                }
            foreach (ChapterExit exit in FindObjectsByType<ChapterExit>(FindObjectsSortMode.None))
                if (exit.EventId == step.Id)
                {
                    Collider volume = exit.GetComponent<Collider>();
                    // Record the state on the frame before the exit trigger can fire.
                    yield return WalkInto(volume, () =>
                    {
                        if (!left())
                            onExitState?.Invoke(lastPlayerState);
                        return left() || exit.Reached;
                    }, result, false);
                    if (result.Ok && !left() && !exit.TransitionEnabled)
                        report.Info($"{exit.name} reached; transition disabled");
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
                bot.Camera.SetLook(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 12f);
                bot.Motor.ScriptedMove = E2EPlayerBot.Flat(offset) > 0.3f ? Vector2.up : Vector2.zero;
                yield return null;
            }
            bot.Stop();
            result.Ok = done();
            if (!result.Ok)
                result.Reason = $"entered {volume.name} area but its event did not fire";
        }

        private bool DoorBlocksPath(Door door, NavMeshPath probe)
        {
            // Probe across the panel: along its thinnest horizontal axis.
            Vector3 scale = door.transform.lossyScale;
            Vector3 across = Mathf.Abs(scale.x) < Mathf.Abs(scale.z) ? door.transform.right : door.transform.forward;
            Vector3 a = door.transform.position + across * 2f;
            Vector3 b = door.transform.position - across * 2f;
            if (!NavMesh.SamplePosition(a, out NavMeshHit ha, 1.5f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(b, out NavMeshHit hb, 1.5f, NavMesh.AllAreas))
                return false;
            NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, probe);
            return probe.status != NavMeshPathStatus.PathComplete || E2EPlayerBot.PathLength(probe) > 10f;
        }

        private Pickup FindPickupFor(string itemId)
        {
            foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                if (pickup.isActiveAndEnabled && pickup.Config && pickup.Config.GrantsItem(itemId))
                    return pickup;
            return null;
        }

        /// <summary>Collects ammo, kits and bottles reachable within <paramref name="maxPath"/> metres, nearest first.</summary>
        private IEnumerator CollectSupplies(float maxPath)
        {
            var tried = new HashSet<Pickup>();
            var result = new E2EResult();
            while (!aborted && bot.Alive)
            {
                Pickup best = null;
                float bestLength = maxPath;
                foreach (Pickup pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                {
                    if (tried.Contains(pickup) || !pickup.Config ||
                        pickup.Config.ItemKind is PickupConfig.Kind.QuestItem or PickupConfig.Kind.Weapon)
                        continue;
                    if (pickup.Config.ItemKind == PickupConfig.Kind.Bottle && bot.Inventory.Bottles >= bot.Inventory.BottleCapacity)
                        continue;
                    if (bot.TryReachablePoint(pickup.transform.position, 2f, out _, out float length) && length < bestLength)
                    {
                        best = pickup;
                        bestLength = length;
                    }
                }
                if (!best)
                    yield break;
                tried.Add(best);
                yield return bot.Interact(best, best.GetComponent<Collider>(), result, false);
                // Compare with the state on the interaction frame: fighting on the way also changes ammo.
                string after = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
                if (result.Ok)
                    report.Check(bot.StateBeforeInteract != after && !best.gameObject.activeSelf, "pickup collected",
                        $"{best.name}: {bot.StateBeforeInteract} -> {after}");
                else
                    report.Info($"pickup {best.name} not collected: {result.Reason}");
            }
        }

        // ================================================================ final chapter

        private IEnumerator Survive(ObjectiveSystem objectives, GameSession session, E2EResult result)
        {
            result.Reset();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            var radio = FindFirstObjectByType<ObjectiveSwitch>();
            Vector3 holdPoint = spawner && spawner.RallyPoint ? spawner.RallyPoint.position : bot.Position;
            report.Check(objectives.TimeRemaining > 0f, "survival timer started", $"{objectives.TimeRemaining:F0}s");

            if (radio && spawner)
            {
                int spawned = spawner.SpawnedCount;
                report.Intervention(E2EEvidence.ApiProbe, "repeat radio activation and spawner Begin");
                report.Check(!radio.TryInteract(bot.Inventory), "radio activates once", radio.Prompt);
                spawner.Begin();
                report.Check(spawner.SpawnedCount == spawned, "wave starts once", $"spawned {spawner.SpawnedCount}");
            }

            float pauseAt = Time.time + 8f;
            yield return bot.Hold(holdPoint, () => session.IsOver || objectives.IsComplete || Time.time >= pauseAt, 30f);
            if (session.IsPlaying)
                yield return PauseProbe(session, objectives, spawner);

            yield return bot.Hold(holdPoint, () => session.IsOver || objectives.IsComplete, 400f);
            result.Ok = session.IsOver;
            if (!result.Ok)
                result.Reason = "survival ended without Won or Lost";
            CheckWave(spawner);
        }

        private void CheckWave(EnemyWaveSpawner spawner)
        {
            if (!spawner)
                return;
            report.Check(spawner.SpawnedCount + spawner.SkippedCount <= spawner.EntryCount, "wave bounded",
                $"spawned {spawner.SpawnedCount}, skipped {spawner.SkippedCount}, entries {spawner.EntryCount}");
            report.Check(spawner.SkippedCount == 0, "no unreachable spawn points", $"skipped {spawner.SkippedCount}");
            foreach (NpcBrain npc in spawner.GetComponentsInChildren<NpcBrain>(true))
            {
                var agent = npc.GetComponent<NavMeshAgent>();
                report.Check(npc.IsDead || (agent && agent.isOnNavMesh), "spawned NPC on NavMesh", $"{npc.name} {npc.State}");
            }
        }

        /// <summary>Pause (the Escape action's effect) must freeze the timer, NPCs and spawns.</summary>
        private IEnumerator PauseProbe(GameSession session, ObjectiveSystem objectives, EnemyWaveSpawner spawner)
        {
            report.Intervention(E2EEvidence.InputBypass, "pause and resume through GameSession (Escape skipped)");
            session.Pause();
            float timer = objectives.TimeRemaining;
            int spawned = spawner ? spawner.SpawnedCount : 0;
            var positions = new Dictionary<NpcBrain, Vector3>();
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None))
                positions[npc] = npc.transform.position;
            for (int i = 0; i < 100; i++)
                yield return null;
            float moved = 0f;
            foreach (var pair in positions)
                if (pair.Key)
                    moved = Mathf.Max(moved, Vector3.Distance(pair.Value, pair.Key.transform.position));
            report.Check(session.State == GameState.Paused && Time.timeScale == 0f, "pause state", $"{session.State} timeScale={Time.timeScale}");
            report.Check(Mathf.Approximately(timer, objectives.TimeRemaining), "timer frozen in pause", $"{timer:F2} -> {objectives.TimeRemaining:F2}");
            report.Check(moved < 0.01f, "NPCs frozen in pause", $"max move {moved:F3} m over 100 frames");
            report.Check(!spawner || spawner.SpawnedCount == spawned, "no spawns in pause");
            session.Resume();
            report.Check(session.IsPlaying && Time.timeScale == 1f, "resume", $"{session.State}");
        }

        private IEnumerator FinalChapter()
        {
            string entry = lastPlayerState;
            int loadsBefore = sceneLoads;
            var session = FindFirstObjectByType<GameSession>();
            var states = new List<string>();
            session.StateChanged += (_, next) => states.Add(next.ToString());
            yield return RunObjectives(() => sceneLoads != loadsBefore, null);
            if (aborted)
                yield break;
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Check(session.State == GameState.Won, "victory at timer end", $"{session.State}, timer {objectives.TimeRemaining:F1}");
            report.Check(!states.Contains("Lost"), "no defeat with victory", string.Join(">", states));
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage after victory");
            int hp = bot.Health.Current;
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(2);
            report.Check(session.State == GameState.Won, "victory is final", $"{session.State} (player hp before {hp})");

            yield return RestartAndCheck(session, entry, "after victory");
            if (aborted)
                yield break;

            // Deliberate defeat: transmit, then stand still without fighting or healing.
            session = FindFirstObjectByType<GameSession>();
            objectives = FindFirstObjectByType<ObjectiveSystem>();
            var spawner = FindFirstObjectByType<EnemyWaveSpawner>();
            var radio = FindFirstObjectByType<ObjectiveSwitch>();
            states.Clear();
            session.StateChanged += (_, next) => states.Add(next.ToString());
            var result = new E2EResult();
            yield return bot.Interact(radio, radio.GetComponent<Collider>(), result);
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
                report.Issue("defeat run", "idle player survived the whole timer; defeat not exercised");
            else
            {
                report.Check(session.State == GameState.Lost, "defeat on death", $"{session.State}");
                float timer = objectives.TimeRemaining;
                int spawned = spawner.SpawnedCount;
                yield return WaitSeconds(0.5f);
                for (int i = 0; i < 150; i++)
                    yield return null;
                report.Check(!objectives.IsComplete && Mathf.Approximately(timer, objectives.TimeRemaining),
                    "timer stops after defeat", $"{timer:F1} -> {objectives.TimeRemaining:F1}");
                report.Check(spawner.SpawnedCount == spawned, "no spawns after defeat", $"{spawned} -> {spawner.SpawnedCount}");
                report.Check(!states.Contains("Won"), "no victory with defeat", string.Join(">", states));
            }
            yield return RestartAndCheck(session, entry, "after defeat");
        }

        private IEnumerator RestartAndCheck(GameSession session, string entry, string label)
        {
            report.Intervention(E2EEvidence.InputBypass, "restart through GameSession.Restart (R skipped)");
            string scene = SceneManager.GetActiveScene().name;
            int before = sceneLoads;
            session.Restart();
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
            string state = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            report.Check(SceneManager.GetActiveScene().name == scene, "restart reloads chapter " + label);
            report.Check(state == entry, "restart restores entry state " + label, $"entry {entry} -> {state}");
            report.Check(newSession.IsPlaying && Time.timeScale == 1f, "restart resumes play " + label);
            report.Check(objectives.CurrentIndex == 0 && (!radio || !radio.IsActivated) && (!spawner || !spawner.HasStarted),
                "restart resets objectives " + label);
        }
    }
}
#endif
