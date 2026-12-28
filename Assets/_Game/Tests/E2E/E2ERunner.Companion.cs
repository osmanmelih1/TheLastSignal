#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Companion;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// COMPANION-PRODUCTION-INTEGRATION-01. The companion next to a player who walks, runs, crouches and stops all over each
    /// chapter ("companion-city", -hospital, -awakening, -roof), what she may never do to the player, doors, shots and
    /// enemies ("companion-contact"), and all doorways forward and back with restarts ("companion-world").
    /// The capsule is a stand-in: nothing here says anything about the look of the real model or its animations.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private const int CompanionFloor = 1 | (1 << 8) | (1 << 9);

        /// <summary>Looks at the companion on every frame while it runs. It changes nothing.</summary>
        private sealed class CompanionLog
        {
            /// <summary>
            /// Does the middle of the picture lie on her? A capsule from the feet to the real head, as wide as her body with the backpack.
            /// The bounds of a skinned mesh are no measure: Unity keeps them wide enough for every clip.
            /// </summary>
            private static bool OnBody(CompanionController her, Transform lens, out float depth)
            {
                Animator model = her.GetComponentInChildren<Animator>(); Vector3 feet = her.transform.Find("Visual").position;
                float top = model && model.isHuman ? model.GetBoneTransform(HumanBodyBones.Head).position.y - feet.y + 0.18f : 1.6f; depth = 0f;
                for (float h = 0.1f; h <= top; h += 0.1f)
                {
                    Vector3 to = feet + Vector3.up * h - lens.position; float along = Vector3.Dot(to, lens.forward);
                    if (along > 0f && (to - lens.forward * along).magnitude < 0.3f) { depth = along - 0.3f; return true; }
                }
                return false;
            }

            public int Frames, Close, InWall, OffFloor, InPicture, Seats, SeatsSeen, Together;
            public string WallOf = "";
            public readonly List<string> Middle = new();
            private bool inMiddle;
            private float middleFrom;
            public float Farthest, Nearest = 99f, Lost, LongestLost, Recovery, LongestRecovery, Fastest, FastestCrouched;
            public Vector3 LostAt, WallAt, FloorAt, RecoveryAt;
            public readonly Dictionary<CompanionState, int> States = new();
            public readonly List<string> Notes = new(), Why = new();
            public bool Stop;
            private Vector3 last, explainedAt = Vector3.one * 999f; private bool had; private float crouchedFor;

            public IEnumerator Run(E2EPlayerBot bot)
            {
                while (!Stop) { yield return null; See(bot); }
            }

            private void See(E2EPlayerBot bot)
            {
                CompanionController her = CompanionController.Instance;
                if (!her || !her.IsPlaced || !bot.Player || Time.deltaTime <= 0f || her.State is CompanionState.Transition or CompanionState.Cinematic) { had = false; return; }
                Frames++;
                States[her.State] = States.GetValueOrDefault(her.State) + 1;
                Vector3 at = her.transform.position, apart = at - bot.Position;
                float gap = apart.magnitude;
                Farthest = Mathf.Max(Farthest, gap);
                Nearest = Mathf.Min(Nearest, gap);
                if (gap < 0.6f) Close++;
                if (gap < 5f) Together++;
                Lost = gap > 8f ? Lost + Time.deltaTime : 0f;
                if (Lost > LongestLost) { LongestLost = Lost; LostAt = at; }
                Recovery = her.State == CompanionState.Recovery ? Recovery + Time.deltaTime : 0f;
                if (Recovery > LongestRecovery) { LongestRecovery = Recovery; RecoveryAt = at; }
                if (Recovery > 0.5f && Vector3.Distance(at, explainedAt) > 0.5f && Why.Count < 12) { explainedAt = at; Why.Add(Explain(her, bot)); }
                if (Physics.CheckCapsule(at + Vector3.up * 0.7f, at + Vector3.up * 1.4f, 0.18f, CompanionFloor, QueryTriggerInteraction.Ignore)) { InWall++; WallAt = at; WallOf = string.Join("+", Physics.OverlapCapsule(at + Vector3.up * 0.7f, at + Vector3.up * 1.4f, 0.18f, CompanionFloor, QueryTriggerInteraction.Ignore).Select(c => PathOf(c.transform))); }
                Vector3 feet = her.transform.Find("Visual").position; // what the player sees
                if (!Physics.Raycast(feet + Vector3.up * 0.8f, Vector3.down, out RaycastHit floor, 2f, CompanionFloor, QueryTriggerInteraction.Ignore) || Mathf.Abs(feet.y - floor.point.y) > 0.3f) { OffFloor++; FloorAt = at; }
                Camera lens = Camera.main;
                Renderer shown = her.GetComponentInChildren<Renderer>();
                if (lens && shown && !shown.forceRenderingOff && OnBody(her, lens.transform, out float depth) &&
                    depth < Vector3.Distance(lens.transform.position, bot.Position))
                {
                    InPicture++;
                    if (!inMiddle) { Middle.Add(""); middleFrom = Time.time; }
                    inMiddle = true;
                    Middle[^1] = $"{Time.time - middleFrom + Time.deltaTime:F1} s to t={Time.time:F1}, {her.State}, {Vector3.Distance(at, bot.Position):F1} m from the player at {bot.Position:F1}, player {bot.Motor.PlanarSpeed:F1} m/s{(bot.Camera.IsAiming ? " aiming" : "")}{(bot.Motor.IsCrouching ? " crouching" : "")}{(bot.Motor.IsGrounded ? "" : " in the air")}, {depth:F1} m before the lens";
                }
                else
                    inMiddle = false;
                if (had)
                {
                    float step = Vector3.Distance(at, last), speed = Vector3.ProjectOnPlane(at - last, Vector3.up).magnitude / Time.deltaTime;
                    if (step > 0.5f)
                    {
                        Seats++;
                        if (lens && (Seen(lens, last) || Seen(lens, at))) SeatsSeen++;
                        Notes.Add($"re-seated {last:F1} -> {at:F1}, player {bot.Position:F1}");
                    }
                    else { Fastest = Mathf.Max(Fastest, speed); if (crouchedFor > 0.1f) FastestCrouched = Mathf.Max(FastestCrouched, speed); }
                }
                last = at; had = true;
                crouchedFor = her.IsCrouching ? crouchedFor + Time.deltaTime : 0f;
            }

            /// <summary>Asks her own checks why the next step is refused.</summary>
            private static string Explain(CompanionController her, E2EPlayerBot bot)
            {
                object travel = Get(her, "travel"); var nav = (CompanionNavigation)Get(travel, "nav");
                Vector3 at = her.transform.position; var path = new NavMeshPath();
                string text = $"{at:F2}, player {bot.Position:F2}{(bot.Motor.IsGrounded ? "" : " in the air")}{(bot.Motor.IsCrouching ? " crouching" : "")}, retries {((CompanionPolicy)Get(travel, "Policy")).Retries}, moving {nav.Moving}, she is {Vector3.SignedAngle((Vector3)Get(travel, "facing"), at - bot.Position, Vector3.up):F0} deg from the heading: ";
                if (!nav.Sample(bot.Position, 0.85f, out Vector3 anchor)) return text + "player not on the NavMesh";
                var own = (Vector3[])Get(nav, "corners"); int index = (int)Get(nav, "index"), count = (int)Get(nav, "count");
                text += $"speed {(float)Get(travel, "speed"):F3}, own way {index}/{count}: " + string.Join(" ", own.Take(count).Select(c => c.ToString("F3")));
                if (index < count)
                {
                    Vector3 to = own[index] - at; float flat = new Vector2(to.x, to.z).magnitude, reach = Mathf.Min(flat, 0.03f);
                    Vector3 small = flat > 0.0001f ? at + to * (reach / flat) : own[index]; bool there = nav.Sample(small, 0.28f, out Vector3 on);
                    text += $"; own step from {at:F4} to {small:F4} sampled {there} at {on:F4}, straight {nav.Straight(at, on)}, clear {nav.Clear(on)}, here clear {nav.Clear(at)}, floor {nav.OnFloor(on, her.gameObject.scene)}; ";
                }
                bool found = NavMesh.CalculatePath(at, anchor, NavMesh.AllAreas, path);
                text += $"path {(found ? path.status.ToString() : "none")} {path.corners.Length} corners, straight {nav.Straight(at, anchor)}, on mesh {nav.Sample(at, 0.35f, out Vector3 onMesh)} by {Vector3.Distance(at, onMesh):F2}";
                if (path.corners.Length > 1)
                {
                    Vector3 step = Vector3.MoveTowards(at, path.corners[1], 0.14f); bool sampled = nav.Sample(step, 0.28f, out Vector3 floor);
                    text += $"; next corner {path.corners[1]:F2}, step sampled {sampled} to {floor:F2}, straight {nav.Straight(at, floor)}, clear {nav.Clear(floor)}, floor {nav.OnFloor(floor, her.gameObject.scene)}";
                    text += " touching " + string.Join(",", Physics.OverlapCapsule(floor + Vector3.up * 0.68f, floor + Vector3.up * 1.42f, 0.22f, CompanionFloor, QueryTriggerInteraction.Ignore).Select(c => $"{PathOf(c.transform)}[{c.GetType().Name} {LayerMask.LayerToName(c.gameObject.layer)} {c.bounds.size:F2}]"));
                    text += " under " + (Physics.Raycast(floor + Vector3.up * 0.48f, Vector3.down, out RaycastHit under, 1f, CompanionFloor, QueryTriggerInteraction.Ignore) ? $"{under.collider.name} of {under.collider.gameObject.scene.name} normal {under.normal.y:F2}" : "nothing");
                }
                return text;
            }

            private static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;

            private static bool Seen(Camera lens, Vector3 feet)
            {
                Vector3 view = lens.WorldToViewportPoint(feet + Vector3.up);
                return view.z > 0f && view.x > 0f && view.x < 1f && view.y > 0f && view.y < 1f &&
                       !Physics.Linecast(lens.transform.position, feet + Vector3.up, CompanionFloor, QueryTriggerInteraction.Ignore);
            }

            public string Text => $"{Frames} frames, gap {Nearest:F2} to {Farthest:F1} m, within 5 m {100f * Together / Mathf.Max(1, Frames):F0} %, " +
                $"longest over 8 m {LongestLost:F1} s at {LostAt:F1}, longest recovery {LongestRecovery:F1} s at {RecoveryAt:F1}, re-seated {Seats} (in view {SeatsSeen}), states " +
                string.Join(" ", States.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {100f * s.Value / Mathf.Max(1, Frames):F0}%"));
        }

        private static CompanionController Her => CompanionController.Instance;
        private float HerGap => Her ? Vector3.Distance(Her.transform.position, bot.Position) : 99f;

        private IEnumerator CompanionStart(string chapter)
        {
            ChapterCarryOver.Clear();
            yield return LoadScene(chapter);
            if (!bot.Bind()) { Abort("player present", chapter); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            yield return WaitSeconds(1f);
            CheckHerBody(chapter);
        }

        private void CheckHerBody(string chapter)
        {
            int count = FindObjectsByType<CompanionController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            report.Check(count == 1 && Her && Her.IsPlaced && Her.gameObject.scene.name == ChapterStreamer.Current && HerGap < 7f, $"{chapter}: one companion stands beside the player",
                Her ? $"{count}, placed {Her.IsPlaced}, scene {Her.gameObject.scene.name}, {HerGap:F1} m" : "none");
            if (!Her) return;
            int solid = Her.GetComponentsInChildren<Collider>(true).Length + Her.GetComponentsInChildren<Rigidbody>(true).Length + Her.GetComponentsInChildren<NavMeshObstacle>(true).Length + Her.GetComponentsInChildren<NavMeshAgent>(true).Length;
            report.Check(solid == 0 && !Her.GetComponentsInChildren<Transform>(true).Any(t => t.CompareTag("Player")), $"{chapter}: nothing on her that could block, push or be taken for the player", $"{solid} solid parts");
        }

        private void JudgeHer(string where, CompanionLog log, float mayBeLost = 6f)
        {
            report.Check(log.Frames > 0 && log.LongestLost <= mayBeLost, $"{where}: she keeps up", log.Text, E2EEvidence.InputBypass);
            report.Check(log.InWall <= log.Frames / 200 && log.OffFloor <= log.Frames / 200, $"{where}: she stays out of walls and on the floor",
                $"in a wall {log.InWall} at {log.WallAt:F1} {log.WallOf}, no floor {log.OffFloor} at {log.FloorAt:F1} of {log.Frames} frames");
            report.Check(log.SeatsSeen == 0, $"{where}: never moved to another place in view", $"{log.Seats} times out of view{(log.Notes.Count > 0 ? ": " + string.Join("; ", log.Notes.Take(6)) : "")}");
            report.Check(log.FastestCrouched < 2.3f, $"{where}: crouching she is not faster than a crouching player", $"{log.FastestCrouched:F1} m/s, otherwise {log.Fastest:F1} m/s");
            foreach (string why in log.Why) report.Info($"{where}: held up {why}");
            foreach (string when in log.Middle.Take(12)) report.Info($"{where}: in the middle {when}");
            report.Check(log.InPicture <= log.Frames / 50, $"{where}: she does not stand in the middle of the picture", $"{log.InPicture} of {log.Frames} frames");
        }

        // ================================================================ a tour through one chapter

        private IEnumerator CompanionTour(string chapter)
        {
            report.Info($"=== scenario companion tour: {chapter}");
            yield return CompanionStart(chapter);
            if (aborted || !Her) yield break;
            int noises = 0;
            void Heard(SoundEvent sound) { if (sound.Source && Her && sound.Source.transform.root == Her.transform) noises++; }
            SoundBus.Published += Heard;
            npcs.RemoveEnemies("the tour is about the way, contact with enemies is another scenario");
            foreach (EnemyWaveSpawner wave in FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None)) wave.enabled = false;
            if (chapter == "ForgottenCity") CompleteUntilExit(chapter);
            else if (chapter != "LastSignal")
            {
                if (chapter == "Awakening") yield return GeneratorByHand(); // its panel would hold the player
                CompleteWithDevices(chapter);
            }
            yield return WaitSeconds(2f); // doors swing open
            npcs.RemoveEnemies("a wave of a machine");

            // places a player goes to, spread over the chapter: things to take, machines, doors, stores
            var wanted = new List<Vector3>();
            wanted.AddRange(FindObjectsByType<Pickup>(FindObjectsSortMode.None).Select(p => p.transform.position));
            wanted.AddRange(FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None).Select(p => p.transform.position));
            wanted.AddRange(FindObjectsByType<Door>(FindObjectsSortMode.None).Select(p => p.transform.position));
            wanted.AddRange(FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None).Select(p => p.InteractPosition));
            wanted.AddRange(FindObjectsByType<SignalTerminal>(FindObjectsSortMode.None).Select(p => p.transform.position));
            if (SlopeForPlayer(out Vector3 low, out Vector3 high, out float angle)) { wanted.Add(low); wanted.Add(high); }
            var reach = new List<Vector3>();
            foreach (Vector3 place in wanted)
                if (bot.TryReachablePoint(place, 3f, out Vector3 point, out _) && Mathf.Abs(point.y - place.y) < 2.2f && (chapter != "LastSignal" || point.y > 11.9f)) reach.Add(point); // the stairs of the roof are behind the closed door
            var stops = new List<Vector3> { bot.Position };
            while (stops.Count < 15 && reach.Count > 0)
            {
                Vector3 next = reach.OrderByDescending(p => stops.Min(s => Vector3.Distance(s, p))).First();
                if (stops.Min(s => Vector3.Distance(s, next)) < 3f) break;
                stops.Add(next); reach.Remove(next);
            }
            stops.RemoveAt(0);
            report.Check(stops.Count >= 4, $"{chapter}: places for the tour", $"{stops.Count} of {wanted.Count}; heights {stops.Min(s => s.y):F1} to {stops.Max(s => s.y):F1}; slope {angle:F0} deg");

            var way = new E2EResult();
            var total = new CompanionLog();
            StartCoroutine(total.Run(bot));
            int arrived = 0, joined = 0, leg = 0, stuckBefore = bot.StuckEvents;
            float slowest = 0f; var late = new List<string>();
            while (stops.Count > 0)
            {
                Vector3 goal = stops.OrderBy(s => Vector3.Distance(s, bot.Position)).First();
                stops.Remove(goal);
                bool run = leg % 3 == 1, crouch = leg % 4 == 2; leg++;
                if (crouch && Vector3.Distance(goal, bot.Position) < 25f) yield return input.Tap(Key.C);
                yield return bot.MoveTo(goal, 1f, 90f, run && !bot.Motor.IsCrouching, way);
                if (way.Ok) arrived++; else report.Info($"tour: {way.Reason}");
                bool low2 = bot.Motor.IsCrouching;
                float t = 0f;
                for (; t < 8f && !(HerGap < 4.2f && Her.State is CompanionState.Idle or CompanionState.Hide); t += Time.deltaTime) yield return null;
                slowest = Mathf.Max(slowest, t);
                bool same = Her.IsCrouching == low2;
                if (HerGap < 4.2f && t < 8f && same) joined++; else late.Add($"{goal:F1}: {HerGap:F1} m, {Her.State}, at {Her.transform.position:F1}");
                if (leg is 2 or 5 or 8) yield return Picture($"companion-{chapter}-{leg}");
                if (low2) { yield return input.Tap(Key.C); yield return WaitSeconds(0.2f); }
            }
            total.Stop = true;
            report.Check(arrived == leg, $"{chapter}: the player reaches every place of the tour", $"{arrived}/{leg}, held up {bot.StuckEvents - stuckBefore} times", E2EEvidence.InputBypass);
            report.Check(joined == leg, $"{chapter}: she comes to rest beside the player at every place", $"{joined}/{leg}, slowest {slowest:F1} s{(late.Count > 0 ? "; " + string.Join("; ", late) : "")}");
            JudgeHer(chapter, total);

            // the slope or stairs of the chapter, up and down
            if (angle > 0f && chapter != "LastSignal")
            {
                var stairs = new CompanionLog(); StartCoroutine(stairs.Run(bot));
                yield return bot.MoveTo(low, 0.8f, 60f, false, way);
                yield return bot.MoveTo(high, 0.8f, 20f, false, way); bool up = way.Ok; yield return WaitSeconds(2.5f); float gapUp = HerGap;
                if (!up) report.Info($"the player stops at {bot.Position:F2} on the way to {high:F2}; around: " + string.Join(", ", Physics.OverlapSphere(Vector3.Lerp(bot.Position, high, 0.5f) + Vector3.up * 0.9f, 0.8f, ~0, QueryTriggerInteraction.Ignore).Select(c => $"{PathOf(c)} {c.bounds.size:F1}")));
                yield return bot.MoveTo(low, 0.8f, 20f, true, way); bool down = way.Ok; yield return WaitSeconds(2.5f);
                stairs.Stop = true;
                foreach (string why in stairs.Why) report.Info($"stairs: held up {why}");
                report.Check(up && down && gapUp < 4.5f && HerGap < 4.5f, $"{chapter}: she follows up and down {high.y - low.y:F1} m of stairs or ramp", $"up {gapUp:F1} m, down {HerGap:F1} m; {stairs.Text}");
            }
            else report.Info($"{chapter}: no stairs or ramp the player can reach, NOT RUN");

            // taken away to a place without a way: she has to come back by herself, out of view
            Vector3 far = NavTriangles().Select(t => t.centre).OrderByDescending(c => Vector3.Distance(c, bot.Position)).First();
            report.Intervention(E2EEvidence.ApiProbe, $"companion put to {far:F1}, {Vector3.Distance(far, bot.Position):F0} m away, 0.4 m inside the ground");
            var back = new CompanionLog(); StartCoroutine(back.Run(bot));
            Her.transform.position = far + Vector3.down * 1.2f;
            float waited = 0f;
            for (; waited < 45f && HerGap > 5f; waited += Time.deltaTime) yield return null;
            back.Stop = true;
            foreach (string why in back.Why) report.Info($"back: held up {why}");
            report.Check(HerGap <= 5f && back.SeatsSeen <= 1, $"{chapter}: lost without a way she finds back", $"{HerGap:F1} m after {waited:F1} s; {back.Text}", E2EEvidence.ApiProbe);

            // sneaking and waiting
            yield return input.Tap(Key.C);
            yield return WaitSeconds(0.6f);
            report.Check(Her.IsCrouching && bot.Motor.IsCrouching && noises == 0, $"{chapter}: she crouches with the player and makes no noise an enemy could hear", $"noises {noises}");
            yield return Picture($"companion-{chapter}-crouch");
            yield return input.Tap(Key.C);
            SoundBus.Published -= Heard;

            // restart
            int loads = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 900 && sceneLoads == loads; i++) yield return null;
            yield return WaitFrames(5);
            if (!bot.Bind()) { Abort("player after restart", chapter); yield break; }
            yield return WaitReal(ScreenFader_Clear, 8f);
            yield return WaitSeconds(1f);
            CheckHerBody(chapter + " after a restart");
        }

        /// <summary>The longest stairs or ramp with a complete way for the player from here to both ends.</summary>
        private bool SlopeForPlayer(out Vector3 low, out Vector3 high, out float angle)
        {
            low = high = default; angle = 0f; float best = 1.2f;
            foreach (var t in NavTriangles().Where(t => t.normal.y < 0.97f && t.area > 0.5f).OrderByDescending(t => t.area).Take(60))
            {
                Vector3 up = Vector3.ProjectOnPlane(-new Vector3(t.normal.x, 0f, t.normal.z), Vector3.up).normalized;
                Vector3 a = Reach(t.centre, -up, 6f), b = Reach(t.centre, up, 6f);
                if (b.y - a.y <= best || !Walkable(a) || !Walkable(b)) continue;
                best = b.y - a.y; low = a; high = b; angle = Vector3.Angle(t.normal, Vector3.up);
            }
            return angle > 0f;
        }

        // On the mesh is not enough: some ends lie behind a wall that only the neighbouring chapter opens.
        private bool Walkable(Vector3 at)
        {
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(bot.Position, out NavMeshHit from, 2f, NavMesh.AllAreas) || !NavMesh.CalculatePath(from.position, at, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            for (int i = 1; i < path.corners.Length; i++)
                if (Physics.SphereCast(path.corners[i - 1] + Vector3.up * 1.1f, 0.2f, path.corners[i] - path.corners[i - 1], out _, Vector3.Distance(path.corners[i], path.corners[i - 1]), CompanionFloor, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        private IEnumerator GeneratorByHand()
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var generator = FindFirstObjectByType<ObjectiveSwitch>();
            while (objectives.Current is { } step && step.Id != generator.EventId)
                if (step.Kind == Config.ObjectiveSequence.Kind.CollectItem) bot.Inventory.TryAddQuestItem(step.Id);
                else objectives.Report(step.Id);
            yield return StartGenerator(generator);
        }

        // ================================================================ player, shots, doors and enemies

        private IEnumerator CompanionContact()
        {
            report.Info("=== scenario companion-contact: she never gets in the way of anybody");
            yield return CompanionStart("LastSignal");
            if (aborted || !Her) yield break;
            npcs.Quiet = quietObservers = true;
            FindNpcPrefabs();

            // ---------- walking and shooting through her
            Vector3 lane = StripWest;
            foreach (bool sprint in new[] { false, true })
            {
                Put(lane, 90f);
                bot.Camera.SetLook(90f, 2f);
                yield return WaitSeconds(0.3f);
                Her.WaitAt();
                Her.transform.position = lane + Vector3.right * 4f;
                bot.Motor.ScriptedMove = Vector2.up; bot.Motor.ScriptedSprint = sprint;
                float least = 99f, through = 99f, side = 0f;
                for (float t = 0f; t < 2f; t += Time.deltaTime)
                {
                    yield return null;
                    if (t > 0.6f) least = Mathf.Min(least, bot.Motor.PlanarSpeed);
                    through = Mathf.Min(through, HerGap); side = Mathf.Max(side, Mathf.Abs(bot.Position.z - lane.z));
                }
                bot.Stop();
                float full = sprint ? bot.Motor.SprintSpeed : bot.Motor.WalkSpeed;
                report.Check(through < 0.4f && least > full - 0.1f && side < 0.05f, $"{(sprint ? "sprinting" : "walking")} straight through her costs the player nothing", $"{through:F2} m apart, slowest {least:F2} of {full:F1} m/s, pushed aside {side:F2} m", E2EEvidence.InputBypass);
                Her.ResumeFollow();
                yield return WaitSeconds(0.5f);
            }
            Refill();
            Put(lane, 90f); bot.Camera.SetLook(90f, 0f);
            yield return WaitSeconds(0.3f);
            NpcBrain mark = Place(runnerPrefab, lane + Vector3.right * 9f, 270f); mark.enabled = false; mark.GetComponent<NavMeshAgent>().enabled = false;
            Her.WaitAt(); Her.transform.position = lane + Vector3.right * 4f;
            yield return WaitFrames(3);
            Health hurt = mark.GetComponent<Health>(); int before = hurt.Current;
            bot.AimAt(mark.transform.position + Vector3.up * 1.1f);
            yield return WaitFrames(3);
            bot.Weapon.TryFire();
            report.Check(hurt.Current < before, "a shot passes her and hits the enemy behind", $"{before} -> {hurt.Current}", E2EEvidence.ApiProbe);
            Her.ResumeFollow();
            yield return ClearPlaced();

            // ---------- stepping back into her: she gives way
            Put(OpenRoof, 0f); bot.Camera.SetLook(0f, 4f);
            yield return WaitSeconds(3f);
            float least2 = 99f, slow = 99f; int hidden = 0, frames = 0;
            bot.Motor.ScriptedMove = Vector2.down;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) { yield return null; frames++; least2 = Mathf.Min(least2, HerGap); if (t > 0.5f) slow = Mathf.Min(slow, bot.Motor.PlanarSpeed); if (Her.GetComponentInChildren<Renderer>().forceRenderingOff) hidden++; }
            bot.Stop();
            yield return WaitSeconds(2f);
            report.Check(slow > bot.Motor.WalkSpeed - 0.1f && HerGap is > 1f and < 4.5f, "walking backwards into her: the player is not held up and she makes room", $"closest {least2:F2} m, then {HerGap:F1} m; not drawn on {hidden} of {frames} frames", E2EEvidence.InputBypass);

            // ---------- the way of an enemy is the same with and without her in it
            float[] times = new float[2]; float[] routes = new float[2];
            for (int with = 0; with < 2; with++)
            {
                Put(StripWest, 90f); bot.Camera.SetLook(90f, 4f);
                yield return WaitSeconds(0.3f);
                Her.WaitAt(); Her.transform.position = with == 1 ? StripWest + Vector3.right * 6f : OpenRoof + Vector3.forward * 8f;
                NpcBrain hunter = Place(runnerPrefab, StripWest + Vector3.right * 14f, 270f);
                Vector3 last = hunter.transform.position; float t = 0f;
                for (; t < 8f && Vector3.Distance(hunter.transform.position, bot.Position) > 2f; t += Time.deltaTime) { KeepAlive(); yield return null; routes[with] += Vector3.Distance(last, hunter.transform.position); last = hunter.transform.position; }
                times[with] = t;
                report.Check(hunter.Target == bot.Health, $"the enemy hunts the player {(with == 1 ? "past her" : "without her")}", $"{hunter.State}, {t:F2} s, {routes[with]:F1} m");
                yield return ClearPlaced();
                Her.ResumeFollow();
            }
            report.Check(Mathf.Abs(times[0] - times[1]) < 0.35f && Mathf.Abs(routes[0] - routes[1]) < 0.8f, "she is no obstacle for an enemy", $"{times[0]:F2} / {times[1]:F2} s, {routes[0]:F1} / {routes[1]:F1} m");

            // ---------- an enemy that sees only her notices nothing
            Put(BehindRelay, 90f);
            yield return WaitSeconds(0.3f);
            Her.WaitAt(); Her.transform.position = StripWest + Vector3.right * 6f;
            NpcBrain watcher = Place(runnerPrefab, StripWest + Vector3.right * 12f, 270f);
            bool noticed = false;
            for (float t = 0f; t < 4f; t += Time.deltaTime) { yield return null; noticed |= watcher.State is NpcState.Chase or NpcState.Investigate or NpcState.Search or NpcState.Attack; }
            report.Check(!noticed, "an enemy that looks at her does not find the player", $"{watcher.State}, sees target {watcher.CanSeeTarget}", E2EEvidence.ApiProbe);
            yield return ClearPlaced();
            Her.ResumeFollow();

            // ---------- a real wave with her beside the player
            Put(OpenRoof, 0f);
            yield return WaitSeconds(1f);
            var log = new CompanionLog(); StartCoroutine(log.Run(bot));
            for (int i = 0; i < 4; i++) Place(i % 2 == 0 ? runnerPrefab : listenerPrefab, OpenRoof + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 9f, i * 90f + 180f);
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                KeepAlive();
                float a = t * 0.7f; bot.Camera.SetLook(a * Mathf.Rad2Deg, 4f);
                bot.Motor.ScriptedMove = Vector2.up;
                yield return null;
            }
            bot.Stop();
            log.Stop = true;
            foreach (string why in log.Why) report.Info($"fight: held up {why}");
            report.Check(log.LongestLost < 3f && placed.Count(n => n && !n.IsDead) == 4 && placed.Where(n => n).All(n => n.Target == bot.Health), "four enemies around her go for the player alone", log.Text);
            yield return Picture("companion-fight");
            yield return ClearPlaced();

            // ---------- pause and death
            var session = FindFirstObjectByType<GameSession>();
            session.Pause();
            Vector3 stood = Her.transform.position;
            yield return WaitFrames(10);
            bool still = Her.transform.position == stood;
            session.Resume();
            yield return WaitFrames(5);
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(20);
            report.Check(still && session.State == GameState.Lost, "pause holds her, and the end of the game is still only the player's death", $"{session.State}");
            npcs.Quiet = quietObservers = false;
        }

        // ================================================================ all doorways, forward, back and after a restart

        private IEnumerator CompanionWorld()
        {
            report.Info("=== scenario companion-world: through every doorway and back, with restarts");
            yield return CompanionStart("ForgottenCity");
            if (aborted || !Her) yield break;
            Shield();
            var log = new CompanionLog(); StartCoroutine(log.Run(bot));
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening" })
            {
                npcs.RemoveEnemies("this scenario is about the doorways");
                foreach (EnemyWaveSpawner wave in FindObjectsByType<EnemyWaveSpawner>(FindObjectsSortMode.None)) wave.enabled = false; // no enemies here
                if (chapter == "Awakening") yield return GeneratorByHand(); // its panel would hold the player
                if (chapter == "ForgottenCity") CompleteUntilExit(chapter); else CompleteWithDevices(chapter);
                npcs.RemoveEnemies("a wave of a machine");
                yield return FirstWalk(chapter, chapter == "ForgottenCity" ? 9f : chapter == "SilentHospital" ? 6.5f : 5.9f);
                yield return SheArrives($"{chapter} -> on");
                npcs.RemoveEnemies("this scenario is about the doorways");
                yield return WalkKnownDoor(false);
                yield return SheArrives("and back");
                yield return WalkKnownDoor(true);
                yield return SheArrives("and on again");
                if (aborted) yield break;
            }
            log.Stop = true;
            JudgeHer("doorways", log);

            // restart in the last chapter, then back through the door to a chapter that has to be loaded again
            int loads = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 900 && sceneLoads == loads; i++) yield return null;
            yield return WaitFrames(5);
            bool bound = bot.Bind();
            Unshield(); if (bound) Shield();
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitReal(ScreenFader_Clear, 10f);
            yield return WaitSeconds(1f);
            CheckHerBody("LastSignal after a restart");
            yield return StandAtDoor(false, 6.2f);
            yield return WalkKnownDoor(false);
            yield return SheArrives("back after a restart");
            yield return WalkKnownDoor(true);
            yield return SheArrives("and on to the roof");
            Unshield();

            // the menu ends her
            yield return PauseToMainMenu();
            report.Check(!Her && FindObjectsByType<CompanionController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0, "nobody is left behind in the main menu");
        }

        private IEnumerator SheArrives(string label)
        {
            float t = 0f;
            for (; t < 8f && !(Her && Her.IsPlaced && Her.gameObject.scene.name == ChapterStreamer.Current && HerGap < 7f && Her.State != CompanionState.Transition); t += Time.deltaTime) yield return null;
            CheckHerBody($"{label}, {ChapterStreamer.Current}");
            report.Check(t < 4f, $"{label}: she is there soon after the door has closed", $"{t:F1} s");
        }
    }
}
#endif
