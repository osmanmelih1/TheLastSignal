#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// GAMEPLAY-QUALITY-03: the world in both directions. "world" walks forward, back and forward again through every
    /// doorway and compares enemies, loot, storage, machines, objectives and the checkpoint before and after. "light"
    /// stands still near each exit while the next chapter is loaded and measures the picture on every frame.
    /// </summary>
    public sealed partial class E2ERunner
    {
        // ================================================================ walking a known door

        /// <summary>
        /// Turns round and walks through a doorway that was used before, with held forward input. The start is wherever
        /// the player stands; nothing is teleported and the view turns at a hand's pace.
        /// </summary>
        private IEnumerator WalkKnownDoor(bool forward)
        {
            string from = ChapterStreamer.Current;
            ChapterScene here = ChapterScene.Find(from);
            PassageDoor door = forward ? here.Exit.Door : here.Entrance;
            Vector3 origin = door.transform.position, way = forward ? door.transform.forward : -door.transform.forward;
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            string frontier = ChapterStreamer.Frontier;
            string goal = $"{objectives.CurrentIndex}/{objectives.StepCount}";
            int completed = 0, activated = sceneLoads;
            void Count(int _) => completed++;
            objectives.StepCompleted += Count;
            ChapterCarryOver.TryGet(frontier, out PlayerSnapshot checkpoint);
            // Stand off far enough that walking up to the door is a real approach.
            float depth = Vector3.Dot(bot.Position - origin, way);
            float deadline = Time.realtimeSinceStartup + 60f;
            bool waited = false, lostControl = false;
            float halted = 0f, longestHalt = 0f;
            while (Time.realtimeSinceStartup < deadline && bot.Alive)
            {
                depth = Vector3.Dot(bot.Position - origin, way);
                Vector3 aim = origin + way * (Mathf.Max(depth, -1.2f) + 2.5f) - bot.Position;
                float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
                bot.Look(Mathf.MoveTowardsAngle(bot.Camera.Yaw, yaw, 200f * Time.deltaTime),
                    Mathf.MoveTowards(bot.Camera.Pitch, 6f, 60f * Time.deltaTime));
                bool facing = Mathf.Abs(Mathf.DeltaAngle(bot.Camera.Yaw, yaw)) < 25f;
                bool through = ChapterStreamer.Current != from;
                bot.Motor.ScriptedMove = facing && depth < (through ? 4.5f : 6f) ? Vector2.up : Vector2.zero;
                lostControl |= !session.IsPlaying || !bot.Motor.enabled;
                if (facing && !through && bot.Motor.PlanarSpeed < 0.3f)
                {
                    halted += Time.deltaTime;
                    longestHalt = Mathf.Max(longestHalt, halted);
                    waited = true;
                }
                else
                    halted = 0f;
                if (through && !ChapterStreamer.IsStreaming)
                    break;
                yield return null;
            }
            bot.Stop();
            objectives.StepCompleted -= Count;
            string to = ChapterStreamer.Current;
            for (int i = 0; i < 200 && ChapterGradeFade.Progress < 1f; i++)
                yield return null;
            yield return WaitFrames(3);
            SavePassageImage("5-after");
            report.Check(to != from, "known door walked through", $"{from} -> {to}, {depth:F1} m past the door, open={ChapterStreamer.IsStreaming}");
            report.Info($"longest wait at the closed door {longestHalt:F2} s of game time (the test clock runs faster than loading)");
            if (to == from)
                yield break;
            ChapterCarryOver.TryGet(frontier, out PlayerSnapshot after);
            report.Check(ChapterStreamer.Frontier == frontier && SceneManager.GetActiveScene().name == frontier &&
                         completed == 0 && goal == $"{objectives.CurrentIndex}/{objectives.StepCount}" && sceneLoads == activated &&
                         ReferenceEquals(checkpoint, after),
                "objectives and checkpoint untouched by the way back",
                $"frontier {frontier}, step {goal} -> {objectives.CurrentIndex}/{objectives.StepCount}, completed {completed}");
            report.Check(OnlyAwake(to), "only the chapter around the player is awake",
                string.Join(" ", ChapterScene.Loaded.Select(c => $"{c.Name}={(c.IsAwake ? "awake" : "asleep")}")));
            report.Check(!lostControl, "control never taken away");
            _ = waited;
            CheckPassage(from, to);
        }

        /// <summary>Puts the player in front of a door of the current chapter, for the long ways between two doors.</summary>
        private IEnumerator StandAtDoor(bool forward, float distance)
        {
            ChapterScene here = ChapterScene.Find(ChapterStreamer.Current);
            PassageDoor door = forward ? here.Exit.Door : here.Entrance;
            Vector3 way = forward ? door.transform.forward : -door.transform.forward;
            report.Intervention(E2EEvidence.ApiProbe, $"{here.Name}: stand {distance:F1} m in front of the {(forward ? "exit" : "entrance")}");
            // The door reacts to an approach, so the way starts farther off.
            bot.Motor.Teleport(door.transform.position - way * distance, door.transform.eulerAngles.y + (forward ? 0f : 180f));
            bot.Look(door.transform.eulerAngles.y + (forward ? 0f : 180f), 6f);
            yield return WaitFrames(30);
        }

        // ================================================================ what a chapter remembers

        private sealed class ChapterMemory
        {
            public string Chapter;
            public readonly SortedDictionary<string, string> Facts = new();

            public string Differences(ChapterMemory later)
            {
                var text = new StringBuilder();
                foreach (string key in Facts.Keys.Union(later.Facts.Keys))
                {
                    Facts.TryGetValue(key, out string before);
                    later.Facts.TryGetValue(key, out string now);
                    if (before != now) text.Append($"{key}: {before ?? "none"} -> {now ?? "none"}; ");
                }
                return text.ToString();
            }
        }

        private static string PathOf(Component part)
        {
            var path = new StringBuilder();
            for (Transform t = part.transform; t; t = t.parent)
                path.Insert(0, $"/{t.GetSiblingIndex()}:{t.name}");
            return path.ToString();
        }

        /// <summary>Everything the player can have changed. Living enemies count, their position does not: they walk.</summary>
        private static ChapterMemory Remember(string chapter, bool bodies = true)
        {
            var memory = new ChapterMemory { Chapter = chapter };
            Scene scene = SceneManager.GetSceneByName(chapter);
            ChapterScene home = ChapterScene.Find(chapter);
            bool awake = home is { IsAwake: true };
            // A sleeping chapter switches large groups off object by object. What rests that way is still there; an object
            // that is off and not on the chapter's wake list counts as taken, asleep or awake.
            bool There(Pickup p) => p.gameObject.activeSelf || home && home.Rests(p.gameObject);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (NpcBrain npc in root.GetComponentsInChildren<NpcBrain>(true))
                    if (npc.IsDead && bodies)
                        memory.Facts["npc " + PathOf(npc)] = $"dead at {npc.transform.position:F1} lying {(npc.Visual ? npc.Visual.up.y.ToString("F1") : "?")}";
                    else
                        memory.Facts["npc " + PathOf(npc)] = npc.IsDead || awake && !npc.gameObject.activeSelf ? "gone" : "alive";
                foreach (Pickup pickup in root.GetComponentsInChildren<Pickup>(true))
                    memory.Facts["loot " + PathOf(pickup)] = There(pickup) ? "there" : "taken";
                foreach (OpenableContainer box in root.GetComponentsInChildren<OpenableContainer>(true))
                    memory.Facts["storage " + PathOf(box)] = (box.IsOpen ? "open" : "closed") +
                        (box.GetComponentsInChildren<Pickup>(true).Any(p => box.Owns(p) && There(p)) ? " with loot" : "");
                foreach (ObjectiveSwitch device in root.GetComponentsInChildren<ObjectiveSwitch>(true))
                    memory.Facts["switch " + device.EventId] = device.IsActivated ? "on" : "off";
                foreach (Door door in root.GetComponentsInChildren<Door>(true))
                    memory.Facts["door " + door.EventId] = $"{(door.IsOpen ? "open" : "closed")} at {door.transform.position:F1}";
                foreach (EnemyWaveSpawner wave in root.GetComponentsInChildren<EnemyWaveSpawner>(true))
                    memory.Facts["wave " + wave.name] = $"started {wave.HasStarted}, spawned {wave.SpawnedCount}";
                foreach (SwitchActivationToggle toggle in root.GetComponentsInChildren<SwitchActivationToggle>(true))
                    memory.Facts["power " + PathOf(toggle)] = PowerState(scene);
            }
            return memory;
        }

        private static string PowerState(Scene scene)
        {
            string state = "";
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
                    if (part.name is "Volume_PowerOff" or "Volume_PowerOn")
                        state += $"{part.name}={part.gameObject.activeSelf} ";
            return state;
        }

        private void CompareMemory(ChapterMemory before, string label, bool bodies = true)
        {
            ChapterMemory now = Remember(before.Chapter, bodies);
            string differences = before.Differences(now);
            report.Check(differences.Length == 0 && now.Facts.Count > 0, $"{before.Chapter} unchanged {label}",
                differences.Length == 0 ? $"{now.Facts.Count} facts" : differences);
        }

        private void Kill(NpcBrain npc)
        {
            npc.GetComponent<Health>().ApplyDamage(10000);
        }

        /// <summary>Changes a chapter the way a player would: enemies down, loot taken, storage opened and left full.</summary>
        private IEnumerator LeaveTraces(string chapter, int kills)
        {
            report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: kill {kills} enemies, take one loose pickup, open one storage part");
            Scene scene = SceneManager.GetSceneByName(chapter);
            NpcBrain[] living = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)
                .Where(n => n.gameObject.scene == scene && !n.IsDead).OrderBy(n => PathOf(n)).ToArray();
            foreach (NpcBrain npc in living.Take(kills)) Kill(npc);
            OpenableContainer box = FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None)
                .Where(b => b.gameObject.scene == scene && !b.IsOpen && b.HasLoot).OrderBy(b => PathOf(b)).FirstOrDefault();
            if (box)
            {
                Vector3 back = bot.Position;
                bot.Motor.Teleport(box.InteractPosition, box.transform.eulerAngles.y + 180f);
                yield return null;
                box.TryInteract(bot.Inventory);
                for (int i = 0; i < 100 && (box.IsMoving || !box.IsOpen); i++) yield return null;
                report.Check(box.IsOpen && box.HasLoot, "storage left open with its loot", box.name);
                bot.Motor.Teleport(back, bot.Player.transform.eulerAngles.y);
            }
            bot.Inventory.RestoreState(3, 3, 0, 0, bot.Inventory.HasWeapon, bot.Inventory.QuestItems.ToArray(), bot.Inventory.HasAxe);
            Pickup loose = ChapterPickups().Where(p => p.isActiveAndEnabled && p.gameObject.scene == scene && p.Config &&
                p.Config.ItemKind is Config.PickupConfig.Kind.Ammo && !p.GetComponentInParent<OpenableContainer>())
                .OrderBy(p => PathOf(p)).FirstOrDefault();
            if (loose)
                report.Check(loose.TryInteract(bot.Inventory) && !loose.gameObject.activeSelf, "loose pickup taken", loose.name);
            yield return WaitSeconds(1.2f);
        }

        // ================================================================ scenario "world"

        private IEnumerator WorldScenario()
        {
            report.Info("=== scenario world: forward, back and forward again through every doorway with a changed world");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "E2E"));
            Directory.CreateDirectory(folder);
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind())
            {
                Abort("player present", "no complete player in ForgottenCity");
                yield break;
            }
            bot.CombatEnabled = false;
            Shield();
            CompleteUntilExit("ForgottenCity");
            yield return LeaveTraces("ForgottenCity", 4);
            ChapterMemory city = Remember("ForgottenCity");
            yield return FirstWalk("ForgottenCity", 9f);

            // 1. Straight back out, look at the city, and in again.
            CheckAsleep("ForgottenCity");
            passageImages = Path.Combine(folder, "world-1-hospital-to-city");
            passageLog = passageImages + "-frames.csv";
            yield return WalkKnownDoor(false);
            CompareMemory(city, "after coming back");
            CheckNavigation("ForgottenCity");
            report.Check(ChapterScene.Find("ForgottenCity").Hour > 0.5f, "evening has come outside",
                $"hour {ChapterScene.Find("ForgottenCity").Hour:F2}");
            yield return AreaCheck("HOSPITAL SQUARE");
            yield return LookAround(Path.Combine(folder, "world-1-city-evening"));
            passageImages = Path.Combine(folder, "world-1-city-to-hospital");
            passageLog = passageImages + "-frames.csv";
            yield return WalkKnownDoor(true);
            CompareMemory(city, "while asleep");
            yield return AreaCheck("HOSPITAL  ·  GROUND FLOOR");
            passageImages = passageLog = null;

            // 2. Through the hospital into the power station, then all the way back to the city.
            CompleteWithDevices("SilentHospital");
            yield return LeaveTraces("SilentHospital", 2);
            ChapterMemory hospital = Remember("SilentHospital");
            ChapterExit down = ChapterScene.Find("SilentHospital").Exit;
            List<Collider> floor = FloorBefore(down);
            yield return FirstWalk("SilentHospital", 6.5f);
            passageImages = Path.Combine(folder, "world-2-power-to-hospital");
            passageLog = passageImages + "-frames.csv";
            StartCoroutine(HoldFloor(floor, ChapterScene.Find("SilentHospital"), ChapterScene.Find("Awakening").Entrance));
            yield return WalkKnownDoor(false);
            report.Check(floorHeld >= 1f && !openedOverNothing, "door stays shut until the floor behind it answers",
                $"{floor.Count} floor parts off, closed for {floorHeld:F2} s with the player in front of it");
            CompareMemory(hospital, "after coming back");
            CheckNavigation("SilentHospital");
            yield return AreaCheck("HOSPITAL  ·  BASEMENT");
            passageImages = passageLog = null;
            yield return StandAtDoor(false, 10f);
            yield return WalkKnownDoor(false);
            CompareMemory(city, "two chapters later");
            float evening = ChapterScene.Find("ForgottenCity").Hour;
            report.Check(evening > 0.8f, "night falls with progress", $"hour {evening:F2}");
            yield return WalkKnownDoor(true);
            yield return StandAtDoor(true, 9f);
            yield return WalkKnownDoor(true);
            CompareMemory(hospital, "while asleep");
            yield return AreaCheck("SERVICE ACCESS");

            // 3. The generator, its alarm and its wave happen once, whatever the player does afterwards.
            yield return GeneratorOnce();
            CompleteWithDevices("Awakening");
            yield return LeaveTraces("Awakening", 1);
            ChapterMemory power = Remember("Awakening");
            yield return FirstWalk("Awakening", 5.9f);
            passageImages = Path.Combine(folder, "world-3-roof-to-stairs");
            passageLog = passageImages + "-frames.csv";
            yield return WalkKnownDoor(false);
            CompareMemory(power, "after coming back");
            CheckNavigation("Awakening");
            yield return AreaCheck("EAST STAIRWELL");
            passageImages = passageLog = null;
            yield return StandAtDoor(false, 6.2f);
            yield return BackOff(9f);
            yield return WalkKnownDoor(false);
            yield return WalkKnownDoor(true);
            CompareMemory(power, "after another trip");
            report.Check(!GameObject.Find("Stair slope") || FloorAt(new Vector3(12f, 3.2f, 50f)), "stairs are back after the trip");
            yield return StandAtDoor(true, 5.9f);
            yield return WalkKnownDoor(true);
            yield return AreaCheck("HOSPITAL ROOF");

            // 4. A restart keeps only the last chapter in memory. The way back must lead into the same world.
            yield return RestartAndReturn(power);
            Unshield();
        }

        private Action unshield;

        // The route is about the world, not about surviving it. Damage and enemies stay as they are.
        private void Shield()
        {
            report.Intervention(E2EEvidence.ApiProbe, "player health refilled after every hit, so the route can be finished");
            Health health = bot.Health;
            void Refill(int now, int maximum) { if (now > 0 && now < maximum) health.RestoreCurrent(maximum); }
            health.OnChanged += Refill;
            unshield = () => { if (health) health.OnChanged -= Refill; };
        }

        private void Unshield()
        {
            unshield?.Invoke();
            unshield = null;
        }

        private float floorHeld;
        private bool openedOverNothing;

        // What the player stands on in front of an exit, seen again from the other side as the floor behind the door.
        private static List<Collider> FloorBefore(ChapterExit exit)
        {
            var found = new List<Collider>();
            foreach (float back in new[] { 1.2f, 2.5f })
                foreach (RaycastHit hit in Physics.RaycastAll(exit.PassageOrigin - exit.PassageForward * back + Vector3.up, Vector3.down, 2f,
                             WorldMask, QueryTriggerInteraction.Ignore))
                    if (hit.collider.gameObject.scene == exit.gameObject.scene && !found.Contains(hit.collider))
                        found.Add(hit.collider);
            return found;
        }

        /// <summary>Takes the floor behind a known door away and gives it back after the player has waited there for a second.</summary>
        private IEnumerator HoldFloor(List<Collider> floor, ChapterScene there, PassageDoor door)
        {
            floorHeld = 0f;
            openedOverNothing = false;
            report.Intervention(E2EEvidence.ApiProbe, "floor behind the known door switched off for a second");
            foreach (Collider part in floor) part.enabled = false;
            for (float t = 0f; t < 20f && floorHeld < 1f && !openedOverNothing; t += Time.deltaTime)
            {
                yield return null;
                if (!there.IsAwake || Vector3.Distance(bot.Position, door.transform.position) > ChapterStreamer.OpenDistance) continue;
                floorHeld += Time.deltaTime;
                openedOverNothing |= !door.IsClosed;
            }
            foreach (Collider part in floor) part.enabled = true;
        }

        private IEnumerator FirstWalk(string chapter, float distance)
        {
            ChapterExit exit = ActiveExit();
            StandBefore(exit, distance); // away from the entrance: its door would open for a player who comes back to it
            yield return WaitReal(() => !ChapterStreamer.IsStreaming, 10f);
            ChapterStreamer.Preload(exit.NextScene);
            yield return WaitReal(() => ChapterStreamer.IsPreloadReady, 20f);
            StandBefore(exit, distance);
            yield return SettleView();
            yield return WalkThrough(exit);
            yield return SeamlessChecks(chapter, SceneManager.GetActiveScene().name);
        }

        /// <summary>Uses the chapter's own doors and switches, so their state and not only the objective list is done.</summary>
        private void CompleteWithDevices(string chapter)
        {
            report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: complete the steps before the exit with its own switches and doors");
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            for (int i = 0; i < 40 && objectives.CurrentIndex < objectives.StepCount - 1; i++)
            {
                var step = objectives.Current.Value;
                int index = objectives.CurrentIndex;
                if (step.Kind == Config.ObjectiveSequence.Kind.CollectItem)
                    bot.Inventory.TryAddQuestItem(step.Id);
                foreach (ObjectiveSwitch device in FindObjectsByType<ObjectiveSwitch>(FindObjectsSortMode.None))
                    if (device.EventId == step.Id) device.TryInteract(bot.Inventory);
                foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
                    if (door.EventId == step.Id) door.TryInteract(bot.Inventory);
                if (objectives.CurrentIndex == index)
                    objectives.Report(step.Id);
            }
            report.Check(objectives.CurrentIndex == objectives.StepCount - 1, "only the exit step is left",
                $"{objectives.CurrentIndex + 1}/{objectives.StepCount}");
        }

        private IEnumerator GeneratorOnce()
        {
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var generator = FindFirstObjectByType<ObjectiveSwitch>();
            var wave = FindFirstObjectByType<EnemyWaveSpawner>();
            if (!generator || !wave)
            {
                report.Fail("generator and wave present", ChapterStreamer.Current);
                yield break;
            }
            while (objectives.Current is { } step && step.Id != generator.EventId)
                if (step.Kind == Config.ObjectiveSequence.Kind.CollectItem) bot.Inventory.TryAddQuestItem(step.Id);
                else objectives.Report(step.Id);
            int raised = 0, alarms = 0;
            void Raised() => raised++;
            void Heard(SoundEvent sound) { if (sound.Kind == SoundKind.Alarm && sound.Source == generator.gameObject) alarms++; }
            generator.Activated += Raised;
            SoundBus.Published += Heard;
            report.Intervention(E2EEvidence.ApiProbe, "activate the generator, then leave and come back twice");
            yield return StartGenerator(generator);
            bool on = generator.IsActivated;
            yield return WaitSeconds(3f);
            report.Check(on && generator.IsActivated && raised == 1 && alarms == 1 && wave.HasStarted, "generator starts alarm and wave once",
                $"raised {raised}, alarms {alarms}, spawned {wave.SpawnedCount}");
            for (int trip = 0; trip < 2; trip++)
            {
                yield return StandAtDoor(false, 6.2f);
                yield return BackOff(9f);
                int spawned = wave.SpawnedCount;
                yield return WalkKnownDoor(false);
                yield return WaitSeconds(2f);
                report.Check(wave.SpawnedCount == spawned && !wave.isActiveAndEnabled, "wave rests while the player is away",
                    $"{spawned} -> {wave.SpawnedCount}");
                yield return WalkKnownDoor(true);
            }
            bool again = generator.TryInteract(bot.Inventory);
            yield return WaitSeconds(12f);
            report.Check(!again && raised == 1 && alarms == 1 && wave.SpawnedCount <= wave.EntryCount && wave.SpawnedCount > 0,
                "no second alarm or wave after two trips", $"raised {raised}, alarms {alarms}, spawned {wave.SpawnedCount}/{wave.EntryCount}");
            report.Check(Sound && Sound.InstancesOf(SoundCue.GeneratorHum) == 1, "generator still hums, once",
                Sound ? Sound.InstancesOf(SoundCue.GeneratorHum).ToString() : "no audio");
            generator.Activated -= Raised;
            SoundBus.Published -= Heard;
        }

        // Walks backwards out of the range in which the neighbour is kept awake, like someone who strolls about.
        private IEnumerator BackOff(float distance)
        {
            ChapterScene here = ChapterScene.Find(ChapterStreamer.Current);
            Transform door = here.Entrance.transform;
            for (int i = 0; i < 200 && Vector3.Distance(bot.Position, door.position) < distance; i++)
            {
                Vector3 before = bot.Position;
                bot.Motor.ScriptedMove = Vector2.down;
                yield return null;
                if (i > 20 && (bot.Position - before).sqrMagnitude < 0.00001f) break; // a wall
            }
            bot.Stop();
            yield return WaitFrames(5);
        }

        private void CheckAsleep(string chapter)
        {
            ChapterScene scene = ChapterScene.Find(chapter);
            int lights = 0, bodies = 0, npcs = 0;
            if (scene)
                foreach (GameObject root in scene.gameObject.scene.GetRootGameObjects())
                {
                    lights += root.GetComponentsInChildren<Light>(true).Count(l => l.isActiveAndEnabled);
                    bodies += root.GetComponentsInChildren<Collider>(true).Count(c => c.enabled && c.gameObject.activeInHierarchy);
                    npcs += root.GetComponentsInChildren<NpcBrain>(true).Count(n => n.isActiveAndEnabled);
                }
            report.Check(scene && lights + bodies + npcs == 0, "left chapter costs nothing", $"{chapter}: lights {lights}, colliders {bodies}, NPCs {npcs}");
        }

        private void CheckNavigation(string chapter)
        {
            Scene scene = SceneManager.GetSceneByName(chapter);
            NpcBrain[] living = FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)
                .Where(n => n.gameObject.scene == scene && !n.IsDead).ToArray();
            int bound = living.Count(n => n.GetComponent<UnityEngine.AI.NavMeshAgent>() is { isActiveAndEnabled: true, isOnNavMesh: true });
            report.Check(bound == living.Length, "living enemies stand on their NavMesh again", $"{chapter}: {bound}/{living.Length}");
        }

        private static bool FloorAt(Vector3 point) =>
            Physics.Raycast(point, Vector3.down, 3f, WorldMask, QueryTriggerInteraction.Ignore);

        private IEnumerator AreaCheck(string expected)
        {
            string Here() => WorldAreas.At(ChapterStreamer.Current, bot.Position);
            yield return WaitReal(() => Here() == expected, 3f);
            string[] shown = PlaceNames();
            report.Check(Here() == expected && shown.Length == 0, "the player is in the expected place and the screen does not name it",
                $"'{Here()}', expected '{expected}', on screen [{string.Join(", ", shown)}]");
        }

        private IEnumerator LookAround(string file)
        {
            string images = passageImages;
            passageImages = file;
            float yaw = bot.Camera.Yaw;
            for (int i = 0; i < 4; i++)
            {
                bot.Look(yaw + i * 90f, 2f);
                yield return WaitFrames(12);
                SavePassageImage($"{i * 90}");
            }
            bot.Look(yaw, 6f);
            passageImages = images;
            yield return WaitFrames(5);
        }

        private IEnumerator RestartAndReturn(ChapterMemory power)
        {
            report.Intervention(E2EEvidence.ApiProbe, "restart Last Signal, then walk back into the power station");
            int before = sceneLoads;
            FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++)
                yield return null;
            yield return WaitFrames(5);
            bool bound = bot.Bind();
            Unshield();
            if (bound) Shield();
            bot.CombatEnabled = false;
            report.Check(bound && OnlyAwake("LastSignal") && ChapterScene.Loaded.Count == 1, "restart brings back the last chapter alone",
                string.Join("+", ChapterScene.Loaded.Select(c => c.Name)));
            yield return WaitReal(() => ScreenFader.Alpha <= 0f, 10f);
            int alarms = 0;
            void Heard(SoundEvent sound) { if (sound.Kind == SoundKind.Alarm) alarms++; }
            SoundBus.Published += Heard;
            yield return StandAtDoor(false, 6.2f);
            yield return WalkKnownDoor(false);
            yield return WaitSeconds(2f);
            SoundBus.Published -= Heard;

            // Bodies are not kept over a restart and a finished wave does not return; everything else must match.
            ChapterMemory now = Remember("Awakening", false);
            var wrong = new List<string>();
            foreach (KeyValuePair<string, string> fact in power.Facts)
            {
                if (fact.Key.StartsWith("wave ", StringComparison.Ordinal) || fact.Key.Contains("(Clone)")) continue;
                string was = fact.Value.StartsWith("dead", StringComparison.Ordinal) ? "gone" : fact.Value;
                now.Facts.TryGetValue(fact.Key, out string value);
                if (value != was) wrong.Add($"{fact.Key}: {was} -> {value ?? "none"}");
            }
            report.Check(wrong.Count == 0, "chapter loaded again after a restart is as it was left",
                wrong.Count == 0 ? $"{power.Facts.Count} facts" : string.Join("; ", wrong));
            var wave = FindFirstObjectByType<EnemyWaveSpawner>();
            report.Check(alarms == 0 && wave && !wave.HasStarted, "no new alarm or wave after the restart", $"alarms {alarms}");
            CheckNavigation("Awakening");
            yield return WalkKnownDoor(true);

            // The last stand shuts the way back.
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Intervention(E2EEvidence.ApiProbe, "transmit, switch the wave off, then walk up to the closed roof door");
            var sent = new E2EResult();
            yield return Transmit(objectives, sent);
            if (!sent.Ok)
            {
                report.Fail("transmission before the last stand", sent.Reason);
                yield break;
            }
            FindFirstObjectByType<EnemyWaveSpawner>().enabled = false;
            npcs.RemoveEnemies("this part tests the closed roof door");
            report.Check(!ChapterStreamer.CanTurnBack, "no way back during the last stand", $"step {objectives.CurrentIndex + 1}/{objectives.StepCount}");
            yield return StandAtDoor(false, 6.2f);
            PassageDoor door = ChapterScene.Find("LastSignal").Entrance;
            bot.Motor.ScriptedMove = Vector2.up;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < 150; i++)
            {
                yield return null;
                nearest = Mathf.Min(nearest, Vector3.Dot(bot.Position - door.transform.position, door.transform.forward));
            }
            bot.Stop();
            report.Check(door.IsClosed && nearest > 0.2f && nearest < 1.5f && ChapterStreamer.Current == "LastSignal",
                "closed door holds the player during the last stand", $"nearest {nearest:F2} m to the door plane");
        }

        // ================================================================ scenario "light"

        /// <summary>
        /// The reported fault was a sudden change of light near the hospital, before any door opened. The player stands
        /// still in front of each exit while the next chapter is loaded and switched on behind the closed door, and the
        /// picture must stay the same. Then the door opens and closes without anybody walking through.
        /// </summary>
        private IEnumerator LightScenario()
        {
            report.Info("=== scenario light: picture measured on every frame around each exit");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "E2E"));
            Directory.CreateDirectory(folder);
            foreach ((string chapter, float distance) in new[] { ("ForgottenCity", 14f), ("SilentHospital", 9f), ("Awakening", 5.9f) })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind())
                {
                    Abort("player present", "no complete player in " + chapter);
                    yield break;
                }
                bot.CombatEnabled = false;
                yield return WaitFrames(3); // enemies first take their place on the NavMesh
                npcs.RemoveEnemies("nothing may move in the measured picture");
                report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: enemies removed so that nothing moves in the picture");
                ChapterExit exit = ActiveExit();
                StandBefore(exit, distance);
                yield return WaitReal(() => ScreenFader.Alpha <= 0f, 10f);
                yield return WaitFrames(60);
                passageImages = Path.Combine(folder, "light-" + chapter);
                SavePassageImage("0-alone");
                Camera cam = Camera.main;
                var values = new List<float>();
                float reference = MeasureLuminance(cam), hour = ChapterScene.Find(chapter).Hour;
                CompleteUntilExit(chapter);
                ChapterStreamer.Preload(exit.NextScene);
                float deadline = Time.realtimeSinceStartup + 25f;
                while (!ChapterStreamer.IsPreloadReady && Time.realtimeSinceStartup < deadline)
                {
                    values.Add(MeasureLuminance(cam));
                    yield return null;
                }
                for (int i = 0; i < 60; i++)
                {
                    values.Add(MeasureLuminance(cam));
                    yield return null;
                }
                SavePassageImage("1-next-chapter-ready");
                float worst = 0f;
                for (int i = 1; i < values.Count; i++) worst = Mathf.Max(worst, Mathf.Abs(values[i] - values[i - 1]));
                float drift = values.Max(v => Mathf.Abs(v - reference));
                report.Check(ChapterStreamer.IsPreloadReady && worst < 0.01f && drift < 0.02f, "loading the next chapter changes no light",
                    $"{chapter}: {values.Count} frames, picture {reference:F3}, largest step {worst:F4}, largest drift {drift:F4}");

                // Walk up until the door opens, stop, and walk away again. Only the door itself may change the picture fast.
                values.Clear();
                bot.Motor.ScriptedMove = Vector2.up;
                for (int i = 0; i < 400 && !ChapterStreamer.IsStreaming; i++) yield return null;
                bot.Stop();
                bool opened = ChapterStreamer.IsStreaming;
                for (int i = 0; i < 110; i++)
                {
                    values.Add(MeasureLuminance(cam));
                    yield return null;
                }
                SavePassageImage("2-door-open");
                worst = 0f;
                for (int i = 1; i < values.Count; i++) worst = Mathf.Max(worst, Mathf.Abs(values[i] - values[i - 1]));
                report.Check(opened && worst < 0.02f, "opening the door changes the light softly",
                    $"{chapter}: picture {values[0]:F3} -> {values[^1]:F3}, largest step {worst:F4}");
                StandBefore(exit, 9.5f);
                yield return WaitReal(() => !ChapterStreamer.IsStreaming, 15f);
                yield return WaitFrames(10);
                report.Check(!ChapterStreamer.IsStreaming && exit.Door.IsClosed && ChapterStreamer.IsPreloadReady &&
                             ChapterStreamer.Current == chapter, "door closes again when the player walks away",
                    $"open={ChapterStreamer.IsStreaming}, ready={ChapterStreamer.IsPreloadReady}");
                StandBefore(exit, distance);
                yield return WaitFrames(60);
                SavePassageImage("3-after-walking-away");
                float back = MeasureLuminance(cam);
                // Only outside, and only as far as the evening has moved on meanwhile, may the picture be darker.
                float later = ChapterScene.Find(chapter).Hour - hour;
                report.Check(back - reference < 0.01f && reference - back < 0.01f + 0.5f * later, "light as before after turning away",
                    $"{reference:F3} -> {back:F3}, evening moved on by {later:F3}");
                passageImages = null;
            }
        }
    }
}
#endif
