#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Audio;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// TLS-OVERNIGHT-PRODUCTION-INTEGRATION-02. "listener-v2": the contract between the Listener's code and Hayrunisa's v2.2
    /// model: values, clips at the three speeds, the moment of the blow, hit, hearing, a narrow passage, a group with Runners,
    /// slopes, stairs and death on them. No value of the game is changed.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private IEnumerator ListenerV2Scenario()
        {
            report.Info("=== scenario listener-v2: model, clips and contract of Listener v2.2");
            ChapterCarryOver_Clear();
            yield return LoadScene("Awakening");
            FindNpcPrefabs(); // the hospital has no Runner of its own
            ChapterCarryOver_Clear();
            yield return LoadScene("SilentHospital");
            if (!bot.Bind()) { Abort("player present", "SilentHospital"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            npcs.Quiet = quietObservers = true;
            ListenerBrain it = FindObjectsByType<ListenerBrain>(FindObjectsSortMode.None).FirstOrDefault(l => !l.IsDead);
            if (!it) { report.Fail("a Listener in the chapter", "none"); yield break; }
            var shelf = new GameObject("Test shelf"); shelf.SetActive(false); DontDestroyOnLoad(shelf);
            GameObject spare = Instantiate(it.gameObject, shelf.transform); spare.name = "Listener_Copy";
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) if (npc != it) npc.gameObject.SetActive(false);
            report.Intervention(E2EEvidence.ApiProbe, "one Listener stays, the player is healed after every blow");

            var agent = it.GetComponent<NavMeshAgent>(); var driver = it.GetComponent<AgentAnimationDriver>();
            Animator model = it.Visual.GetComponentInChildren<Animator>(); var c = it.Config;
            CheckModel("listener v2.2", it.Visual, model);
            string[] clips = model.runtimeAnimatorController.animationClips.Where(k => k).Select(k => k.name).Distinct().OrderBy(n => n).ToArray();
            report.Check(model.runtimeAnimatorController.name == "AC_TLS_ListenerB" && clips.Length > 5 && clips.All(k => !k.StartsWith("Demo_")), "the Listener uses the v2.2 controller and none of the old clips", $"{model.runtimeAnimatorController.name}: {string.Join(", ", clips)}");
            var wanted = new[] { ("Speed", AnimatorControllerParameterType.Float), ("Attack", AnimatorControllerParameterType.Trigger), ("Hit", AnimatorControllerParameterType.Trigger), ("Dead", AnimatorControllerParameterType.Bool), ("IsListening", AnimatorControllerParameterType.Bool) };
            report.Check(wanted.All(w => model.parameters.Any(p => p.name == w.Item1 && p.type == w.Item2)) && driver.DrivesDeathPose && !model.applyRootMotion, "Animator parameters as agreed, root motion off, the clip shows the death", string.Join(", ", model.parameters.Select(p => $"{p.name} {p.type}")));
            report.Check(c.PatrolSpeed == 1.55f && c.InvestigateSpeed == 2.7f && c.ChaseSpeed == 5f && c.AttackRange == 1.8f && c.AttackDamage == 25 && c.AttackWindup == 0.6f && c.AttackCooldown == 1.6f, "speeds and attack as approved", $"{c.PatrolSpeed}/{c.InvestigateSpeed}/{c.ChaseSpeed} m/s, {c.AttackRange} m, {c.AttackDamage}, {c.AttackWindup} s, {c.AttackCooldown} s, health {it.GetComponent<Health>().Maximum}");
            report.Check(it.GetComponentsInChildren<Canvas>(true).Length == 0 && it.GetComponentsInChildren<Collider>(true).Length == 1, "no health bar, one collider", $"{it.GetComponentsInChildren<Canvas>(true).Length} canvases, {string.Join(", ", it.GetComponentsInChildren<Collider>(true).Select(k => $"{k.name} {k.GetType().Name} {k.bounds.size:F2}"))}");
            var shownParts = it.Visual.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            report.Check(shownParts.Length > 0 && shownParts.All(r => r is SkinnedMeshRenderer) && shownParts.SelectMany(r => r.sharedMaterials).All(m => m && m.shader && m.shader.isSupported && !m.shader.name.Contains("Error")), "only the real model is drawn, every material works", string.Join(", ", shownParts.Select(r => $"{r.name}: {string.Join("+", r.sharedMaterials.Select(m => m ? m.name : "null"))}")));

            // 1. the three speeds
            if (!LongestWay(out Vector3 from, out Vector3 to)) { report.Fail("a straight way for the Listener", "none"); yield break; }
            Put(from + Vector3.up * 0.05f + (from - to).normalized * 0.5f);
            model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach ((float speed, string name) in new[] { (c.PatrolSpeed, "patrol"), (c.InvestigateSpeed, "investigate"), (c.ChaseSpeed, "chase") })
            {
                it.enabled = false; agent.enabled = true;
                agent.Warp(from); agent.isStopped = false; agent.stoppingDistance = 0f; agent.speed = speed;
                it.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));
                agent.SetDestination(to);
                yield return WaitSeconds(0.7f);
                var toes = new List<float>();
                yield return TrackToes(model, speed > 4f ? 0.9f : 1.4f, toes); toes.Sort();
                string shown = string.Join("+", model.GetCurrentAnimatorClipInfo(0).Where(k => k.weight > 0.05f).OrderByDescending(k => k.weight).Select(k => $"{k.clip.name} {k.weight:F2}"));
                float planted = toes.Count > 0 ? toes[toes.Count / 2] : 99f;
                report.Check(Mathf.Abs(agent.velocity.magnitude - speed) < 0.4f && planted < Mathf.Max(0.45f, speed * 0.2f), $"listener at {speed:F2} m/s ({name}): moves at its speed, the feet hold the ground", $"{shown}, body {agent.velocity.magnitude:F2} m/s, toes {planted:F2} m/s in the middle, {toes.Count} contacts");
                yield return Side($"listener2-{name}", it.Visual, 80f);
            }
            it.enabled = true;

            // 2. two blows: wind-up, hand, damage, pause between them
            Put(to + Vector3.up * 0.05f); KeepAlive();
            agent.Warp(Vector3.MoveTowards(to, from, 4f));
            it.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));
            var starts = new List<float>(); float hurtAt = -1f, handAt = -1f, reach = float.NegativeInfinity, gapAt = 0f; int full = bot.Health.Current, lost = 0;
            void Struck() => starts.Add(Time.time);
            it.AttackStarted += Struck;
            Transform left = model.GetBoneTransform(HumanBodyBones.LeftHand), right = model.GetBoneTransform(HumanBodyBones.RightHand);
            for (float t = 0f; t < 14f && starts.Count < 2; t += Time.deltaTime)
            {
                if (starts.Count == 0 && t > 1f && it.State is NpcState.Patrol or NpcState.Listen) SoundBus.Publish(bot.Position, 20f, SoundKind.Gunshot, bot.Player.gameObject);
                yield return new WaitForEndOfFrame();
                if (starts.Count == 0) { full = bot.Health.Current; continue; }
                if (hurtAt < 0f && bot.Health.Current < full) { hurtAt = Time.time; lost = full - bot.Health.Current; gapAt = Vector3.ProjectOnPlane(it.transform.position - bot.Position, Vector3.up).magnitude; }
                if (Time.time - starts[0] > 1f) continue;
                float forward = Mathf.Max(Vector3.Dot(left.position - it.transform.position, it.transform.forward), Vector3.Dot(right.position - it.transform.position, it.transform.forward));
                if (forward > reach) { reach = forward; handAt = Time.time; }
            }
            it.AttackStarted -= Struck;
            report.Check(starts.Count == 2 && hurtAt > 0f && Mathf.Abs(hurtAt - starts[0] - 0.6f) < 0.06f && lost == 25, "the blow takes 25 after 0.60 s", starts.Count > 0 ? $"{hurtAt - starts[0]:F2} s, {lost}, distance {gapAt:F2} m" : "no blow");
            if (starts.Count > 0) report.Check(Mathf.Abs(handAt - hurtAt) < 0.15f, "the hand is farthest forward when the blow hurts", $"hand after {handAt - starts[0]:F2} s, {reach:F2} m in front");
            if (starts.Count > 1) report.Check(starts[1] - starts[0] >= 1.55f, "the pause between two blows holds", $"{starts[1] - starts[0]:F2} s");
            KeepAlive();

            // 3. hit on the way
            Put(to + Vector3.up * 0.05f); agent.Warp(from);
            for (int i = 0; i < 300 && agent.velocity.magnitude < 3f; i++) { if (i % 40 == 0) SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player.gameObject); yield return null; }
            float before = agent.velocity.magnitude; it.GetComponent<Health>().ApplyDamage(5); bool seen = false;
            for (int i = 0; i < 12; i++) { yield return null; seen |= Enumerable.Range(0, model.layerCount).Any(l => model.GetCurrentAnimatorClipInfo(l).Concat(model.GetNextAnimatorClipInfo(l)).Any(k => k.clip.name.Contains("Hit"))); }
            report.Check(seen && agent.velocity.magnitude > before - 1.5f, "a hit shows and does not stop the legs", $"{before:F1} -> {agent.velocity.magnitude:F1} m/s, hit clip {seen}");

            // 4. narrow passage
            if (NarrowWay(out Vector3 gap, out Vector3 along, out float width))
            {
                Vector3 start = Reach(gap, -along, 4f), end = Reach(gap, along, 4f); Put(end + Vector3.up * 0.05f); agent.Warp(start); int inside = 0, frames = 0; bool arrived = false;
                for (int i = 0; i < 500 && !arrived; i++)
                {
                    if (i % 40 == 0) SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player.gameObject);
                    yield return new WaitForEndOfFrame(); KeepAlive(); frames++; if (HandInWall(left) || HandInWall(right)) inside++;
                    arrived = Vector3.Distance(it.transform.position, bot.Position) < 2f;
                    if (i == 30) yield return Picture("listener2-narrow");
                }
                report.Check(arrived, "the Listener gets through the narrowest passage", $"free width {width + 2f * agent.radius:F2} m at {gap:F1}, {frames} frames, a hand in a wall on {inside}");
            }
            else report.Info("no narrow passage on this NavMesh, NOT RUN");

            // 5. three Listeners and a Runner together: nobody stands inside another, all reach the player
            it.gameObject.SetActive(false);
            var group = new List<NpcBrain>();
            NpcBrain runner = runnerPrefab;
            Put(to + Vector3.up * 0.05f);
            Vector3 way = (from - to).normalized, across = Vector3.Cross(Vector3.up, way);
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = to + way * (5f + i * 1.3f) + across * (i % 2 == 0 ? 0.5f : -0.5f);
                if (!NavMesh.SamplePosition(at, out NavMeshHit spot, 1.5f, NavMesh.AllAreas)) continue;
                GameObject one = Instantiate(i == 3 && runner ? runner.gameObject : spare, spot.position, Quaternion.LookRotation(-way)); one.name += " " + i; one.SetActive(true); group.Add(one.GetComponent<NpcBrain>());
            }
            float closest = 99f; var reached = new HashSet<NpcBrain>();
            for (float t = 0f; t < 9f; t += Time.deltaTime)
            {
                if (Mathf.FloorToInt(t) != Mathf.FloorToInt(t - Time.deltaTime)) SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player.gameObject);
                yield return null; KeepAlive();
                for (int i = 0; i < group.Count; i++)
                {
                    if (Vector3.Distance(group[i].transform.position, bot.Position) < 2.6f) reached.Add(group[i]);
                    for (int j = 0; j < i; j++) closest = Mathf.Min(closest, Vector3.Distance(group[i].transform.position, group[j].transform.position));
                }
                if (t > 4f && t - Time.deltaTime <= 4f) yield return Picture("listener2-group");
            }
            report.Check(group.Count >= 3 && reached.Count >= Mathf.Min(3, group.Count) && closest > 0.45f, "a group with a Runner reaches the player without standing in each other", $"{reached.Count} of {group.Count}, closest {closest:F2} m, Runner {(runner ? "yes" : "none loaded")}");
            foreach (NpcBrain npc in group) Destroy(npc.gameObject);

            // 6. slopes, stairs and death on them
            foreach (string chapter in new[] { "SilentHospital", "Awakening" }) yield return ListenerOnSlope(chapter, spare);
            if (sideCamera) Destroy(sideCamera.gameObject);
            Destroy(shelf);
            npcs.Quiet = quietObservers = false;
        }

        private static void ChapterCarryOver_Clear() => Game.ChapterCarryOver.Clear();

        private IEnumerator ListenerOnSlope(string chapter, GameObject spare)
        {
            ChapterCarryOver_Clear();
            yield return LoadScene(chapter);
            if (!bot.Bind()) { Abort("player present", chapter); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            if (!Slope(out Vector3 low, out Vector3 high, out float angle)) { report.Info($"{chapter}: no slope on the NavMesh, NOT RUN"); yield break; }
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            GameObject copy = Instantiate(spare, low, Quaternion.identity); copy.name = "Listener_Slope"; copy.SetActive(true);
            yield return WaitFrames(3);
            var it = copy.GetComponent<ListenerBrain>(); var agent = copy.GetComponent<NavMeshAgent>(); Animator model = it.Visual.GetComponentInChildren<Animator>();
            model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach ((Vector3 a, Vector3 b, string way) in new[] { (low, high, "up"), (high, low, "down") })
            {
                Put(b + Vector3.up * 0.05f); agent.Warp(a);
                float highest = float.NegativeInfinity, lowest = float.PositiveInfinity; bool arrived = false; int frames = 0;
                for (int i = 0; i < 500 && !arrived; i++)
                {
                    if (i % 40 == 0) SoundBus.Publish(bot.Position, 30f, SoundKind.Gunshot, bot.Player.gameObject);
                    yield return new WaitForEndOfFrame(); KeepAlive(); frames++;
                    float sole = LowestFoot(model) - FloorUnder(LowestFootAt(model)); if (frames > 5) { highest = Mathf.Max(highest, sole); lowest = Mathf.Min(lowest, sole); }
                    arrived = Vector3.Distance(it.transform.position, bot.Position) < 2.1f;
                    if (i == 35) yield return Side($"listener2-{chapter}-{way}", it.Visual, way == "up" ? 160f : 20f);
                }
                report.Check(arrived, $"{chapter}: the Listener follows {way} a slope of {angle:F0} degrees, {high.y - low.y:F1} m high", $"{frames} frames; the lower foot bone was {lowest:F2} to {highest:F2} m over the floor");
            }
            Destroy(copy);
            yield return DeathOnGround(chapter, "Listener", spare, low, high, angle);
        }

        // ================================================================ death on flat ground, on a slope and on stairs

        /// <summary>
        /// The body must lie on what is under it: every part of it is measured against the ground below that part, on the middle
        /// of the slope looking up, down and across, and on the flat foot of it.
        /// </summary>
        private IEnumerator DeathOnGround(string chapter, string kind, GameObject source, Vector3 low, Vector3 high, float angle)
        {
            Vector3 way = Vector3.ProjectOnPlane(high - low, Vector3.up).normalized, flat = Reach(low, -way, 2.2f);
            // off the player's way, so nothing but the ground is in the picture
            Put(Reach(high, way, 2f) + Vector3.up * 0.05f);
            float flatFall = 0f; // how fast the clip itself moves the hips, on the floor it was made for
            foreach ((string name, Vector3 at, float turn) in new[] { ("flat", flat, 0f), ("uphill", Vector3.Lerp(low, high, 0.5f), 0f), ("downhill", Vector3.Lerp(low, high, 0.5f), 180f), ("across", Vector3.Lerp(low, high, 0.5f), 90f) })
            {
                // A name of its own: the world remembers the dead by name.
                if (!NavMesh.SamplePosition(at, out NavMeshHit stand, 2f, NavMesh.AllAreas)) { report.Fail($"{chapter}: ground for {name}", at.ToString()); continue; }
                GameObject copy = Instantiate(source, stand.position, Quaternion.LookRotation(way) * Quaternion.Euler(0f, turn, 0f)); copy.name = $"{kind}_Dead_{chapter}_{name}"; copy.SetActive(true);
                var npc = copy.GetComponent<NpcBrain>(); npc.GetComponent<NavMeshAgent>().Warp(stand.position); Animator model = npc.Visual.GetComponentInChildren<Animator>(); model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                yield return WaitFrames(4);
                copy.transform.rotation = Quaternion.LookRotation(way) * Quaternion.Euler(0f, turn, 0f);
                Vector3 root = copy.transform.position; Transform hips = model.GetBoneTransform(HumanBodyBones.Hips); Vector3 last = hips.position; float fastest = 0f;
                npc.GetComponent<Health>().ApplyDamage(9999);
                for (float t = 0f; t < 3.4f; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); if (t > 0.05f) fastest = Mathf.Max(fastest, Vector3.Distance(hips.position, last) / Mathf.Max(Time.deltaTime, 0.001f)); last = hips.position; }
                float above = float.NegativeInfinity, below = float.PositiveInfinity; string worst = "";
                foreach (HumanBodyBones bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                {
                    Transform part = model.GetBoneTransform(bone); if (!part) continue;
                    float over = part.position.y - FloorUnder(part.position); if (over < below) { below = over; worst = bone.ToString(); } above = Mathf.Max(above, over);
                }
                yield return WaitFrames(20); bool rests = (hips.position - last).magnitude < 0.01f;
                if (name == "flat") flatFall = fastest;
                report.Check(below > -0.09f && above < 0.45f && fastest < flatFall * 1.5f + 0.5f && rests && copy.transform.position == root, $"{chapter}: dead {kind} {name}{(name == "flat" ? "" : $" on {angle:F0} degrees")} lies on the ground", $"bones {below:F2} ({worst}) to {above:F2} m over it, tilt {Vector3.Angle(model.transform.up, Vector3.up):F0}, hips at most {fastest:F1} m/s, at rest {rests}");
                npcs.CheckBodyLiesDown(npc);
                yield return Side($"dead-{kind}-{chapter}-{name}", npc.Visual, 90f);
                Destroy(copy);
            }
        }
    }
}
#endif
