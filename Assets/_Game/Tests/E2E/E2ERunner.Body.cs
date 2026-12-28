#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Companion;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Bodies against bodies and walls, from the hands-on test of 26 December: the player who lands on a Listener's head
    /// must come down and walk on wherever that Listener stands, and Morgan must not walk through things.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private const int Solid = 1 | (1 << 8) | (1 << 9);

        // ---------- heads ----------

        /// <summary>The player falls onto a held enemy in the open, at walls, in corners, in doorways and beside a second enemy.</summary>
        private IEnumerator HeadsScenario()
        {
            foreach (string chapter in new[] { "SilentHospital", "ForgottenCity" })
            {
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = false;
                yield return WaitForTitle();
                NpcBrain[] all = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Where(n => !n.IsDead).OrderBy(n => Vector3.Distance(n.transform.position, bot.Position)).ToArray();
                if (all.Length < 2) { report.Fail(chapter + ": enemies to land on", all.Length.ToString()); continue; }
                NpcBrain npc = all[0], second = all[1];
                npcs.HoldEnemies("the player falls onto them where the test puts them");
                foreach (NpcBrain other in all) other.enabled = false; // they are furniture here
                Vector3 home = npc.transform.position, away = second.transform.position;
                float tall = npc.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled).Max(c => c.bounds.max.y) - home.y;
                report.Info($"{chapter}: {npc.name} is {tall:F2} m high, the player {bot.Motor.BodyBounds.size.y:F2} m; a jump lifts the feet 1.2 m, so this needs a fall from a higher place");

                int tried = 0, locked = 0, cramped = 0, longWay = 0;
                float worst = 0f;
                var rng = new System.Random(26);
                Vector3 man = bot.Motor.BodyBounds.size;
                bool Fits(Vector3 at)
                {
                    Vector3 over = at + Vector3.up * (tall + 0.25f);
                    return !Physics.CheckCapsule(over + Vector3.up * (man.x * 0.5f + 0.02f), over + Vector3.up * (man.y - man.x * 0.5f), man.x * 0.5f + 0.15f, Solid, QueryTriggerInteraction.Ignore);
                }
                // The mesh also lies on a truck bed or a roof that no enemy can walk to. Nobody can be landed on there.
                // Closed doors do not count, they open during the game.
                foreach (NavMeshObstacle door in FindObjectsByType<NavMeshObstacle>(FindObjectsSortMode.None)) door.enabled = false;
                yield return WaitSeconds(0.5f);
                int islands = 0, traps = 0;
                var way = new NavMeshPath();
                bool Walkable(Vector3 at)
                {
                    if (NavMesh.CalculatePath(home, at, NavMesh.AllAreas, way) && way.status == NavMeshPathStatus.PathComplete) return true;
                    if (islands++ < 3) report.Info($"{chapter}: no enemy can walk to {at:F1}, left out");
                    return false;
                }
                foreach ((Vector3 at, string kind) in Stands(home, 14, rng, p => Fits(p) && Walkable(p)))
                {
                    foreach (bool pair in new[] { false, true })
                    {
                        if (pair && kind != "wall") continue;
                        Put(npc, at);
                        Vector3 next = away;
                        if (pair)
                        {
                            // The second one can only stand where an enemy can walk: beside the first, not inside the wall.
                            bool room = false;
                            for (int i = 0, turn = rng.Next(360); i < 8 && !room; i++)
                            {
                                next = at + Quaternion.Euler(0f, turn + i * 45f, 0f) * Vector3.forward * 0.75f;
                                room = NavMesh.SamplePosition(next, out NavMeshHit beside, 0.3f, NavMesh.AllAreas) && Vector3.Distance(beside.position, next) < 0.25f && !NavMesh.Raycast(at, beside.position, out _, NavMesh.AllAreas);
                            }
                            if (!room) continue;
                        }
                        Put(second, next);
                        Physics.SyncTransforms();
                        Vector3 head = at + Vector3.up * (tall + 0.25f) + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 0.3f;
                        Bounds body = bot.Motor.BodyBounds;
                        // A place where the body does not even fit cannot be reached by falling. That is no landing.
                        if (Physics.CheckCapsule(head + Vector3.up * (body.extents.x + 0.02f), head + Vector3.up * (body.size.y - body.extents.x), body.extents.x, Solid, QueryTriggerInteraction.Ignore))
                        {
                            cramped++;
                            continue;
                        }
                        tried++;
                        bot.Motor.Teleport(head, rng.Next(360));
                        // Half of the falls with the stick held in some direction, as a player would.
                        bot.Motor.ScriptedMove = tried % 2 == 0 ? new Vector2((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f) : null;
                        float down = -1f;
                        // Real ground under the middle of the feet, for instance the bed of the lorry the enemy stands at. A head is never ground.
                        bool OnGround() => Physics.Raycast(bot.Position + Vector3.up * 0.3f, Vector3.down, 0.42f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore);
                        for (float t = 0f; t < 3f; t += Time.deltaTime)
                        {
                            yield return null;
                            // Off the enemies: grounded, and not on top of either of them. On stairs the floor may be higher than theirs.
                            bool Rests(NpcBrain on) { Vector3 to = bot.Position - on.transform.position; return to.y > 0.7f && new Vector2(to.x, to.z).magnitude < 0.95f && !OnGround(); }
                            if (!bot.Motor.IsGrounded || Rests(npc) || pair && Rests(second)) { down = -1f; continue; }
                            if (down < 0f) down = t;
                            if (t - down > 0.2f) break;
                        }
                        bot.Motor.ScriptedMove = null;
                        // On the floor and able to go: some direction must lead a metre away.
                        bool free = false;
                        Vector3 landed = bot.Position;
                        IEnumerator TryToLeave()
                        {
                            Vector3 from = bot.Position;
                            for (int turn = 0; turn < 8 && !free; turn++)
                            {
                                bot.Motor.Teleport(bot.Position, turn * 45f);
                                bot.Motor.ScriptedMove = Vector2.up;
                                for (float t = 0f; t < 0.45f; t += Time.deltaTime) yield return null;
                                free = Vector3.Distance(bot.Position, from) > 0.8f;
                                bot.Motor.ScriptedMove = null;
                            }
                        }
                        if (down >= 0f) yield return TryToLeave();
                        worst = Mathf.Max(worst, down);
                        if (down > 1.2f) longWay++;
                        if (down >= 0f && free) continue;
                        locked++;
                        string near = string.Join(", ", Physics.OverlapCapsule(landed + Vector3.up * 0.3f, landed + Vector3.up * 1.5f, 0.45f, ~0, QueryTriggerInteraction.Ignore)
                            .Where(c => !c.transform.IsChildOf(bot.Motor.transform)).Select(c => c.name).Distinct().Take(5));
                        // The enemies are held still here. Is it them, or is the map itself a trap at this place?
                        Put(npc, away); Put(second, away + Vector3.forward * 2f);
                        Physics.SyncTransforms();
                        free = false;
                        yield return WaitSeconds(0.3f);
                        yield return TryToLeave();
                        if (!free) traps++;
                        report.Info($"{chapter}: not free at {at} ({kind}{(pair ? ", two enemies" : "")}): fell from {head}, came to {landed}, grounded {bot.Motor.IsGrounded}, down after {down:F2}, without the enemies {(free ? "free" : "STILL HELD BY THE MAP")}, ground below {OnGround()}, beside {near}");
                    }
                }
                Put(npc, home);
                Put(second, away);
                report.Check(tried >= 20 && locked == 0, chapter + ": a fall onto a head always ends on the floor and leaves the player free",
                    $"{tried} falls, {locked} locked, slowest on the floor after {worst:F2} s, {longWay} over 1.2 s; {cramped} places too low for the body and {islands} that no enemy can walk to left out");
                report.Check(traps == 0, chapter + ": no place of the map itself holds the player", $"{traps} of {tried}");
            }

            static void Put(NpcBrain npc, Vector3 at)
            {
                if (npc.TryGetComponent(out NavMeshAgent agent)) agent.enabled = false;
                npc.transform.position = at;
            }
        }

        /// <summary>Places on the floor around here: in the open, right at a wall and in corners between two walls.</summary>
        private static IEnumerable<(Vector3 at, string kind)> Stands(Vector3 home, int each, System.Random rng, System.Func<Vector3, bool> fits)
        {
            var left = new Dictionary<string, int> { ["open"] = each, ["wall"] = each, ["corner"] = each };
            for (int i = 0; i < 6000 && left.Values.Any(v => v > 0); i++)
            {
                Vector3 raw = home + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 60f;
                raw.y += (i % 3 - 1) * 4f; // other storeys as well: stairwells have the headroom that corridors lack
                if (!NavMesh.SamplePosition(raw, out NavMeshHit floor, 1.5f, NavMesh.AllAreas) || !fits(floor.position)) continue;
                var walls = new List<Vector3>();
                for (int a = 0; a < 8; a++)
                {
                    Vector3 way = Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward;
                    if (Physics.Raycast(floor.position + Vector3.up * 2f, way, 0.75f, Solid, QueryTriggerInteraction.Ignore)) walls.Add(way);
                }
                string kind = walls.Count == 0 ? "open" : walls.Any(w => walls.Any(v => Mathf.Abs(Vector3.Dot(w, v)) < 0.1f)) ? "corner" : "wall";
                if (left[kind] <= 0) continue;
                left[kind]--;
                yield return (floor.position, kind);
            }
        }

        // ---------- Morgan through things ----------

        /// <summary>
        /// Watches Morgan's body during a whole game. Not only touching: how much of her is inside. Skin is a sleeve at a wall,
        /// flesh is a shoulder in it, bone is her middle line inside something solid.
        /// </summary>
        private sealed class BodyWatch : MonoBehaviour
        {
            private static readonly (float radius, string name)[] Depths = { (0.22f, "skin"), (0.14f, "flesh"), (0.05f, "bone") };
            private float beside; // within a hand of something solid: shows that the watch does see walls
            private readonly float[] seconds = new float[3], run = new float[3], longest = new float[3];
            private readonly Dictionary<string, float> things = new();
            private readonly Collider[] found = new Collider[8];
            private float watched, jumpsAt;
            private Vector3 last;
            private CompanionController morgan;
            public int SeenJumps { get; private set; }
            public float Watched => watched;
            public float Beside => beside;
            public float Bone => seconds[2];
            public float LongestBone => longest[2];
            public string Text => $"watched {watched:F0} s, {beside:F0} s of it less than 0.5 m from something solid; skin {seconds[0]:F1} s (longest {longest[0]:F2}), flesh {seconds[1]:F1} s ({longest[1]:F2}), bone {seconds[2]:F1} s ({longest[2]:F2}); " +
                $"jumps in the picture {SeenJumps}; most in: {string.Join(", ", things.OrderByDescending(t => t.Value).Take(8).Select(t => $"{t.Key} {t.Value:F1} s"))}";

            private void LateUpdate()
            {
                if (Time.deltaTime <= 0f) return;
                if (!morgan) morgan = FindFirstObjectByType<CompanionController>();
                if (!morgan || !morgan.isActiveAndEnabled) { last = Vector3.zero; return; }
                Vector3 feet = morgan.transform.position;
                Camera lens = Camera.main;
                if (last != Vector3.zero && Time.time > jumpsAt && (feet - last).magnitude > Mathf.Max(0.9f, 16f * Time.deltaTime) && lens)
                {
                    Vector3 before = lens.WorldToViewportPoint(last + Vector3.up), now = lens.WorldToViewportPoint(feet + Vector3.up);
                    bool seen = Shown(lens, before, last) || Shown(lens, now, feet);
                    if (seen) SeenJumps++;
                    jumpsAt = Time.time + 1f;
                }
                last = feet;
                watched += Time.deltaTime;
                int around = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.68f, feet + Vector3.up * 1.42f, 0.5f, found, Solid, QueryTriggerInteraction.Ignore);
                if (found.Take(around).Any(c => !c.transform.IsChildOf(morgan.transform))) beside += Time.deltaTime;
                for (int d = 0; d < 3; d++)
                {
                    int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.68f, feet + Vector3.up * 1.42f, Depths[d].radius, found, Solid, QueryTriggerInteraction.Ignore);
                    count = found.Take(count).Count(c => !c.transform.IsChildOf(morgan.transform));
                    run[d] = count > 0 ? run[d] + Time.deltaTime : 0f;
                    if (count == 0) continue;
                    seconds[d] += Time.deltaTime;
                    longest[d] = Mathf.Max(longest[d], run[d]);
                    if (d != 1) continue;
                    string name = $"{found[0].gameObject.scene.name}/{(found[0].transform.parent ? found[0].transform.parent.name + "/" : "")}{found[0].name}";
                    things[name] = things.GetValueOrDefault(name) + Time.deltaTime;
                }
            }

            private static bool Shown(Camera lens, Vector3 at, Vector3 feet) => at.z > 0.3f && at.x is > 0f and < 1f && at.y is > 0f and < 1f &&
                !Physics.Linecast(lens.transform.position, feet + Vector3.up * 1.3f, Solid, QueryTriggerInteraction.Ignore);
        }
    }
}
#endif
