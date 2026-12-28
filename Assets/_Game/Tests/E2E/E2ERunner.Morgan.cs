#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Story;
using TheLastSignal.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// "morgan": the delivered model on the companion. Which clip plays at which speed, whether the feet hold the ground, and
    /// how standing, walking, running, crouching, turning and talking follow each other. The look itself is for people to judge.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private Animator HerModel => Her ? Her.GetComponentInChildren<Animator>() : null;

        private static string Playing(Animator model, int layer = 0) => string.Join("+", model.GetCurrentAnimatorClipInfo(layer).Where(k => k.weight > 0.05f)
            .OrderByDescending(k => k.weight).Select(k => $"{k.clip.name} {k.weight:F2}"));

        private bool Plays(string clip, float weight = 0.5f) =>
            HerModel.GetCurrentAnimatorClipInfo(0).Concat(HerModel.GetNextAnimatorClipInfo(0)).Any(k => k.clip.name == clip && k.weight >= weight);

        /// <summary>The lowest point of the skin of the feet over the floor. Below zero the shoe is in the ground.</summary>
        private float SoleGap(Animator model)
        {
            float low = Mathf.Min(model.GetBoneTransform(HumanBodyBones.LeftToes).position.y, model.GetBoneTransform(HumanBodyBones.RightToes).position.y);
            Vector3 from = model.transform.position + Vector3.up * 0.8f;
            return Physics.Raycast(from, Vector3.down, out RaycastHit floor, 2f, CompanionFloor, QueryTriggerInteraction.Ignore) ? low - floor.point.y : 99f;
        }

        private IEnumerator MorganScenario()
        {
            report.Info("=== scenario morgan: the delivered model on the companion");
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            RunnerBrain any = FindFirstObjectByType<RunnerBrain>(); NpcBrain spare = any ? Instantiate(any) : null; if (spare) spare.gameObject.SetActive(false);
            NobodyElse();
            CompleteUntilExit("ForgottenCity");
            Animator model = HerModel;
            report.Check(Her.ShowsModel && model && model.isHuman && !model.applyRootMotion && model.transform.lossyScale == Vector3.one,
                "the real model stands there, humanoid, no root motion, scale 1", model ? $"{model.runtimeAnimatorController.name}, {model.transform.lossyScale}" : "none");
            if (!model) yield break;
            int capsules = Her.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.StartsWith("PLACEHOLDER"));
            float head = model.GetBoneTransform(HumanBodyBones.Head).position.y - model.transform.position.y;
            report.Check(capsules == 0 && head > 1.25f && head < 1.6f, "no capsule, the height of a girl of 1.54 m", $"head bone {head:F2} m, capsules {capsules}");
            model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform body = model.transform;

            yield return SheRests("standing", 6f);
            yield return WaitSeconds(1f);
            report.Check(Plays("Idle") && Mathf.Abs(SoleGap(model)) < 0.12f, "standing she breathes, the feet are on the floor", $"{Playing(model)}, toes {SoleGap(model) * 100f:F1} cm over the floor");
            yield return Side("morgan-idle", body, 200f);

            var goals = new List<Vector3>();
            foreach (Vector3 place in FindObjectsByType<Pickup>(FindObjectsSortMode.None).Select(p => p.transform.position).Concat(FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None).Select(c => c.InteractPosition)))
                if (bot.TryReachablePoint(place, 3f, out Vector3 point, out _)) goals.Add(point);
            foreach ((string name, bool sprint, bool crouch, string clip, float pace) in new[] { ("walk", false, false, "Walk", 3.5f), ("run", true, false, "Run", 6f), ("crouch-walk", false, true, "CrouchWalk", 1.75f) })
            {
                var ways = goals.Select(g => (g, ok: bot.TryReachablePoint(g, 1f, out _, out float length), length)).Where(w => w.ok).OrderByDescending(w => w.length).ToList();
                if (ways.Count == 0) { report.Fail(name, "no way"); continue; }
                if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.7f); report.Check(Plays("CrouchIdle"), "she crouches with the player", Playing(model)); yield return Side("morgan-crouch", body, 80f); }
                var way = new E2EResult(); var toes = new List<float>(); var speeds = new List<float>(); int shown = 0, frames = 0; bool done = false;
                Coroutine walk = StartCoroutine(bot.MoveTo(ways[0].g, 1f, 90f, sprint, way));
                yield return WaitSeconds(sprint ? 3.5f : 2.5f);
                IEnumerator Count() { Vector3 last = Her.transform.position; while (!done) { yield return null; if (Time.deltaTime <= 0f) continue; frames++; if (Plays(clip, 0.35f)) shown++; Vector3 s = Her.transform.position - last; s.y = 0f; speeds.Add(s.magnitude / Time.deltaTime); last = Her.transform.position; } }
                StartCoroutine(Count());
                yield return TrackToes(model, 1.6f, toes);
                string playing = Playing(model);
                yield return Side("morgan-" + name, body, 80f);
                yield return Side("morgan-" + name + "-front", body, 160f);
                done = true; toes.Sort(); speeds.Sort();
                float planted = toes.Count > 0 ? toes[toes.Count / 2] : 99f, middle = speeds.Count > 0 ? speeds[speeds.Count / 2] : 0f;
                report.Check(shown > frames * 0.6f && Mathf.Abs(middle - pace) < 1.4f, $"{name}: the right clip at the right speed", $"{playing}, body {middle:F2} m/s, shown {shown}/{frames}");
                report.Check(planted < Mathf.Max(0.45f, middle * 0.2f), $"{name}: the planted foot holds the ground", $"{planted:F2} m/s in the middle, {toes.Count} contacts");
                StopCoroutine(walk); bot.Stop();
                float t = 0f;
                for (; t < 5f && !Plays(crouch ? "CrouchIdle" : "Idle", 0.9f); t += Time.deltaTime) yield return null;
                report.Check(t < 4f, $"{name}: she comes to rest without hanging in the step", $"{t:F1} s, {Playing(model)}");
                if (!crouch) continue;
                // Under a branch or beside a car the player cannot stand up: a few steps to where there is room.
                Vector3 low = bot.Position;
                for (int i = 0; i < 6 && bot.Motor.IsCrouching; i++)
                {
                    yield return input.Tap(Key.C); yield return WaitSeconds(0.2f);
                    if (bot.Motor.IsCrouching && bot.TryReachablePoint(low + Quaternion.Euler(0f, 60f * i, 0f) * Vector3.forward * 3f, 1.5f, out Vector3 room, out _)) yield return bot.MoveTo(room, 0.6f, 5f, false, way);
                }
                report.Check(!bot.Motor.IsCrouching, "the player found room to stand up", bot.Position.ToString("F1"));
                yield return WaitSeconds(0.8f); report.Check(!model.GetBool("Crouch") && (Plays("Idle") || Plays("Walk", 0.1f) || Plays("WalkSlow", 0.1f)), "she stands up with the player", Playing(model));
            }

            // the way back at once: the body turns to where it goes, and no joint flips
            var there = new E2EResult(); Vector3 start = bot.Position;
            Vector3 aside = goals.OrderBy(g => Mathf.Abs(Vector3.Distance(g, start) - 18f)).First();
            float worst = 0f; bool watching = true; string flipped = ""; Transform[] joints = { model.GetBoneTransform(HumanBodyBones.LeftUpperLeg), model.GetBoneTransform(HumanBodyBones.RightUpperLeg), model.GetBoneTransform(HumanBodyBones.Spine), model.GetBoneTransform(HumanBodyBones.LeftUpperArm), model.GetBoneTransform(HumanBodyBones.RightUpperArm) };
            IEnumerator Joints()
            {
                Quaternion[] was = joints.Select(j => j.localRotation).ToArray();
                while (watching)
                {
                    yield return new WaitForEndOfFrame();
                    for (int i = 0; i < joints.Length; i++) { float a = Quaternion.Angle(was[i], joints[i].localRotation); if (a > worst) { worst = a; flipped = $"{joints[i].name} in {Playing(model)}"; } was[i] = joints[i].localRotation; }
                }
            }
            StartCoroutine(Joints());
            Coroutine go = StartCoroutine(bot.MoveTo(aside, 1f, 30f, true, there)); yield return WaitSeconds(2.2f); StopCoroutine(go);
            go = StartCoroutine(bot.MoveTo(start, 1f, 30f, true, there)); yield return WaitSeconds(2.2f); StopCoroutine(go); bot.Stop();
            yield return SheRests("after a sudden turn", 6f);
            watching = false;
            report.Check(worst < 45f, "no joint flips while starting, turning back and stopping", $"{worst:F0} deg in one frame, {flipped}");

            Her.WaitAt(null, null, true);
            yield return WaitSeconds(1f);
            report.Check(Plays("Talking"), "she talks when a director asks for it", Playing(model));
            yield return Side("morgan-talk", body, 200f);
            Her.ResumeFollow();
            yield return WaitSeconds(0.6f);
            report.Check(!Plays("Talking", 0.6f), "and goes on afterwards", Playing(model));
            // face and pastimes of the second package
            var adapter = Her.GetComponent<CompanionAnimator>(); int faces = model.GetLayerIndex("Face"), lips = model.GetLayerIndex("Lips");
            report.Check(faces > 0 && lips > 0 && model.GetLayerWeight(faces) > 0.99f, "the face layers are there", $"face {faces}, lips {lips}");
            var missing = new List<string>();
            foreach (StoryLine line in StoryLine.Opening.Concat(StoryLine.ShortOpening).Concat(StoryLine.Finale).Concat(StoryLine.ShortFinale))
                if (line.Speaker == "Morgan" && !model.HasState(lips, Animator.StringToHash("Lip_" + line.Id))) missing.Add(line.Id);
            report.Check(missing.Count == 0, "every line of hers has a mouth clip with the same id", string.Join(", ", missing));
            report.Info("Mouth and recorded voice together are judged in the scenarios opening and rescue-ladder.");
            string calm = adapter.FaceShown; var seen = new HashSet<string>(); bool returned = false;
            for (float t = 0f; t < 34f; t += Time.deltaTime) { yield return null; string now = Playing(model); foreach (string k in new[] { "LookAround", "CheckSurroundings", "RelaxIdle" }) if (Plays(k)) { seen.Add(k); if (seen.Count == 1 && t < 20f) returned = false; } if (seen.Count > 0 && Plays("Idle", 0.95f)) returned = true; if (seen.Count == 1 && !File.Exists("Logs/E2E/morgan-pastime-1280x720.png") && Plays("LookAround", 0.95f)) yield return Side("morgan-pastime", body, 160f); }
            report.Check(seen.Count >= 2 && returned, "standing for long she looks around and comes back to rest", $"{string.Join(", ", seen)}, face {calm}");
            Vector3 origin = bot.Position; go = StartCoroutine(bot.MoveTo(aside, 1f, 30f, true, there)); float moved = 0f;
            for (float t = 0f; t < 3f; t += Time.deltaTime) { yield return null; if (Her.State is CompanionState.Follow or CompanionState.CatchUp) moved += Time.deltaTime; if (moved > 0.5f) break; }
            report.Check(moved > 0.4f && adapter.Extra == 0 && (Plays("Walk", 0.2f) || Plays("Run", 0.2f) || Plays("WalkSlow", 0.2f)), "walking off ends it at once", Playing(model));
            StopCoroutine(go); bot.Stop(); yield return SheRests("after that", 6f);

            // an enemy that comes: a start, then alert; the feet stay hers to move
            npcs.RemoveEnemies("one of our own follows"); yield return WaitSeconds(0.5f);
            Vector3 there2 = Reach(bot.Position, Her.transform.forward, 9f); NpcBrain hunter = spare; if (!hunter) { report.Fail("an enemy to be afraid of", "no Runner in this chapter"); yield break; }
            hunter.transform.position = there2; hunter.gameObject.SetActive(true); hunter.enabled = true; bool start1 = false, alert = false, fear = false;
            for (float t = 0f; t < 6f; t += Time.deltaTime) { yield return null; KeepAlive(); if (t < 3f && Mathf.Repeat(t, 0.8f) < 0.03f) SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player.gameObject); start1 |= Plays("DangerReact"); alert |= Plays("AlertIdle"); fear |= adapter.FaceShown == "Face_Fear"; if (start1 && alert && fear) break; }
            report.Check((start1 || alert || Her.State is CompanionState.Follow or CompanionState.CatchUp) && fear, "an enemy close by shows on her", $"start {start1}, alert {alert}, face {adapter.FaceShown}, {Her.State}");
            yield return Side("morgan-danger", body, 160f);
            if (hunter) hunter.gameObject.SetActive(false);
            report.Info("Not driven by the game: Hide needs cover markers, and no chapter has any; NarrowWalk, StairsUp, StairsDown, TurnInPlace and the notebook are in the library, no code calls them.");
        }

        /// <summary>
        /// "perf-rescue": real frame times of the rescue, from the empty roof to the flight. The 90 s of defense before it run
        /// in test time and are not measured. One game at a time.
        /// </summary>
        private IEnumerator PerfRescueScenario()
        {
            report.Info($"=== scenario perf-rescue at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}");
            yield return CompanionStart("LastSignal");
            if (aborted) yield break;
            Shield();
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate; float capture = Time.captureDeltaTime;
            var log = new FrameLog(); var ticker = gameObject.AddComponent<FrameTicker>(); bool counting = false; float skip = 0f;
            ticker.Tick = () => { if (counting && (skip -= Time.unscaledDeltaTime) <= 0f) log.Add(); };
            void Real(bool on) { QualitySettings.vSyncCount = on ? 0 : vsync; Application.targetFrameRate = on ? -1 : limit; Time.captureDeltaTime = on ? 0f : capture; }
            IEnumerator Part(string name, System.Func<bool> until, float longest)
            {
                log.Clear(); skip = 0.3f; counting = true;
                for (float t = 0f; t < longest && !until(); t += Time.unscaledDeltaTime) { KeepAlive(); yield return null; }
                counting = false; report.Info(log.Report(name));
            }
            try
            {
                var session = FindFirstObjectByType<GameSession>(); var finale = FindFirstObjectByType<RescueFinale>(); var objectives = session.GetComponent<ObjectiveSystem>();
                Real(true);
                yield return Part("roof, Morgan beside the player", () => false, 5f);
                Real(false);
                if (!TryStartWave(out IEnumerator start)) { report.Fail("the wave starts", "no"); yield break; }
                yield return start;
                yield return KeepAliveUntil(() => IsEvacuating(objectives) || session.IsOver, 100f);
                Real(true);
                yield return Part("helicopter approaches, enemies on the roof", () => finale.Phase == RescuePhase.Ready, 12f);
                yield return Part("helicopter hovers, ladder down", () => false, 4f);
                npcs.RemoveEnemies("only the pictures are measured");
                var result = new E2EResult();
                yield return bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), result, true);
                yield return Part("Morgan climbs", () => finale.Phase != RescuePhase.Climbing || finale.Shot.PassengerStage == LadderStage.Seated, 45f);
                yield return Part("Tony climbs", () => finale.Phase != RescuePhase.Climbing, 40f);
                yield return Part("last talk in the cabin", () => finale.Phase != RescuePhase.Pullback || finale.Shot.EndingSecond > 7.5f, 30f);
                yield return Part("flight over the city", () => finale.Phase != RescuePhase.Pullback, 30f);
                yield return Part("last screen", () => false, 6f);
                report.Check(session.State == GameState.Won || finale.Phase == RescuePhase.Complete, "the rescue ran to its end in real time", $"{session.State} {finale.Phase}");
            }
            finally { Real(false); Destroy(ticker); }
        }
    }
}
#endif
