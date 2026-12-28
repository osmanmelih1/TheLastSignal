#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        private static bool IsEvacuating(ObjectiveSystem objectives) =>
            objectives.Current is { Kind: ObjectiveSequence.Kind.Evacuate };

        // ================================================================ the radio terminal

        /// <summary>
        /// Works the radio like a player: Hold E, read a wrong channel once, dial 121.5 MHz, shift the antenna phase, wait
        /// for the lock, send, and wait for the reply. Only the reply may complete the step.
        /// </summary>
        private IEnumerator Transmit(ObjectiveSystem objectives, E2EResult result)
        {
            result.Reset();
            var terminal = FindFirstObjectByType<SignalTerminal>();
            var wave = FindFirstObjectByType<EnemyWaveSpawner>();
            if (!terminal || !wave)
            {
                result.Reason = "no radio terminal or no defense wave";
                yield break;
            }
            yield return OpenTerminal(terminal, result);
            if (!result.Ok) yield break;
            int step = objectives.CurrentIndex;
            yield return input.Tap(Key.Enter);
            report.Check(terminal.IsOpen && terminal.Attempt.WrongChannel && terminal.Attempt.Phase == SignalPhase.Frequency,
                "wrong frequency is refused", $"{terminal.Attempt?.Frequency}", E2EEvidence.VirtualKey);
            yield return Tune(terminal);
            if (!terminal.IsOpen || terminal.Attempt.Phase != SignalPhase.Confirm)
            {
                result.Ok = false;
                result.Reason = terminal.IsOpen ? $"terminal stands at {terminal.Attempt.Phase}" : "terminal closed while tuning";
                yield break;
            }
            report.Check(objectives.CurrentIndex == step && !wave.HasStarted && !objectives.Report(objectives.Current.Value.Id),
                "a tuned radio has sent nothing yet", $"step {objectives.CurrentIndex + 1}", E2EEvidence.ApiProbe);
            yield return input.Tap(Key.Enter);
            bool replying = terminal.IsOpen && terminal.Attempt.Phase == SignalPhase.Reply;
            yield return input.Tap(Key.Backspace);
            report.Check(replying && terminal.IsOpen && objectives.CurrentIndex == step && !wave.HasStarted,
                "a sent signal cannot be cancelled and waits for the reply", terminal.IsOpen ? terminal.Attempt.Phase.ToString() : "closed",
                E2EEvidence.VirtualKey);
            for (int i = 0; i < 6 * CaptureFramerate && terminal.IsOpen; i++) yield return null;
            result.Ok = !terminal.IsOpen && objectives.CurrentIndex == step + 1 && wave.HasStarted &&
                objectives.Current is { Kind: ObjectiveSequence.Kind.Survive, Duration: 90f };
            report.Check(result.Ok, "the reply starts the 90 second defense",
                $"step {objectives.CurrentIndex + 1}, wave started {wave.HasStarted}", E2EEvidence.VirtualKey);
            yield return WaitFrames(2); // the camera hands the controls back on its next update
            report.Check(TerminalReleased(), "the player has full control after the transmission");
            if (!result.Ok) result.Reason = "no reply";
        }

        private IEnumerator OpenTerminal(SignalTerminal terminal, E2EResult result)
        {
            yield return bot.Interact(terminal, terminal.GetComponent<Collider>(), result, false, () => input.OpenTerminal(terminal));
            bot.Stop();
            // The terminal stays in the scene when it is used, unlike a pickup.
            result.Ok = terminal.IsOpen;
            if (result.Ok) result.Reason = "";
            report.Check(result.Ok && terminal.PanelVisible && !bot.Player.GetComponent<PlayerActions>().enabled &&
                !bot.Camera.GameplayInputReady && terminal.Prompt.Length == 0, "Hold E opens the terminal and takes the controls",
                result.Reason, E2EEvidence.VirtualAction);
        }

        private bool TerminalReleased() => bot.Player.GetComponent<PlayerActions>().enabled && bot.Camera.HasControl &&
            bot.Camera.GameplayInputReady && Time.timeScale == 1f && Cursor.lockState == CursorLockMode.Locked;

        // Stops at the point where Enter would send.
        private IEnumerator Tune(SignalTerminal terminal)
        {
            for (int i = 0; i < 60 && terminal.IsOpen && terminal.Attempt.Frequency != terminal.Emergency; i++)
                yield return input.Tap(terminal.Attempt.Frequency < terminal.Emergency ? Key.RightArrow : Key.LeftArrow);
            yield return input.Tap(Key.Enter);
            for (int i = 0; i < 60 && terminal.IsOpen && terminal.Attempt.Phase == SignalPhase.Align && terminal.Attempt.Offset != 0; i++)
                yield return input.Tap(terminal.Attempt.Offset > 0 ? Key.LeftArrow : Key.RightArrow);
            for (int i = 0; i < 3 * CaptureFramerate && terminal.IsOpen && terminal.Attempt.Phase == SignalPhase.Align; i++)
                yield return null;
        }

        /// <summary>Scenario "terminal": leaving, pause, timeout, other panels, death and restart at the radio.</summary>
        private IEnumerator TerminalChecks()
        {
            report.Info($"=== scenario terminal: every way out of the radio panel at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            yield return EnterChapter(null);
            if (aborted) yield break;
            string entry = lastPlayerState;
            var terminal = FindFirstObjectByType<SignalTerminal>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var session = FindFirstObjectByType<GameSession>();
            var wave = FindFirstObjectByType<EnemyWaveSpawner>();
            report.Check(terminal && FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None).Length == 0,
                "the terminal is the only radio");
            if (!terminal) yield break;
            report.Check(!terminal.TryInteract(bot.Inventory) && terminal.Prompt.Length == 0, "the radio does not answer from afar",
                $"{Vector3.Distance(bot.Position, terminal.transform.position):F1} m", E2EEvidence.ApiProbe);
            var result = new E2EResult();
            yield return RadioClue(terminal, objectives);

            yield return OpenTerminal(terminal, result);
            if (!result.Ok) { Abort("open terminal", result.Reason); yield break; }
            yield return Picture("terminal-dial");
            var panel = GameObject.Find("Signal / receiver").transform.Find("Chassis") as RectTransform;
            report.Check(FitsScreen(panel) && InsideParents(panel), "the radio panel fits the screen", $"{Screen.width}x{Screen.height}");
            Vector3 stood = bot.Position;
            float yaw = bot.Camera.Yaw;
            var wheel = bot.Player.GetComponent<EquipmentSelector>();
            input.Hold(Key.Tab, Key.W);
            input.MoveMouse(new Vector2(80f, 0f), true);
            yield return WaitFrames(20);
            report.Check(!wheel.IsOpen && terminal.IsOpen && Vector3.Distance(stood, bot.Position) < 0.02f &&
                Mathf.Approximately(yaw, bot.Camera.Yaw) && bot.Shots == 0, "no wheel, step, turn or shot at the radio",
                $"moved {Vector3.Distance(stood, bot.Position):F2} m", E2EEvidence.VirtualAction);
            input.Hold();
            input.MoveMouse(Vector2.zero);
            yield return WaitFrames(2);
            yield return input.Tap(Key.Backspace);
            yield return WaitFrames(2);
            report.Check(!terminal.IsOpen && !terminal.PanelVisible && TerminalReleased() && objectives.CurrentIndex == 0,
                "Backspace leaves without sending", "", E2EEvidence.VirtualKey);

            yield return OpenTerminal(terminal, result);
            yield return input.Tap(Key.RightArrow);
            int frequency = terminal.Attempt.Frequency;
            yield return input.Tap(Key.Escape);
            float remaining = terminal.Attempt.Remaining;
            yield return WaitFrames(20);
            report.Check(session.State == GameState.Paused && terminal.IsOpen && !terminal.PanelVisible &&
                terminal.Attempt.Remaining == remaining, "pause hides the radio and stops its clock", $"{remaining:F1} s", E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(2);
            report.Check(session.IsPlaying && terminal.IsOpen && terminal.PanelVisible && terminal.Attempt.Frequency == frequency &&
                !bot.Camera.GameplayInputReady, "resume returns to the same setting", $"{terminal.Attempt?.Frequency}", E2EEvidence.VirtualKey);
            yield return Tune(terminal);
            yield return Picture("terminal-locked");
            for (int i = 0; i < (terminal.AttemptSeconds + 2f) * CaptureFramerate && terminal.IsOpen; i++) yield return null;
            yield return WaitFrames(2);
            report.Check(!terminal.IsOpen && objectives.CurrentIndex == 0 && !wave.HasStarted && TerminalReleased() &&
                terminal.Prompt.Contains("Retry"), "the time limit gives the controls back and offers a retry", terminal.Prompt);

            yield return OpenTerminal(terminal, result);
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage at the open radio");
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(5);
            report.Check(session.State == GameState.Lost && !terminal.IsOpen && !terminal.PanelVisible && objectives.CurrentIndex == 0,
                "death closes the radio", session.State.ToString());
            yield return RestartAndCheck(session, entry, "after death at the radio");
            if (aborted) yield break;
            terminal = FindFirstObjectByType<SignalTerminal>();
            report.Check(!terminal.ChannelKnown && FindFirstObjectByType<ObjectiveSystem>().Note.Length == 0, "a restart forgets the note");
            yield return OpenTerminal(terminal, result);
            yield return input.Tap(Key.Escape);
            yield return RestartAndCheck(FindFirstObjectByType<GameSession>(), entry, "from the pause at the radio");
            if (aborted) yield break;
            yield return Transmit(FindFirstObjectByType<ObjectiveSystem>(), result);
            yield return Picture("terminal-sent");
        }

        // ================================================================ the evacuation

        // Used by the normal route as well as the held-wave probe. No direct interaction fallback.
        private IEnumerator Evacuate(ObjectiveSystem objectives, GameSession session, E2EResult result, bool heldWave)
        {
            result.Reset();
            var finale = FindFirstObjectByType<RescueFinale>();
            if (!finale || objectives.Finale != finale)
            {
                Abort("evacuation wiring", "Evacuate requires the connected RescueFinale of this scene");
                yield break;
            }
            report.Check(session.IsPlaying && !objectives.IsComplete && objectives.TimeRemaining == 0f &&
                !objectives.Report(objectives.Current.Value.Id), "timer and event id cannot win", finale.Phase.ToString(),
                E2EEvidence.ApiProbe);
            bool Ready() => session.IsOver || finale.Phase == RescuePhase.Ready;
            if (heldWave)
                yield return KeepAliveUntil(Ready, 60f);
            else
                yield return bot.Hold(bot.Position, Ready, 60f);
            if (finale.Phase != RescuePhase.Ready || !finale.Point.isActiveAndEnabled)
            {
                Abort("ladder deployed", $"{session.State} / {finale.Phase}");
                yield break;
            }

            var point = finale.Point;
            yield return Picture("rescue-ladder");
            IEnumerator boarding = bot.Interact(point, point.GetComponent<Collider>(), result, false, () => input.Board(point));
            if (heldWave)
            {
                // This bot may not fight: every kill would release a held entry and end what the scenario measures. Three
                // Runners stand round it, and walking away from them unarmed is a matter of luck. So the healing of the
                // defense goes on until the ladder. What it healed is reported, as this is no proof that a player survives.
                healed = 0;
                float left = Time.time;
                yield return WhileKeptAlive(boarding);
                report.Info($"HELD WAVE: {healed} damage healed on the way to the ladder in {Time.time - left:F1} s, " +
                    $"an unarmed player who does not fight would have {(healed >= bot.Health.Maximum ? "died" : "lived")}");
            }
            else
                yield return boarding;
            if (!result.Ok || !session.IsPlaying || finale.Phase != RescuePhase.Climbing)
            {
                Abort("board ladder with Hold E", $"{result.Reason} / {session.State} / {finale.Phase}");
                yield break;
            }
            report.Check(!point.TryInteract(bot.Inventory) && !finale.TryBoard(point) && !bot.Interactor.TryInteract(),
                "repeated boarding rejected", finale.Phase.ToString(), E2EEvidence.ApiProbe);
            yield return CheckRescuePause(session, finale);
            yield return Picture("rescue-climb");
            yield return input.Tap(Key.E);
            report.Check(!bot.Player.GetComponent<PlayerActions>().enabled && !bot.Player.GetComponent<CharacterController>().enabled &&
                !bot.Interactor.enabled && !bot.Weapon.enabled && !bot.Player.GetComponent<AxeMelee>().enabled,
                "controls still locked on resume");
            InHand(null, out int[] held);
            int inHands = 0;
            foreach (int count in held) inHands += count;
            report.Check(inHands == 0, "nothing is held on the ladder", $"{inHands} visible");
            bool sawPullback = false;
            for (int i = 0; i < 110 * CaptureFramerate && !session.IsOver; i++) // both climb and sit, then 20 s of ending
            {
                if (!sawPullback && finale.Phase == RescuePhase.Pullback)
                {
                    sawPullback = true;
                    report.Check(!objectives.IsComplete && session.IsPlaying, "pullback precedes victory");
                    yield return CheckRescuePause(session, finale);
                    yield return WaitSeconds(1.5f);
                    yield return Picture("rescue-pullback");
                }
                yield return null;
            }
            result.Ok = sawPullback && finale.Phase == RescuePhase.Complete &&
                objectives.IsComplete && session.State == GameState.Won;
            report.Check(result.Ok, "victory follows completed rescue", $"{session.State} / {finale.Phase}");
            if (!result.Ok) result.Reason = "rescue did not finish in order";
        }

        /// <summary>A player who runs right into the ladder can climb it, whichever way the view points.</summary>
        private IEnumerator InsideLadder(RescuePoint point)
        {
            Vector3 middle = point.transform.position;
            report.Intervention(E2EEvidence.ApiProbe, "teleport into the ladder");
            bot.Motor.Teleport(new Vector3(middle.x, bot.Position.y, middle.z), 0f);
            int found = 0;
            for (int turn = 0; turn < 8; turn++)
            {
                for (int i = 0; i < 12; i++)
                {
                    bot.Camera.SetLook(turn * 45f, 5f);
                    yield return null;
                }
                if (ReferenceEquals(bot.Interactor.GetTarget(), point) && point.Prompt.Length > 0) found++;
            }
            bot.Motor.Teleport(new Vector3(middle.x - 6f, bot.Position.y, middle.z), 0f);
            yield return WaitFrames(12);
            report.Check(found == 8 && !ReferenceEquals(bot.Interactor.GetTarget(), point), "the ladder answers from the inside and not from afar", $"{found} of 8 directions", E2EEvidence.ApiProbe);
        }

        private IEnumerator WhileKeptAlive(IEnumerator body)
        {
            var nested = new Stack<IEnumerator>();
            nested.Push(body);
            while (nested.Count > 0)
            {
                KeepAlive();
                if (!nested.Peek().MoveNext()) nested.Pop();
                else if (nested.Peek().Current is IEnumerator inner) nested.Push(inner);
                else yield return null;
            }
        }

        private IEnumerator CheckRescuePause(GameSession session, RescueFinale finale)
        {
            yield return input.Tap(Key.Escape);
            var phase = finale.Phase;
            float progress = finale.Progress;
            Vector3 player = bot.Position;
            var view = Camera.main.transform;
            Pose pose = new(view.position, view.rotation);
            yield return WaitFrames(20);
            report.Check(session.State == GameState.Paused && AudioListener.pause && phase == finale.Phase &&
                progress == finale.Progress && player == bot.Position && pose.position == view.position &&
                pose.rotation == view.rotation && !finale.Point.TryInteract(bot.Inventory),
                "pause freezes rescue " + phase, "", E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Escape);
            report.Check(session.IsPlaying && !AudioListener.pause, "rescue resumes " + phase);
        }

        // Explicitly requires the integrated chapter. A legacy timer-only scene cannot pass by mistake.
        private IEnumerator RescueChecks()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            yield return EnterChapter(null);
            string entry = lastPlayerState;
            if (!FindFirstObjectByType<RescueFinale>())
            {
                Abort("rescue installed", "use the integrated LastSignal scene");
                yield break;
            }
            // Normal path checks victory, restart, death during defense and restart after death.
            yield return FinalChapter();
            for (int run = 0; run < 3; run++)
            {
                var session = FindFirstObjectByType<GameSession>();
                var finale = FindFirstObjectByType<RescueFinale>();
                var objectives = session.GetComponent<ObjectiveSystem>();
                var wave = FindFirstObjectByType<EnemyWaveSpawner>();
                var states = new List<string>();
                TrackStates(session, states);
                report.Check(finale.Phase == RescuePhase.Waiting && !finale.Point.gameObject.activeSelf &&
                    !finale.Point.TryInteract(bot.Inventory) && bot.Health.enabled && bot.Interactor.enabled &&
                    bot.Player.GetComponent<CharacterController>().enabled && wave.enabled, "fresh rescue after restart");
                if (!TryStartWave(out IEnumerator start)) yield break;
                yield return start;
                report.Check(wave.HasStarted && objectives.Current is { Kind: ObjectiveSequence.Kind.Survive, Duration: 90f }
                    && finale.Phase == RescuePhase.Waiting, "radio starts 90 second defense");
                report.Intervention(E2EEvidence.ApiProbe, "Health.Heal until rescue for interruption coverage");
                yield return KeepAliveUntil(() => IsEvacuating(objectives) || session.IsOver, 100f);
                if (finale.Phase != RescuePhase.Approach || !session.IsPlaying)
                {
                    Abort("approach after defense", $"{session.State} / {finale.Phase}");
                    yield break;
                }
                int spawned = wave.SpawnedCount;
                yield return CheckRescuePause(session, finale);
                yield return KeepAliveUntil(() => finale.Phase == RescuePhase.Deploying, 60f);
                report.Check(finale.Phase == RescuePhase.Deploying && !finale.Point.TryInteract(bot.Inventory),
                    "ladder unavailable while deploying");
                yield return KeepAliveUntil(() => finale.Phase == RescuePhase.Ready, 60f);
                yield return KeepAliveUntil(() => false, 1f);
                report.Check(session.IsPlaying && !wave.enabled && wave.SpawnedCount == spawned &&
                    finale.Phase == RescuePhase.Ready && finale.Point.isActiveAndEnabled && bot.Health.enabled,
                    "waits for interaction with living threats and no reinforcements");

                if (run == 0)
                {
                    report.Intervention(E2EEvidence.ApiProbe, "lethal damage before boarding");
                    bot.Health.ApplyDamage(bot.Health.Maximum);
                    yield return WaitFrames(20);
                    report.Check(session.State == GameState.Lost && finale.Phase == RescuePhase.Cancelled &&
                        !finale.Point.TryInteract(bot.Inventory) && !states.Contains("Won") && !objectives.IsComplete,
                        "death before extraction cancels victory");
                    yield return RestartAndCheck(session, entry, "after rescue defeat");
                    continue;
                }

                if (run == 1) yield return WhileKeptAlive(InsideLadder(finale.Point));

                // Up to three NPCs still stand around the bot. The fair way to the ladder, fighting without help, is the normal
                // path above; these runs only need to get on it, so the healing goes on until then.
                var result = new E2EResult();
                IEnumerator boarding = bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), result, false);
                yield return WhileKeptAlive(boarding);
                if (!result.Ok || finale.Phase != RescuePhase.Climbing)
                {
                    Abort("reach ladder for interruption", result.Reason);
                    yield break;
                }
                if (run == 1)
                {
                    yield return input.Tap(Key.Escape);
                    yield return RestartAndCheck(session, entry, "during paused climb");
                }
                else
                    yield return PauseToMainMenu();
                report.Check(!states.Contains("Won") && !finale, "unloaded rescue has no late victory");
            }
        }
    }
}
#endif
