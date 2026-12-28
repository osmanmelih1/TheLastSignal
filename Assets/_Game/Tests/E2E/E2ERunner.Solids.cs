#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// Scenario "solids": walks into the large objects that used to let the player through and through the wing door
        /// that used to be crossed by a wall strip. Movement goes through PlayerMotor and the real colliders.
        /// </summary>
        private IEnumerator SolidsScenario()
        {
            report.Info("=== scenario solids: large machines stop the player, the wing door is clear");
            ChapterCarryOver.Clear();
            yield return LoadScene("Awakening");
            if (!bot.Bind()) { Abort("player present", "no player in Awakening"); yield break; }
            yield return WaitForTitle();
            bot.CombatEnabled = false;
            npcs.RemoveEnemies("this scenario tests walls and machines");

            // ---------- the two buffer tanks of the pump room, from every side a player can stand on
            MeshRenderer[] tanks = GameObject.Find("AW 01B").GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.name == "Buffer tank" && r.bounds.size.x > 4f && r.bounds.size.y > 2f).ToArray();
            report.Check(tanks.Length == 2, "two buffer tanks", $"{tanks.Length}");
            float body = bot.Player.GetComponent<CharacterController>().radius;
            foreach (MeshRenderer tank in tanks)
            {
                Vector3 axis = tank.bounds.center;
                float radius = tank.bounds.extents.x, nearest = float.MaxValue;
                int sides = 0;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    Vector3 above = new Vector3(axis.x, tank.bounds.max.y - 0.1f, axis.z) + way * (radius + body + 0.35f);
                    if (!Physics.Raycast(above, Vector3.down, out RaycastHit floor, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    Vector3 stand = floor.point + Vector3.up * 0.05f;
                    if (Physics.CheckCapsule(stand + Vector3.up * (body + 0.02f), stand + Vector3.up * (2f - body), body,
                            Physics.DefaultRaycastLayers & ~(1 << bot.Player.gameObject.layer), QueryTriggerInteraction.Ignore))
                        continue; // a wall or a pipe stands here
                    sides++;
                    bot.Motor.Teleport(stand, Quaternion.LookRotation(-way).eulerAngles.y);
                    for (int f = 0; f < 40; f++)
                    {
                        bot.Camera.SetLook(Quaternion.LookRotation(-way).eulerAngles.y, 5f);
                        bot.Motor.ScriptedMove = Vector2.up;
                        yield return null;
                        Vector3 off = bot.Position - axis;
                        nearest = Mathf.Min(nearest, new Vector2(off.x, off.z).magnitude);
                    }
                }
                bot.Stop();
                report.Check(sides >= 4 && nearest > radius + body - 0.12f, $"tank at {axis.x:F0}, {axis.z:F0} stops the player",
                    $"{sides} sides, nearest {nearest:F2} m from the axis, tank {radius:F2} m, player {body:F2} m", E2EEvidence.InputBypass);
            }

            // ---------- the opening between service access and technical wing
            var opening = new Bounds(new Vector3(-18f, 1.25f, 10.5f), new Vector3(0.6f, 2.1f, 3.4f));
            string[] across = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && r.bounds.Intersects(opening) && r.bounds.size.y < 2f).Select(r => r.name).ToArray();
            report.Check(across.Length == 0, "nothing crosses the wing door", string.Join(", ", across));
            bot.Motor.Teleport(new Vector3(-14.5f, 0.05f, 10.5f), 270f);
            bot.Camera.SetLook(270f, 5f);
            yield return WaitFrames(20);
            yield return Picture("wing-door");
            var walk = new E2EResult();
            yield return bot.MoveTo(new Vector3(-21f, 0f, 10.5f), 1f, 20f, false, walk);
            report.Check(walk.Ok, "the wing door can be walked through", walk.Reason, E2EEvidence.InputBypass);
            yield return bot.MoveTo(new Vector3(-14.5f, 0f, 10.5f), 1f, 20f, false, walk);
            report.Check(walk.Ok, "and back", walk.Reason, E2EEvidence.InputBypass);
            bot.Stop();

            // ---------- the open gate leaf on the forest road
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "no player in ForgottenCity"); yield break; }
            yield return WaitForTitle();
            npcs.RemoveEnemies("this scenario tests walls and machines");
            var leaf = GameObject.Find("Gate leaf open");
            var box = leaf ? leaf.GetComponent<BoxCollider>() : null;
            report.Check(box && !box.isTrigger, "gate leaf is solid");
            if (!box) yield break;
            Vector3 size = Vector3.Scale(box.size, leaf.transform.lossyScale);
            Vector3 normal = Vector3.ProjectOnPlane(size.x < size.z ? leaf.transform.right : leaf.transform.forward, Vector3.up).normalized;
            Vector3 middle = leaf.transform.TransformPoint(box.center);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 from = middle + normal * (side * 1.4f);
                if (!Physics.Raycast(from + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    report.Fail("ground beside the gate leaf", from.ToString());
                    continue;
                }
                float yaw = Quaternion.LookRotation(-normal * side).eulerAngles.y, closest = float.MaxValue;
                bot.Motor.Teleport(floor.point + Vector3.up * 0.05f, yaw);
                for (int f = 0; f < 60; f++)
                {
                    bot.Camera.SetLook(yaw, 5f);
                    bot.Motor.ScriptedMove = Vector2.up;
                    yield return null;
                    closest = Mathf.Min(closest, Vector3.Dot(bot.Position - middle, normal) * side);
                }
                bot.Stop();
                report.Check(closest > body - 0.05f, "gate leaf stops the player", $"side {side}, {closest:F2} m before its middle", E2EEvidence.InputBypass);
            }
        }
    }
}
#endif
