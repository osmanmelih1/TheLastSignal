#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// HOSPITAL-RUNNER-PRODUCTION-INTEGRATION-01. "runner-v2": the contract between the Runner's code and Hayrunisa's v2.0
    /// model, the moment of the blow, slopes, stairs, a narrow passage and death on a slope. "runner-crowd": frame times
    /// with many Runners in the view, because the model has no levels of detail. Neither changes a value of the game.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static readonly string[] RunnerClips =
            { "Runner_Attack", "Runner_Death", "Runner_Hit", "Runner_Idle", "Runner_IdleStep", "Runner_Run", "Runner_RunSlow", "Runner_Walk" };

        private IEnumerator RunnerV2Scenario()
        {
            report.Info("=== scenario runner-v2: model, clips and contract of Runner v2.0");
            ChapterCarryOver.Clear();
            yield return LoadScene("Awakening");
            if (!bot.Bind()) { Abort("player present", "Awakening"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            npcs.Quiet = quietObservers = true;
            RunnerBrain runner = FindObjectsByType<RunnerBrain>(FindObjectsSortMode.None).FirstOrDefault(r => !r.IsDead);
            if (runner)
            {
                // the hospital has no Runner of its own, a sleeping copy of this one comes along
                var shelf = new GameObject("Test shelf"); shelf.SetActive(false); DontDestroyOnLoad(shelf);
                shelved = Instantiate(runner, shelf.transform); shelved.name = "Runner_Copy";
            }
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) if (npc != runner) npc.gameObject.SetActive(false);
            if (!runner) { report.Fail("a Runner in the chapter", "none"); yield break; }
            report.Intervention(E2EEvidence.ApiProbe, "one Runner stays, the player is healed after every blow");

            var agent = runner.GetComponent<NavMeshAgent>();
            var driver = runner.GetComponent<AgentAnimationDriver>();
            Animator model = runner.Visual.GetComponentInChildren<Animator>();
            CheckModel("runner v2", runner.Visual, model);
            CheckRunnerContract(runner, agent, driver, model);

            // 1. The three speeds of the brain, each with its own clip. The brain rests so the speed can be set.
            if (!LongestWay(out Vector3 from, out Vector3 to)) { report.Fail("a straight way for the Runner", "none"); yield break; }
            Put(from + Vector3.up * 0.05f + (from - to).normalized * 0.5f);
            foreach ((float speed, string clip) in new[] { (runner.Config.PatrolSpeed, "Runner_Walk"), (runner.Config.InvestigateSpeed, "Runner_RunSlow"), (runner.Config.ChaseSpeed, "Runner_Run") })
            {
                runner.enabled = false;
                agent.enabled = true;
                agent.Warp(from); agent.isStopped = false; agent.stoppingDistance = 0f; agent.speed = speed;
                runner.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));
                agent.SetDestination(to);
                yield return WaitSeconds(0.6f);
                var ankle = new List<float>(); var toes = new List<float>();
                Coroutine beside = StartCoroutine(TrackToes(model, speed > 5f ? 1f : 1.4f, toes));
                yield return Track(model, speed > 5f ? 1f : 1.4f, ankle, null);
                yield return beside;
                float hover = runner.transform.position.y - FloorUnder(runner.transform.position);
                string shown = model.GetCurrentAnimatorClipInfo(0).OrderByDescending(c => c.weight).Select(c => c.clip.name).FirstOrDefault();
                report.Check(shown == clip && Mathf.Abs(agent.velocity.magnitude - speed) < 0.4f, $"runner at {speed:F1} m/s shows its own clip", $"{shown}, body {agent.velocity.magnitude:F1} m/s, Speed {model.GetFloat("Speed"):F2}");
                ankle.Sort(); toes.Sort();
                float planted = toes.Count > 0 ? toes[toes.Count / 2] : 99f;
                report.Check(planted < Mathf.Max(0.35f, speed * 0.15f), $"runner v2 at {speed:F1} m/s: the toes on the ground stay where they are", $"toes {planted:F2} m/s in the middle, worst {(toes.Count > 0 ? toes[^1] : 99f):F2}, {toes.Count} contacts; ankle {(ankle.Count > 0 ? ankle[ankle.Count / 2] : 99f):F1} m/s (it lifts while the toes stand); body {hover:F2} m over the collider of the floor");
                CheckArmsDown($"runner v2 at {speed:F1} m/s", model);
                yield return Side($"runner2-{clip}", runner.Visual, 80f);
            }
            runner.enabled = true;
            model.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // 2. The blow: the code counts the damage at 0.35 s, the hand should be farthest forward in the same moment.
            Put(to + Vector3.up * 0.05f);
            agent.Warp(Vector3.MoveTowards(to, from, 5f));
            float struckAt = -1f, hurtAt = -1f, handAt = -1f, reach = float.NegativeInfinity;
            int health = bot.Health.Current, blows = 0;
            void Struck() { if (blows++ == 0) struckAt = Time.time; }
            runner.AttackStarted += Struck;
            Transform left = model.GetBoneTransform(HumanBodyBones.LeftHand), right = model.GetBoneTransform(HumanBodyBones.RightHand);
            for (int i = 0; i < 600 && (struckAt < 0f || Time.time - struckAt < 0.75f); i++)
            {
                yield return new WaitForEndOfFrame();
                if (struckAt < 0f) continue;
                if (hurtAt < 0f && bot.Health.Current < health) hurtAt = Time.time;
                float forward = Mathf.Max(Vector3.Dot(left.position - runner.transform.position, runner.transform.forward), Vector3.Dot(right.position - runner.transform.position, runner.transform.forward));
                if (forward > reach) { reach = forward; handAt = Time.time; }
            }
            runner.AttackStarted -= Struck;
            report.Check(struckAt > 0f && hurtAt > 0f && Mathf.Abs(hurtAt - struckAt - runner.Config.AttackWindup) < 0.06f, "the blow hurts after the wind-up of the settings", $"{hurtAt - struckAt:F2} s, setting {runner.Config.AttackWindup:F2} s");
            report.Check(handAt > 0f && Mathf.Abs(handAt - hurtAt) < 0.12f, "the hand is farthest forward when the blow hurts", $"hand after {handAt - struckAt:F2} s, {reach:F2} m in front, damage after {hurtAt - struckAt:F2} s");
            report.Check(health - bot.Health.Current == runner.Config.AttackDamage * Mathf.Max(1, blows) || health - bot.Health.Current == runner.Config.AttackDamage, "damage of one blow as set", $"{health} -> {bot.Health.Current}, setting {runner.Config.AttackDamage}");
            KeepAlive();

            // 3. Hit while running: the legs go on.
            Put(to + Vector3.up * 0.05f);
            agent.Warp(from);
            for (int i = 0; i < 300 && agent.velocity.magnitude < runner.Config.ChaseSpeed - 1f && Vector3.Distance(runner.transform.position, bot.Position) > 4f; i++) yield return null;
            float before = agent.velocity.magnitude;
            runner.GetComponent<Health>().ApplyDamage(5);
            bool seen = false;
            for (int i = 0; i < 12; i++) { yield return null; seen |= Enumerable.Range(0, model.layerCount).Any(l => model.GetCurrentAnimatorClipInfo(l).Concat(model.GetNextAnimatorClipInfo(l)).Any(c => c.clip.name == "Runner_Hit")); }
            report.Check(seen && agent.velocity.magnitude > before - 1.5f, "a hit shows on the upper body and does not stop the legs", $"{before:F1} -> {agent.velocity.magnitude:F1} m/s, hit clip {seen}");
            yield return Side("runner2-hit", runner.Visual, 60f);

            // 4. The narrowest place of the chapter a Runner may use.
            if (NarrowWay(out Vector3 gap, out Vector3 along, out float width))
            {
                Vector3 start = Reach(gap, -along, 4f), end = Reach(gap, along, 4f);
                Put(end + Vector3.up * 0.05f);
                agent.Warp(start);
                int inside = 0, frames = 0; bool arrived = false;
                for (int i = 0; i < 400 && !arrived; i++)
                {
                    yield return new WaitForEndOfFrame();
                    KeepAlive(); frames++;
                    if (HandInWall(left) || HandInWall(right)) inside++;
                    arrived = Vector3.Distance(runner.transform.position, bot.Position) < 1.8f;
                    if (i == 25) yield return Picture("runner2-narrow");
                }
                report.Check(arrived, "the Runner gets through the narrowest passage", $"free width {width + 2f * agent.radius:F2} m at {gap:F1}, {frames} frames");
                report.Info($"a hand inside a wall on {inside} of {frames} frames in the narrow passage (known limit of the model, see its BILINEN_SORUNLAR.md)");
            }
            else report.Info("no narrow passage on this NavMesh, NOT RUN");

            // 5. Slopes and stairs, up and down, and death on them.
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" }) yield return RunnerOnSlope(chapter);
            if (sideCamera) Destroy(sideCamera.gameObject);
            npcs.Quiet = quietObservers = false;
        }

        private static RunnerBrain shelved;

        private static RunnerBrain AnyRunner() =>
            shelved ? shelved : FindObjectsByType<RunnerBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(r => !r.IsDead) ?? Resources.FindObjectsOfTypeAll<RunnerBrain>().FirstOrDefault();

        private IEnumerator RunnerOnSlope(string chapter)
        {
            ChapterCarryOver.Clear();
            yield return LoadScene(chapter);
            if (!bot.Bind()) { Abort("player present", chapter); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            RunnerBrain source = AnyRunner();
            if (!source) { report.Info($"{chapter}: no Runner to copy, slope NOT RUN"); yield break; }
            if (!Slope(out Vector3 low, out Vector3 high, out float angle)) { report.Info($"{chapter}: no slope on the NavMesh, NOT RUN"); yield break; }
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            GameObject copy = Instantiate(source.gameObject, low, Quaternion.identity, null);
            copy.name = "Runner_Slope"; copy.SetActive(true);
            yield return WaitFrames(3);
            var runner = copy.GetComponent<RunnerBrain>(); var agent = copy.GetComponent<NavMeshAgent>();
            Animator model = runner.Visual.GetComponentInChildren<Animator>();
            model.cullingMode = AnimatorCullingMode.AlwaysAnimate; // bones are measured while the player looks elsewhere
            foreach ((Vector3 a, Vector3 b, string way) in new[] { (low, high, "up"), (high, low, "down") })
            {
                Put(b + Vector3.up * 0.05f);
                agent.Warp(a);
                float highest = float.NegativeInfinity, lowest = float.PositiveInfinity; bool arrived = false; int frames = 0;
                for (int i = 0; i < 400 && !arrived; i++)
                {
                    // It may have lost sight of a player who was put elsewhere. This part is about the way, not about seeing.
                    if (i % 60 == 59 && runner.State != NpcState.Chase) Audio.SoundBus.Publish(bot.Position, 30f, Audio.SoundKind.Gunshot, bot.Player.gameObject);
                    yield return new WaitForEndOfFrame();
                    KeepAlive(); frames++;
                    float sole = LowestFoot(model) - FloorUnder(LowestFootAt(model));
                    if (frames > 5) { highest = Mathf.Max(highest, sole); lowest = Mathf.Min(lowest, sole); }
                    arrived = Vector3.Distance(runner.transform.position, bot.Position) < 1.9f;
                    if (i == 25) yield return Side($"runner2-{chapter}-{way}", runner.Visual, way == "up" ? 160f : 20f); // from the lower side
                }
                report.Check(arrived, $"{chapter}: the Runner follows {way} a slope of {angle:F0} degrees, {high.y - low.y:F1} m high", $"{frames} frames; the lower foot bone was {lowest:F2} to {highest:F2} m over the floor");
            }
            Put(high + Vector3.up * 0.05f);
            agent.Warp(Vector3.Lerp(low, high, 0.5f));
            yield return WaitFrames(5);
            runner.GetComponent<Health>().ApplyDamage(9999);
            yield return WaitSeconds(2.8f);
            npcs.CheckBodyLiesDown(runner);
            float above = float.NegativeInfinity, below = float.PositiveInfinity;
            foreach (HumanBodyBones bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                Vector3 at = model.GetBoneTransform(bone).position; float gapHere = at.y - FloorUnder(at);
                above = Mathf.Max(above, gapHere); below = Mathf.Min(below, gapHere);
            }
            report.Info($"{chapter}: dead on a slope of {angle:F0} degrees, parts of the body {below:F2} to {above:F2} m over the floor");
            yield return Side($"runner2-{chapter}-dead", runner.Visual, 160f);
            Destroy(copy);
            yield return DeathOnGround(chapter, "Runner", shelved ? shelved.gameObject : source.gameObject, low, high, angle);
        }

        // Speed over the ground of the toes that stand on it: the lowest 2 cm of the way of each foot.
        private static IEnumerator TrackToes(Animator model, float seconds, List<float> speeds)
        {
            Transform[] toes = { model.GetBoneTransform(HumanBodyBones.LeftToes), model.GetBoneTransform(HumanBodyBones.RightToes) };
            var last = toes.Select(t => t.position).ToArray();
            var steps = new List<(int foot, float height, float speed)>();
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                yield return new WaitForEndOfFrame();
                for (int i = 0; i < 2; i++)
                {
                    Vector3 step = toes[i].position - last[i]; step.y = 0f; last[i] = toes[i].position;
                    if (Time.deltaTime > 0f) steps.Add((i, toes[i].position.y - model.transform.position.y, step.magnitude / Time.deltaTime));
                }
            }
            foreach (var foot in steps.GroupBy(s => s.foot))
            {
                float ground = foot.Min(s => s.height) + 0.02f;
                speeds.AddRange(foot.Where(s => s.height <= ground).Select(s => s.speed));
            }
        }

        private static Vector3 LowestFootAt(Animator model) =>
            new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }.Select(b => model.GetBoneTransform(b).position).OrderBy(p => p.y).First();

        private void CheckRunnerContract(RunnerBrain runner, NavMeshAgent agent, AgentAnimationDriver driver, Animator model)
        {
            RuntimeAnimatorController controller = model.runtimeAnimatorController;
            string[] clips = controller.animationClips.Where(c => c).Select(c => c.name).Distinct().OrderBy(n => n).ToArray();
            report.Check(controller.name == "AC_TLS_Runner" && RunnerClips.All(clips.Contains) && clips.Length == RunnerClips.Length, "the Runner uses the v2.0 controller and only its own eight clips", $"{controller.name}: {string.Join(", ", clips)}");
            var wanted = new[] { ("Speed", AnimatorControllerParameterType.Float), ("Attack", AnimatorControllerParameterType.Trigger), ("Hit", AnimatorControllerParameterType.Trigger), ("Dead", AnimatorControllerParameterType.Bool), ("IsListening", AnimatorControllerParameterType.Bool) };
            report.Check(wanted.All(w => model.parameters.Any(p => p.name == w.Item1 && p.type == w.Item2)), "Animator parameters as agreed", string.Join(", ", model.parameters.Select(p => $"{p.name} {p.type}")));
            report.Check(ReferenceEquals(Get(driver, "animator"), model) && driver.DrivesDeathPose && !model.applyRootMotion, "the driver holds this Animator, the clip shows the death, root motion is off", $"root motion {model.applyRootMotion}");
            report.Check(runner.Visual && runner.Visual.IsChildOf(runner.transform) && runner.Visual.name == "Visual", "the Runner points at its own Visual", runner.Visual ? runner.Visual.name : "none");
            var c = runner.Config;
            report.Check(c.PatrolSpeed == 2f && c.InvestigateSpeed == 3.5f && c.ChaseSpeed == 6.5f && c.AttackRange == 1.6f && c.AttackDamage == 15 && c.AttackWindup == 0.35f && c.AttackCooldown == 1.2f && runner.GetComponent<Health>().Maximum == 75,
                "speeds, attack and health unchanged", $"{c.PatrolSpeed}/{c.InvestigateSpeed}/{c.ChaseSpeed} m/s, {c.AttackRange} m, {c.AttackDamage}, {c.AttackWindup} s, {c.AttackCooldown} s, health {runner.GetComponent<Health>().Maximum}");
            report.Info($"agent radius {agent.radius:F2} height {agent.height:F2} acceleration {agent.acceleration:F0} angular {agent.angularSpeed:F0}; colliders {string.Join(", ", runner.GetComponentsInChildren<Collider>(true).Select(k => $"{k.name} {k.GetType().Name} {k.bounds.size:F2}"))}");
            report.Check(runner.GetComponentsInChildren<Canvas>(true).Length == 0, "no health bar on the Runner");
        }

        // ================================================================ places on the NavMesh of the chapter

        private static IEnumerable<(Vector3 centre, Vector3 normal, float area)> NavTriangles()
        {
            NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
            for (int i = 0; i < mesh.indices.Length; i += 3)
            {
                Vector3 a = mesh.vertices[mesh.indices[i]], b = mesh.vertices[mesh.indices[i + 1]], c = mesh.vertices[mesh.indices[i + 2]], cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude > 1e-6f) yield return ((a + b + c) / 3f, cross.normalized * Mathf.Sign(cross.y), cross.magnitude * 0.5f);
            }
        }

        private static float Free(Vector3 at, Vector3 way, float most) => NavMesh.Raycast(at, at + way * most, out NavMeshHit hit, NavMesh.AllAreas) ? hit.distance : most;

        // Follows the surface step by step, so stairs and slopes count as well as flat floors.
        private static Vector3 Reach(Vector3 at, Vector3 way, float most)
        {
            for (float gone = 0f; gone < most; gone += 0.3f)
            {
                if (!NavMesh.SamplePosition(at + way * 0.3f, out NavMeshHit next, 0.45f, NavMesh.AllAreas) || Vector3.ProjectOnPlane(next.position - at - way * 0.3f, Vector3.up).magnitude > 0.1f) break;
                at = next.position;
            }
            return at;
        }

        private bool LongestWay(out Vector3 from, out Vector3 to)
        {
            from = to = default; float best = 0f;
            foreach (var t in NavTriangles().Where(t => t.normal.y > 0.999f).OrderByDescending(t => t.area).Take(40))
                for (int turn = 0; turn < 180; turn += 15)
                {
                    Vector3 way = Quaternion.Euler(0f, turn, 0f) * Vector3.forward;
                    float ahead = Free(t.centre, way, 14f), back = Free(t.centre, -way, 14f);
                    Vector3 a = Reach(t.centre, -way, back), b = Reach(t.centre, way, ahead);
                    if (ahead + back <= best || Mathf.Abs(a.y - b.y) > 0.1f || Physics.Linecast(a + Vector3.up, b + Vector3.up, WorldMask & ~(1 << 7), QueryTriggerInteraction.Ignore)) continue;
                    best = ahead + back; from = a; to = b;
                }
            return best > 9f;
        }

        // Free on two sides, close on the other two, and long enough to run through.
        private static bool NarrowWay(out Vector3 at, out Vector3 along, out float width)
        {
            at = along = default; width = 1.6f; bool found = false;
            foreach (var t in NavTriangles().Where(t => t.normal.y > 0.99f))
                for (int turn = 0; turn < 180; turn += 30)
                {
                    Vector3 way = Quaternion.Euler(0f, turn, 0f) * Vector3.forward, side = Vector3.Cross(Vector3.up, way);
                    float across = Free(t.centre, side, 3f) + Free(t.centre, -side, 3f);
                    if (across >= width || across < 0.15f || Free(t.centre, way, 4f) < 2.5f || Free(t.centre, -way, 4f) < 2.5f) continue;
                    at = t.centre; along = way; width = across; found = true;
                }
            return found;
        }

        private static bool Slope(out Vector3 low, out Vector3 high, out float angle)
        {
            low = high = default; angle = 0f; float best = 1.2f;
            foreach (var t in NavTriangles().Where(t => t.normal.y < 0.97f && t.area > 0.5f).OrderByDescending(t => t.area).Take(30))
            {
                Vector3 up = Vector3.ProjectOnPlane(-new Vector3(t.normal.x, 0f, t.normal.z), Vector3.up).normalized;
                Vector3 a = Reach(t.centre, -up, 6f), b = Reach(t.centre, up, 6f);
                if (b.y - a.y <= best) continue;
                best = b.y - a.y; low = a; high = b; angle = Vector3.Angle(t.normal, Vector3.up);
            }
            return angle > 0f;
        }

        private static float FloorUnder(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 0.9f, Vector3.down, out RaycastHit hit, 4f, WorldMask & ~(1 << 7), QueryTriggerInteraction.Ignore) ? hit.point.y : at.y;

        private static float LowestFoot(Animator model) => Mathf.Min(
            Mathf.Min(model.GetBoneTransform(HumanBodyBones.LeftToes).position.y, model.GetBoneTransform(HumanBodyBones.RightToes).position.y),
            Mathf.Min(model.GetBoneTransform(HumanBodyBones.LeftFoot).position.y, model.GetBoneTransform(HumanBodyBones.RightFoot).position.y));

        private static bool HandInWall(Transform hand) => Physics.CheckSphere(hand.position, 0.02f, WorldMask & ~(1 << 7), QueryTriggerInteraction.Ignore);

        // ================================================================ scenario "runner-crowd"

        private IEnumerator RunnerCrowdScenario()
        {
            report.Info($"=== scenario runner-crowd at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}. Real time, no frame limit, copies of one Runner");
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate;
            float capture = Time.captureDeltaTime;
            var log = new FrameLog();
            npcs.Quiet = quietObservers = true;
            try
            {
                foreach ((string chapter, Vector3 place0) in new[] { ("ForgottenCity", new Vector3(4f, 5f, -84f)), ("LastSignal", new Vector3(-3f, 12f, 26f)) })
                {
                    Vector3 at = place0;
                    Time.captureDeltaTime = capture;
                    ChapterCarryOver.Clear();
                    yield return LoadScene(chapter);
                    if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                    bot.CombatEnabled = false;
                    yield return WaitReal(ScreenFader_Clear, 8f);
                    RunnerBrain any = AnyRunner();
                    GameObject source = any ? any.gameObject : null;
                    foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
                    if (!source) { report.Fail("a Runner to copy", chapter); continue; }
                    if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 8f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore)) at = floor.point + Vector3.up * 0.05f;
                    Put(at);
                    bot.Camera.SetLook(0f, 6f);
                    QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 0f;
                    var crowd = new List<RunnerBrain>();
                    foreach (int count in new[] { 0, 4, 8, 12 })
                    {
                        while (crowd.Count < count)
                        {
                            float turn = (crowd.Count % 4 - 1.5f) * 14f, far = 6f + crowd.Count / 4 * 2.5f;
                            Vector3 place = at + Quaternion.Euler(0f, turn, 0f) * Vector3.forward * far;
                            if (NavMesh.SamplePosition(place, out NavMeshHit spot, 4f, NavMesh.AllAreas)) place = spot.position;
                            GameObject copy = Instantiate(source, place, Quaternion.Euler(0f, 180f, 0f));
                            copy.SetActive(true);
                            crowd.Add(copy.GetComponent<RunnerBrain>());
                        }
                        float until = Time.realtimeSinceStartup + 2f;
                        while (Time.realtimeSinceStartup < until) { KeepAlive(); yield return null; }
                        log.Clear();
                        until = Time.realtimeSinceStartup + 5f;
                        while (Time.realtimeSinceStartup < until) { KeepAlive(); bot.Camera.SetLook(0f, 6f); yield return null; log.Add(); }
                        report.Info(log.Report($"{chapter} with {count} Runners close by"));
                        if (count == 12) yield return Picture($"runner2-crowd-{chapter}");
                    }
                    report.Check(crowd.Count(r => r && !r.IsDead) == 12, "twelve Runners alive during the measurement", $"{chapter}: {crowd.Count(r => r && !r.IsDead)}, on the NavMesh {crowd.Count(r => r && r.GetComponent<NavMeshAgent>().isOnNavMesh)}, in view {crowd.Count(r => r && r.GetComponentsInChildren<SkinnedMeshRenderer>().Any(s => s.isVisible))}");
                }
            }
            finally
            {
                QualitySettings.vSyncCount = vsync; Application.targetFrameRate = limit; Time.captureDeltaTime = capture;
                log.Dispose();
                npcs.Quiet = quietObservers = false;
            }
        }
    }
}
#endif
