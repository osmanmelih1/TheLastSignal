#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// Scenario "reach": can a player get at every pickup and storage part? Stands on real walkable places around each
        /// one, looks at it and asks the Interactor, with its range and line of sight. Nothing is taken.
        /// </summary>
        private IEnumerator ReachScenario()
        {
            report.Info("=== scenario reach: every pickup and storage part from the places a player can stand on");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital", "Awakening", "LastSignal" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { report.Fail("player present", chapter); continue; }
                yield return WaitForTitle();
                bot.CombatEnabled = false;
                npcs.RemoveEnemies("this scenario only looks at things");
                yield return null;
                OpenableContainer[] boxes = FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None).OrderBy(b => PathOf(b)).ToArray();
                foreach (Pickup pickup in ChapterPickups().Where(p => p.isActiveAndEnabled && !OpenableContainer.Of(p)).OrderBy(p => PathOf(p)).ToArray())
                {
                    yield return Reach(chapter, pickup.name, pickup, pickup.GetComponent<Collider>(), Vector3.zero);
                    // A person looks at what lies there, not at the middle of the box around it.
                    Renderer[] drawn = pickup.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                    if (drawn.Length == 0) { report.Fail($"{chapter}: {pickup.name} is drawn", "no renderer"); continue; }
                    Bounds seen = drawn[0].bounds; foreach (Renderer r in drawn) seen.Encapsulate(r.bounds);
                    yield return Reach(chapter, pickup.name + " (looking at the model)", pickup, pickup.GetComponent<Collider>(), Vector3.zero, seen.center);
                }
                foreach (OpenableContainer box in boxes)
                {
                    string label = $"{box.transform.parent.name}/{box.name}";
                    yield return Reach(chapter, label, box, box.GetComponentsInChildren<Collider>().OrderByDescending(c => c.bounds.size.sqrMagnitude).First(), box.Outward);
                    Pickup[] loot = ChapterPickups().Where(p => box.Owns(p)).ToArray();
                    if (loot.Length == 0) continue;
                    report.Intervention(E2EEvidence.ApiProbe, $"open and close {label}");
                    box.TryInteract(bot.Inventory);
                    for (int i = 0; i < 200 && (box.IsMoving || !box.IsOpen); i++) yield return null;
                    foreach (Pickup pickup in loot)
                        if (pickup.isActiveAndEnabled)
                            yield return Reach(chapter, $"{label} > {pickup.name}", pickup, pickup.GetComponent<Collider>(), box.Outward);
                    // An open drawer covers the one below it.
                    typeof(OpenableContainer).GetMethod("Begin", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(box, new object[] { false, bot.Inventory });
                    for (int i = 0; i < 200 && (box.IsMoving || box.IsOpen); i++) yield return null;
                }
            }
        }

        private IEnumerator Reach(string chapter, string label, IInteractable target, Collider body, Vector3 front, Vector3? look = null)
        {
            const int Enough = 6;
            Vector3 home = bot.Position, centre = body.bounds.center;
            var way = new NavMeshPath();
            int stands = 0, good = 0, cut = 0;
            string seen = "", example = "";
            foreach (float distance in new[] { 1.2f, 0.9f, 1.6f, 2f })
                for (int i = 0; i < 16 && good < Enough; i++)
                {
                    Vector3 from = centre + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * distance;
                    if (front != Vector3.zero && Vector3.Dot(from - centre, front) < 0.3f) continue; // not from behind
                    if (!Physics.Raycast(new Vector3(from.x, centre.y + 0.4f, from.z), Vector3.down, out RaycastHit floor, 3f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore) ||
                        !NavMesh.SamplePosition(floor.point, out NavMeshHit place, 0.35f, NavMesh.AllAreas)) continue;
                    if (!NavMesh.SamplePosition(home, out NavMeshHit start, 2f, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(start.position, place.position, NavMesh.AllAreas, way) || way.status != NavMeshPathStatus.PathComplete) cut++;
                    stands++;
                    bot.Motor.Teleport(place.position + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(centre - place.position, Vector3.up)).eulerAngles.y);
                    bool found = false;
                    for (int frame = 0; frame < 8 && !found; frame++)
                    {
                        bot.AimAt(look ?? body.bounds.center);
                        yield return null;
                        found = frame > 2 && ReferenceEquals(bot.Interactor.GetTarget(), target);
                    }
                    if (found)
                    {
                        good++;
                        if (example.Length == 0) example = $"{bot.Position:F2}";
                    }
                    else if (bot.Interactor.Aimed.collider) seen = bot.Interactor.Aimed.collider.name;
                }
            bot.Stop();
            bot.Motor.Teleport(home, 0f);
            report.Check(good > 0, $"{chapter}: {label} can be reached", $"{good} of {stands} places work{(cut > 0 ? $", {cut} not connected to the start" : "")}, first {example}" +
                (good < stands ? $", others see {(seen.Length > 0 ? seen : "nothing")}" : ""), E2EEvidence.InputBypass);
        }
    }
}
#endif
