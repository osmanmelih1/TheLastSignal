#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// ENVIRONMENT-QUICK-INTEGRATION-01, scenarios "companion-doors-city", -hospital, -awakening and -start. What the player sees of Morgan at a chapter doorway: she
    /// has to walk through it. The older companion scenarios leave out the frames of a transition, which is where she was
    /// taken away and put beside the player. Here every frame counts.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private sealed class DoorwayLog
        {
            public int Frames, Jumps, JumpsSeen, Gone, GoneSeen, Shown, ShownSeen;
            public float LongestGone, LongestStill, Farthest, Walked;
            public readonly List<string> Notes = new();
            public bool Stop;
            public float NotDrawn; // she is there, but the rule for the camera line does not draw her
            private Vector3 last; private bool shown, had; private float gone, still;

            private static bool InView(Vector3 feet)
            {
                Camera lens = Camera.main;
                if (!lens) return false;
                // a part of her is enough: feet, middle or head
                for (float h = 0.3f; h < 1.8f; h += 0.65f)
                {
                    Vector3 view = lens.WorldToViewportPoint(feet + Vector3.up * h);
                    if (view.z > 0.1f && view.x is > 0f and < 1f && view.y is > 0f and < 1f &&
                        !Physics.Linecast(lens.transform.position, feet + Vector3.up * h, CompanionFloor, QueryTriggerInteraction.Ignore)) return true;
                }
                return false;
            }

            public IEnumerator Run(E2EPlayerBot bot, float began)
            {
                while (!Stop)
                {
                    yield return new WaitForEndOfFrame(); // she moves in LateUpdate
                    CompanionController her = CompanionController.Instance;
                    if (!her || !bot.Player || Time.deltaTime <= 0f) continue;
                    Frames++;
                    Vector3 at = her.transform.position; bool now = her.transform.Find("Visual").gameObject.activeSelf;
                    string when = $"{Time.time - began:F1} s {ChapterStreamer.Current}{(ChapterStreamer.IsStreaming ? " door open" : "")} {her.State}, player {bot.Position:F1}";
                    float gap = Vector3.Distance(at, bot.Position);
                    if (now && NotDrawnNow()) NotDrawn += Time.deltaTime;
                    if (now) Farthest = Mathf.Max(Farthest, gap);
                    if (had && shown && !now) { Gone++; bool seen = InView(last); if (seen) GoneSeen++; Notes.Add($"{when}: taken away at {last:F1}{(seen ? " IN VIEW" : "")}"); }
                    if (had && !shown && now) { Shown++; bool seen = InView(at); if (seen) ShownSeen++; Notes.Add($"{when}: put to {at:F1}{(seen ? " IN VIEW" : "")}, {gap:F1} m, gone for {gone:F2} s"); }
                    if (had && shown && now)
                    {
                        float step = Vector3.Distance(at, last);
                        if (step > 0.5f) { Jumps++; bool seen = InView(at) || InView(last); if (seen) JumpsSeen++; Notes.Add($"{when}: moved {step:F1} m from {last:F1} to {at:F1}{(seen ? " IN VIEW" : "")}"); }
                        else Walked += step;
                    }
                    gone = now ? 0f : gone + Time.deltaTime; LongestGone = Mathf.Max(LongestGone, gone);
                    // she stands although the player is away
                    still = now && had && gap > 4.5f && (at - last).magnitude < 0.2f * Time.deltaTime ? still + Time.deltaTime : 0f; LongestStill = Mathf.Max(LongestStill, still);
                    last = at; shown = now; had = true;
                }
            }

            public string Text => $"{Frames} frames, walked {Walked:F1} m, taken away {Gone} (in view {GoneSeen}), put {Shown} (in view {ShownSeen}), jumped {Jumps} (in view {JumpsSeen}), " +
                                  $"longest away {LongestGone:F2} s, longest standing while over 4.5 m behind {LongestStill:F2} s, farthest {Farthest:F1} m, there but not drawn for the camera {NotDrawn:F2} s" + (Notes.Count > 0 ? ": " + string.Join("; ", Notes.Take(8)) : "");
        }

        /// <summary>She stands in the line of the camera and is not drawn.</summary>
        private static bool NotDrawnNow() => Her && Her.GetComponentsInChildren<Renderer>().Any(r => r.forceRenderingOff);

        private void JudgeDoorway(string label, DoorwayLog log, bool strict)
        {
            report.Check(log.GoneSeen + log.ShownSeen + log.JumpsSeen == 0, $"{label}: the player never sees her vanish, appear or jump", log.Text);
            if (strict) report.Check(log.Gone + log.Jumps == 0, $"{label}: she walks through the doorway on her own feet", $"taken away {log.Gone}, jumped {log.Jumps}, walked {log.Walked:F1} m");
            // Not strict: the scenario has put her far away, so she has no steps to follow. Then only her return is judged.
            if (strict) report.Check(log.LongestStill < 1.2f, $"{label}: she does not stay behind", $"{log.LongestStill:F2} s");
        }

        /// <param name="part">City, hospital or awakening: the exit of that chapter in every way of walking. "start": the developer panel.</param>
        private IEnumerator CompanionDoors(string part)
        {
            report.Info($"=== scenario companion-doors-{part}: Morgan at every doorway, every frame");
            string images = passageImages;
            if (part == "start")
            {
                yield return DirectStart();
                yield break;
            }
            string chapter = part == "city" ? "ForgottenCity" : part == "hospital" ? "SilentHospital" : "Awakening";
            foreach (string mode in new[] { "walk", "sprint", "look-back", "crouch" })
                {
                    yield return CompanionStart(chapter);
                    if (aborted || !Her) yield break;
                    Shield();
                    npcs.RemoveEnemies("this scenario is about the doorways");
                    foreach (EnemyWaveSpawner wave in FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None)) wave.enabled = false;
                    if (chapter == "Awakening") yield return GeneratorByHand();
                    if (chapter == "ForgottenCity") CompleteUntilExit(chapter); else CompleteWithDevices(chapter);
                    npcs.RemoveEnemies("a wave of a machine");
                    ChapterExit exit = ActiveExit();
                    float distance = chapter == "ForgottenCity" ? 9f : chapter == "SilentHospital" ? 6.5f : 5.9f;
                    StandBefore(exit, distance);
                    yield return WaitReal(() => !ChapterStreamer.IsStreaming, 10f);
                    // she stands where she would after walking up to the door with the player: a step behind them
                    for (float t = 0f; t < 25f && HerGap > 4f; t += Time.deltaTime) yield return null;
                    if (HerGap > 4f)
                    {
                        report.Intervention(E2EEvidence.ApiProbe, "Morgan put behind the player before the walk");
                        Her.transform.position = bot.Position - exit.PassageForward * 1.6f;
                        Her.ResumeFollow(); // forgets the way she was on, or she would first run back to it
                        yield return WaitSeconds(1f);
                    }
                    ChapterStreamer.Preload(exit.NextScene);
                    yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
                    yield return SettleView();
                    if (mode == "crouch") yield return input.Tap(Key.C);
                    string label = $"{chapter} -> {exit.NextScene}, {mode}";
                    report.Info($"{label}: before the walk player {bot.Position:F1}, Morgan {Her.transform.position:F1}, {Her.State}, door {exit.PassageOrigin:F1}");
                    var log = new DoorwayLog(); StartCoroutine(log.Run(bot, Time.time));
                    if (mode == "look-back") yield return ThroughAndLookBack(exit);
                    else
                    {
                        passageImages = mode == "walk" ? System.IO.Path.Combine(PictureFolder, $"doors-{chapter}") : null;
                        yield return WalkThrough(exit, mode == "sprint");
                        passageImages = null;
                    }
                    for (float t = 0f; t < 10f && !(Her.IsPlaced && HerGap < 4.5f && Her.State != CompanionState.Transition); t += Time.deltaTime) yield return null;
                    yield return WaitSeconds(1.5f);
                    log.Stop = true;
                    yield return WaitFrames(2);
                    JudgeDoorway(label, log, true);
                    CheckHerBody($"{label}, after");
                    if (mode == "walk") yield return Picture($"doors-{chapter}-after");
                    if (mode == "crouch") yield return input.Tap(Key.C);
                    if (mode == "walk")
                        foreach (bool on in new[] { false, true })
                        {
                            var known = new DoorwayLog(); StartCoroutine(known.Run(bot, Time.time));
                            string from = ChapterStreamer.Current;
                            yield return WalkKnownDoor(on);
                            for (float t = 0f; t < 10f && !(Her.IsPlaced && HerGap < 4.5f && Her.State != CompanionState.Transition); t += Time.deltaTime) yield return null;
                            yield return WaitSeconds(1f);
                            known.Stop = true;
                            yield return WaitFrames(2);
                            JudgeDoorway($"{from} -> {ChapterStreamer.Current}, known door", known, true);
                            CheckHerBody($"{from} -> {ChapterStreamer.Current}, after");
                        }
                    if (mode == "walk") yield return LeftBehind(chapter);
                    Unshield();
                    if (aborted) yield break;
                }
            passageImages = images;
        }

        // Through the door, a few steps on, then the player turns round to see whether she is coming.
        private IEnumerator ThroughAndLookBack(ChapterExit exit)
        {
            Vector3 origin = exit.PassageOrigin, forward = exit.PassageForward; float yaw = exit.PassageYaw; string next = exit.NextScene;
            bool turned = false;
            for (float t = 0f; t < 25f && !(ChapterStreamer.Current == next && !ChapterStreamer.IsStreaming); t += Time.deltaTime)
            {
                float depth = Vector3.Dot(bot.Position - origin, forward);
                turned |= ChapterStreamer.Current == next;
                bot.Look(Mathf.MoveTowardsAngle(bot.Camera.Yaw, turned ? yaw + 180f : yaw, 300f * Time.deltaTime), 6f);
                bot.Motor.ScriptedMove = turned ? Vector2.zero : Vector2.up;
                if (depth > 7f) bot.Motor.ScriptedMove = Vector2.zero;
                yield return null;
            }
            bot.Stop();
            report.Check(ChapterStreamer.Current == next, "walked through and turned round", $"{ChapterStreamer.Current}, facing back {turned}");
            yield return Picture($"doors-look-back-{next}");
        }

        /// <summary>The worst case: she cannot follow and the door closes in front of her. She has to come back without being seen to appear.</summary>
        private IEnumerator LeftBehind(string chapter)
        {
            string from = ChapterStreamer.Current;
            Vector3 far = NavTriangles().Select(t => t.centre).Where(c => Mathf.Abs(c.y - bot.Position.y) < 6f).OrderByDescending(c => Vector3.Distance(c, bot.Position)).First();
            report.Intervention(E2EEvidence.ApiProbe, $"Morgan put {Vector3.Distance(far, bot.Position):F0} m away before the player walks back");
            Her.transform.position = far;
            yield return WaitFrames(2);
            var log = new DoorwayLog(); StartCoroutine(log.Run(bot, Time.time));
            yield return WalkKnownDoor(false);
            float waited = 0f;
            for (; waited < 15f && !(Her.IsPlaced && HerGap < 5f && Her.State != CompanionState.Transition); waited += Time.deltaTime) yield return null;
            yield return WaitSeconds(1f);
            log.Stop = true;
            yield return WaitFrames(2);
            string label = $"{from} -> {ChapterStreamer.Current}, left far behind";
            JudgeDoorway(label, log, false);
            report.Check(waited < 12f && HerGap < 7f, $"{label}: she is back with the player", $"{waited:F1} s, {HerGap:F1} m");
            CheckHerBody(label);
        }

        // The developer panel opens a chapter with a fade. She may not pop up once the picture is clear.
        private IEnumerator DirectStart()
        {
            yield return CompanionStart("ForgottenCity");
            if (aborted) yield break;
            foreach (int index in new[] { 3, 2, 1, 0 })
            {
                string scene = DeveloperPanel.Jumps[index].Scene;
                ChapterCarryOver.Clear();
                int before = sceneLoads;
                if (!Dev.IsOpen) yield return DevShortcut();
                yield return DevClick(Dev.JumpButton(index));
                report.Check(!Dev.IsOpen && SceneFlow.IsTransitioning, $"developer panel starts {scene}", "", E2EEvidence.VirtualAction);
                float since = 0f; int without = 0; bool there = false; Vector3 at = default;
                for (float t = 0f; t < 14f; t += Time.unscaledDeltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    if (sceneLoads == before || SceneFlow.IsTransitioning || !Her) continue;
                    since += Time.deltaTime;
                    // A picture the player can see something in, and she is not there yet: she would pop up in it.
                    if (!(there = Her.transform.Find("Visual").gameObject.activeSelf)) { if (ScreenFader.Alpha < 0.95f) without++; continue; }
                    at = Her.transform.position; break;
                }
                yield return WaitFrames(3);
                if (!bot.Bind()) { Abort("player present", scene); yield break; }
                bot.CombatEnabled = false;
                report.Check(there && without == 0, $"{scene} from the developer panel: no picture without her", $"{without} pictures, shown {there} {since:F2} s after the load at {at:F1}, player {bot.Position:F1}");
                bool shut = Physics.Linecast(bot.Position + Vector3.up * 1.2f, at + Vector3.up * 1.2f, out RaycastHit wall, CompanionFloor, QueryTriggerInteraction.Ignore);
                report.Check(!shut, $"{scene} from the developer panel: no wall or closed door between her and the player", shut ? $"{wall.collider.name} at {wall.point:F1}" : "");
                var log = new DoorwayLog(); StartCoroutine(log.Run(bot, Time.time));
                yield return WaitReal(ScreenFader_Clear, 8f);
                // The first look at the chapter, before the player does anything.
                int frames = 0, missing = 0;
                for (float t = 0f; t < 1.5f; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); frames++; if (NotDrawnNow()) missing++; }
                Vector3 eye = Camera.main.transform.position;
                string drawn = $"not drawn in {missing} of {frames} frames, put to {at:F2}, now {Her.transform.position:F2}, player {bot.Position:F2}, camera {eye:F2}";
                // Judged is the place she is put to. Where she walks to afterwards is the shoulder of the ordinary following.
                if (Vector3.Distance(at, Her.transform.position) < 0.5f) report.Check(missing == 0, $"{scene} from the developer panel: she is not put into the line of the camera", drawn);
                else report.Info($"{scene} from the developer panel, followed to the shoulder: {drawn}");
                yield return Picture($"doors-start-{scene}");
                bot.Motor.ScriptedMove = Vector2.up;
                yield return WaitSeconds(1.2f);
                bot.Stop();
                yield return WaitSeconds(2f);
                for (float t = 0f; t < 15f && HerGap > 4.5f; t += Time.deltaTime) yield return null;
                yield return WaitSeconds(0.5f);
                log.Stop = true;
                yield return WaitFrames(2);
                JudgeDoorway($"{scene} from the developer panel", log, true);
                CheckHerBody($"{scene} from the developer panel");
                yield return Picture($"doors-direct-{scene}");
            }
        }
    }
}
#endif
