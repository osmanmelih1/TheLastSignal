#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Companion;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// "morgan-view": is Morgan in the picture of the game camera while the player walks, runs, crouches, stands and turns
    /// around, in all four chapters? Counts every frame: left out because she stands in the line of the lens, outside the
    /// picture, behind scenery, or really to be seen. She may not jump from place to place or stop and go for it.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private sealed class ViewLog
        {
            public int Frames, Seen, InLens, Outside, Covered, Stops, Jumps;
            public float Seconds, SeenInARow, FirstSeen = -1f;
            private Vector3 last; private bool had, moving; private float still;
            public float Share => Frames > 0 ? (float)Seen / Frames : 0f;
            public string Text => $"seen {Share:P0} of {Frames} frames, in the lens {(Frames > 0 ? (float)InLens / Frames : 0f):P0}, outside {(Frames > 0 ? (float)Outside / Frames : 0f):P0}, covered {(Frames > 0 ? (float)Covered / Frames : 0f):P0}, stops {Stops}, jumps {Jumps}, {Seconds:F1} s{Where("lens", inLens, InLens)}{Where("outside", outside, Outside)}";
            public readonly List<string> Notes = new(); private float nextNote;
            private Vector3 inLens, outside;
            private static string Where(string what, Vector3 sum, int count) => count == 0 ? "" : $", {what} at {sum.x / count:F1} aside {sum.z / count:F1} ahead";

            /// <summary>Between two ways nobody counts, so her place before it says nothing about the next frame.</summary>
            public void Break() { had = moving = false; still = SeenInARow = 0f; }

            public void Add(CompanionController her, Camera lens, float playerSpeed, Vector3 player)
            {
                float dt = Time.deltaTime; if (dt <= 0f || !her || !lens) return;
                Frames++; Seconds += dt;
                Vector3 feet = her.transform.position;
                bool inside = false, free = false;
                foreach (float h in new[] { 0.5f, 1f, 1.4f })
                {
                    Vector3 part = feet + Vector3.up * h, at = lens.WorldToViewportPoint(part);
                    if (at.z < lens.nearClipPlane || at.x < 0f || at.x > 1f || at.y < 0f || at.y > 1f) continue;
                    inside = true;
                    if (!Physics.Linecast(lens.transform.position, part, CompanionFloor, QueryTriggerInteraction.Ignore)) free = true;
                }
                bool drawn = her.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff);
                bool seen = inside && free && !her.InLens && drawn;
                if (seen) { Seen++; SeenInARow += dt; if (SeenInARow > 0.4f && FirstSeen < 0f) FirstSeen = Seconds; }
                else
                {
                    SeenInARow = 0f; Vector3 off = Quaternion.Inverse(Quaternion.Euler(0f, lens.transform.eulerAngles.y, 0f)) * (feet - player);
                    if (Seconds > nextNote && Notes.Count < 14) { nextNote = Seconds + 0.45f; Notes.Add($"{Seconds:F1} s player {player:F1} at {playerSpeed:F1} m/s, she {off.x:F1}/{off.z:F1} {(her.InLens ? "in the lens" : inside ? "covered" : "outside")}, {her.State}, {her.FollowNote}, {PlayerCamera.ArmNote}"); }
                    if (her.InLens || !drawn) { InLens++; inLens += off; } else if (!inside) { Outside++; outside += off; } else Covered++;
                }
                if (had)
                {
                    float way = Vector3.ProjectOnPlane(feet - last, Vector3.up).magnitude, pace = way / dt;
                    if (way > Mathf.Max(0.5f, dt * 9f) && seen) Jumps++;
                    // one stop is a stand of a moment while the player walks on
                    if (pace > 0.8f) { moving = true; still = 0f; }
                    else if (pace < 0.2f && playerSpeed > 1f) { still += dt; if (moving && still > 0.12f) { moving = false; Stops++; } }
                }
                last = feet; had = true;
            }
        }

        private IEnumerator MorganViewScenario()
        {
            PlayerCamera.ArmNoteWanted = true;
            report.Info("=== scenario morgan-view: the companion in the picture of the game camera");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" })
            {
                // "morgan-view-Awakening" takes one chapter alone
                if (scenario.Length > "morgan-view".Length && !scenario.EndsWith(chapter)) continue;
                yield return CompanionStart(chapter);
                if (aborted || !Her) yield break;
                NobodyElse();
                bool open = chapter is "ForgottenCity" or "LastSignal";
                ViewLog log = null; bool watching = true;
                IEnumerator Watch() { while (watching) { yield return new WaitForEndOfFrame(); log?.Add(Her, Camera.main, bot.Motor.PlanarSpeed, bot.Position); } }
                StartCoroutine(Watch());

                log = new ViewLog(); yield return WaitSeconds(1.5f);
                report.Check(log.Share > 0.9f, $"{chapter}: she is in the picture when the chapter begins", log.Text);
                yield return Picture($"view-{chapter}-start");

                foreach ((string name, bool sprint, bool crouch, float seconds) in new[] { ("walk", false, false, 14f), ("run", true, false, 9f), ("crouch", false, true, 9f) })
                {
                    if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.6f); }
                    log = null; var sum = new ViewLog(); var way = new E2EResult(); bool pictured = false;
                    for (int leg = 0; leg < 6 && sum.Seconds < seconds; leg++)
                    {
                        Vector3 here = bot.Position, goal = here; float longest = 0f;
                        for (int i = 0; i < 24; i++)
                        {
                            Vector3 raw = here + Quaternion.Euler(0f, i * 15f + leg * 40f, 0f) * Vector3.forward * (i % 3 == 0 ? 22f : i % 3 == 1 ? 14f : 8f);
                            if (bot.TryReachablePoint(raw, 2f, out Vector3 point, out float length) && length > longest && length < 60f) { longest = length; goal = point; }
                        }
                        if (longest < 4f) break;
                        Coroutine go = StartCoroutine(bot.MoveTo(goal, 0.8f, 30f, sprint, way));
                        yield return WaitSeconds(1.2f); // she sets out
                        sum.Break(); log = sum;
                        while (sum.Seconds < seconds && Vector3.ProjectOnPlane(bot.Position - goal, Vector3.up).magnitude > 1.2f && string.IsNullOrEmpty(way.Reason) && !way.Ok)
                        {
                            if (!pictured && sum.Seconds > seconds * 0.4f && sum.SeenInARow > 0.6f) { pictured = true; yield return Picture($"view-{chapter}-{name}"); }
                            yield return null;
                        }
                        log = null; StopCoroutine(go); bot.Stop();
                    }
                    float wanted = open ? 0.6f : 0.4f;
                    report.Check(sum.Seconds > seconds * 0.5f && sum.Share >= wanted, $"{chapter}, {name}: she is to be seen at least {wanted:P0} of the time", sum.Text);
                    report.Check(sum.InLens <= sum.Frames / 20, $"{chapter}, {name}: hardly ever left out for standing in the lens", $"{sum.InLens} of {sum.Frames}");
                    report.Check(sum.Jumps == 0 && sum.Stops <= 1 + sum.Seconds / 3f, $"{chapter}, {name}: no jumps, no stop and go", $"stops {sum.Stops}, jumps {sum.Jumps} in {sum.Seconds:F1} s");
                    if (sum.Share < 0.75f || sum.InLens > sum.Frames / 20) foreach (string note in sum.Notes) report.Info($"{chapter}, {name}: {note}");
                    if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.4f); }
                }

                // the player stops, looks the other way and waits: she comes back into the picture by herself, once
                bot.Stop(); yield return WaitSeconds(1.5f);
                foreach (float turn in new[] { 180f, 90f })
                {
                    float yaw = bot.Camera.CameraTarget.eulerAngles.y + turn; log = new ViewLog();
                    for (float t = 0f; t < 7f; t += Time.deltaTime) { bot.Camera.SetLook(yaw, 6f); yield return null; }
                    report.Check(log.FirstSeen >= 0f && log.FirstSeen < 6f && log.Jumps == 0, $"{chapter}: after a turn of {turn:F0} degrees she is in the picture again", $"after {log.FirstSeen:F1} s, {log.Text}, player {bot.Position:F1}, she {Vector3.Dot(Her.transform.position - bot.Position, Quaternion.Euler(0f, yaw, 0f) * Vector3.right):F1} m aside, {Vector3.Dot(Her.transform.position - bot.Position, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward):F1} m ahead, {Her.State}");
                }
                yield return Picture($"view-{chapter}-turned");
                watching = false; log = null; yield return null;
            }
        }
    }
}
#endif
