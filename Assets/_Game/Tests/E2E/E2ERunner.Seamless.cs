#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// SEAMLESS-TRANSITION-01: NPC-head physics, chapter preload released by a restart, world state kept across a
    /// reload and reverted by a restart. The natural streamed transitions are checked in the full playthrough.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private IEnumerator SeamlessScenario()
        {
            report.Info("=== scenario seamless: NPC head push-off, preload + restart, world state reload and restart");
            ChapterCarryOver.Clear();
            report.Intervention(E2EEvidence.ApiProbe, "start SilentHospital without carry-over");
            yield return LoadScene("SilentHospital");
            yield return EnterChapter(null);
            if (aborted) yield break;
            bot.CombatEnabled = false;

            yield return NpcHeadPhysics();
            if (aborted) yield break;
            yield return PreloadThenRestart();
            if (aborted) yield break;
            yield return WorldStateReload();
        }

        // Real physics: the player is dropped onto a held NPC's head and must slide off within a second.
        private IEnumerator NpcHeadPhysics()
        {
            // A ground-floor NPC, so the drop lands on level floor after the push-off.
            // Enemies walk about: the one held must not stand under a lintel, where no body could have fallen onto it.
            Bounds man = bot.Motor.BodyBounds;
            bool Headroom(NpcBrain n, Vector3 at)
            {
                float tall = n.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled).Select(c => c.bounds.max.y).DefaultIfEmpty(n.transform.position.y + 1.9f).Max() - n.transform.position.y;
                Vector3 feet = at + Vector3.up * (tall + 0.25f);
                return !Physics.CheckCapsule(feet + Vector3.up * (man.extents.x + 0.02f), feet + Vector3.up * (man.size.y - man.extents.x), man.extents.x, Solid, QueryTriggerInteraction.Ignore);
            }
            NpcBrain npc = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)
                .OrderBy(n => Mathf.Abs(n.transform.position.y - bot.Position.y) > 0.5f ? 1 : 0)
                .ThenBy(n => Vector3.Distance(n.transform.position, bot.Position)).FirstOrDefault();
            if (!npc)
            {
                report.Fail("npc head push-off", "no NPC in SilentHospital");
                yield break;
            }
            report.Intervention(E2EEvidence.ApiProbe, $"hold {npc.name} in place and drop the player on its head");
            if (!Headroom(npc, npc.transform.position))
            {
                var rng = new System.Random(5);
                for (int i = 0; i < 3000; i++)
                {
                    Vector3 raw = npc.transform.position + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 50f;
                    if (!NavMesh.SamplePosition(raw, out NavMeshHit floor, 1f, NavMesh.AllAreas) || !Headroom(npc, floor.position)) continue;
                    report.Intervention(E2EEvidence.ApiProbe, $"{npc.name} stood under a ceiling too low to fall from: put to {floor.position:F1}");
                    npc.GetComponent<NavMeshAgent>().Warp(floor.position);
                    Physics.SyncTransforms();
                    break;
                }
            }
            // The brain stays enabled (living NPC checks keep running); only its agent is held every frame.
            var agent = npc.GetComponent<NavMeshAgent>();
            void Hold()
            {
                if (!agent || !agent.isOnNavMesh) return;
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            Hold();
            Collider body = npc.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled)
                .OrderByDescending(c => c.bounds.max.y).FirstOrDefault();
            float top = body ? body.bounds.max.y : npc.transform.position.y + 1.9f;
            Vector3 head = new(npc.transform.position.x, top + 0.25f, npc.transform.position.z);
            bot.Motor.Teleport(head, 0f);
            float maxStandTime = 0f, onHead = 0f;
            for (int i = 0; i < CaptureFramerate * 2; i++)
            {
                Hold();
                yield return null;
                Vector3 p = bot.Position;
                bool above = new Vector2(p.x - head.x, p.z - head.z).magnitude < 0.45f && p.y > top - 0.2f;
                onHead = above && bot.Motor.IsGrounded ? onHead + Time.deltaTime : 0f;
                maxStandTime = Mathf.Max(maxStandTime, onHead);
            }
            Vector3 end = bot.Position;
            float lateral = new Vector2(end.x - head.x, end.z - head.z).magnitude;
            report.Check(maxStandTime < 0.5f && end.y < top - 0.8f && bot.Motor.IsGrounded,
                "npc head push-off (physics)", $"{npc.name} top {top:F2}, end {end}, lateral {lateral:F2}m, longest stand {maxStandTime:F2}s");
            if (agent && agent.isOnNavMesh) agent.isStopped = false;
        }

        // A waiting preload blocks every other scene operation in Unity; a restart must still work.
        private IEnumerator PreloadThenRestart()
        {
            report.Intervention(E2EEvidence.ApiProbe, "preload Awakening in the background, then restart the chapter");
            ChapterStreamer.Preload("Awakening");
            yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 30f);
            report.Check(ChapterStreamer.IsPreloadReady && ChapterStreamer.PreloadingScene == "Awakening" &&
                         SceneManager.GetActiveScene().name == "SilentHospital" &&
                         GameObject.FindGameObjectsWithTag("Player").Length == 1,
                "background preload without activation", $"preload {ChapterStreamer.PreloadingScene} ready={ChapterStreamer.IsPreloadReady}");
            int before = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(5);
            bool ok = bot.Bind();
            report.Check(ok && sceneLoads != before && SceneManager.sceneCount == 1 &&
                         SceneManager.GetActiveScene().name == "SilentHospital" && ChapterStreamer.PreloadingScene == null &&
                         GameObject.FindGameObjectsWithTag("Player").Length == 1 &&
                         FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length == 1,
                "restart releases the preload", $"scenes={SceneManager.sceneCount} active={SceneManager.GetActiveScene().name}");
            var session = FindFirstObjectByType<GameSession>();
            report.Check(session && session.IsPlaying && Mathf.Approximately(Time.timeScale, 1f), "session playing after restart");
            bot.CombatEnabled = false;
        }

        private static OpenableContainer StoragePart(string unit, string part)
        {
            GameObject root = GameObject.Find(unit);
            Transform t = root ? root.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == part) : null;
            return t ? t.GetComponent<OpenableContainer>() : null;
        }

        private IEnumerator OpenAndTake(OpenableContainer box, bool take)
        {
            bot.Motor.Teleport(box.InteractPosition + box.transform.forward * 0.9f, box.transform.eulerAngles.y + 180f);
            yield return WaitFrames(2);
            box.TryInteract(bot.Inventory);
            for (int i = 0; i < 200 && (box.IsMoving || !box.IsOpen); i++)
                yield return null;
            if (take && box.HasLoot)
                box.TryInteract(bot.Inventory);
            yield return WaitFrames(2);
        }

        // Taken loot and opened parts survive a reload after the chapter commit; uncommitted ones revert on restart.
        private IEnumerator WorldStateReload()
        {
            OpenableContainer ward = StoragePart("Cabinet_Ward", "Door_R");
            OpenableContainer drawer = StoragePart("Drawers_Medical", "Drawer_01");
            if (!ward || !drawer)
            {
                report.Fail("world state storage present", $"Cabinet_Ward/Door_R={(bool)ward} Drawers_Medical/Drawer_01={(bool)drawer}");
                yield break;
            }
            report.Intervention(E2EEvidence.ApiProbe, "open Cabinet_Ward Door_R and take its loot, commit the chapter, reload it");
            int ammo = bot.Inventory.Ammo;
            yield return OpenAndTake(ward, true);
            bool taken = ward.IsOpen && !ward.HasLoot && bot.Inventory.Ammo > ammo;
            report.Check(taken, "storage opened and looted", $"open={ward.IsOpen} loot={ward.HasLoot} ammo {ammo}->{bot.Inventory.Ammo}");
            WorldState.Commit("SilentHospital"); // what the chapter exit does
            yield return LoadScene("SilentHospital");
            yield return WaitFrames(3);
            bot.Bind();
            ward = StoragePart("Cabinet_Ward", "Door_R");
            Pickup wardLoot = ward ? FindObjectsByType<Pickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(p => ward.Owns(p)) : null;
            report.Check(ward && ward.IsOpen && !ward.HasLoot && wardLoot && !wardLoot.gameObject.activeSelf,
                "reloaded chapter keeps opened door and taken loot",
                $"open={ward && ward.IsOpen} lootActive={(wardLoot ? wardLoot.gameObject.activeSelf.ToString() : "none")} committed={WorldState.CommittedCount}");

            report.Intervention(E2EEvidence.ApiProbe, "open Drawers_Medical Drawer_01 and take its loot without commit, then restart");
            drawer = StoragePart("Drawers_Medical", "Drawer_01");
            yield return OpenAndTake(drawer, true);
            report.Check(drawer.IsOpen && !drawer.HasLoot && WorldState.PendingCount > 0, "uncommitted drawer opened and looted",
                $"pending={WorldState.PendingCount}");
            int before = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 600 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(3);
            bot.Bind();
            drawer = StoragePart("Drawers_Medical", "Drawer_01");
            ward = StoragePart("Cabinet_Ward", "Door_R");
            report.Check(drawer && !drawer.IsOpen && drawer.HasLoot && ward && ward.IsOpen && !ward.HasLoot,
                "restart reverts uncommitted storage, keeps committed",
                $"drawer open={drawer && drawer.IsOpen} loot={drawer && drawer.HasLoot}; ward open={ward && ward.IsOpen}");

            ChapterCarryOver.Clear();
            report.Check(WorldState.CommittedCount == 0 && WorldState.PendingCount == 0, "new game clears world state");
        }
    }
}
#endif
