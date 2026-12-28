#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Plays the player character like a person would, one level below the input devices: it steers
    /// <see cref="PlayerMotor"/> along NavMesh paths, turns the camera with <see cref="PlayerCamera.SetLook"/>,
    /// interacts through the real <see cref="Interactor"/> raycast and range, and fires through
    /// <see cref="Weapon.TryFire"/> with real aim. Physics, triggers, AI and damage are all the real game.
    /// When it cannot progress it may teleport, and every such help is reported as Artificial.
    /// </summary>
    public sealed class E2EPlayerBot
    {
        private const float ThreatRange = 18f;
        private const float CloseThreatRange = 6f;
        private const float KitHealthThreshold = 40f;

        private readonly E2EReport report;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly NavMeshPath path = new();
        private NpcBrain[] npcCache = Array.Empty<NpcBrain>();
        private float npcCacheTime = -1f;

        public GameObject Player { get; private set; }
        public PlayerMotor Motor { get; private set; }
        public PlayerCamera Camera { get; private set; }
        public Interactor Interactor { get; private set; }
        public Inventory Inventory { get; private set; }
        public Health Health { get; private set; }
        public Weapon Weapon { get; private set; }

        /// <summary>When off the bot ignores enemies, as in the deliberate defeat run.</summary>
        public bool CombatEnabled { get; set; } = true;

        /// <summary>Fights with the axe through real clicks while the player has no pistol yet. Set by the runner.</summary>
        public Func<NpcBrain, IEnumerator> MeleeFight { get; set; }
        public int MeleeKills { get; set; }
        private const float MeleeThreatRange = 12f;
        private bool MeleeOnly => !Inventory.HasWeapon && Inventory.HasAxe && MeleeFight != null;
        public bool UseKits { get; set; } = true;

        /// <summary>Gives up instead of being teleported when it cannot get on, for the measurements that stand for a person.</summary>
        public bool NeverTeleport { get; set; }
        /// <summary>Runs on long ways while no enemy is near, as a player would. The breath rules of the game apply.</summary>
        public bool Hurries { get; set; }

        private bool LongQuietWay(Vector3 target)
        {
            if (!Hurries || Flat(target - Position) < 10f) return false;
            FindThreat(); // refreshes the list of enemies
            foreach (NpcBrain npc in npcCache)
                if (npc && !npc.IsDead && Vector3.Distance(npc.transform.position, Position) < 22f) return false;
            return true;
        }
        /// <summary>Walks backwards from an enemy that comes close, as people do. Off: stands still and shoots.</summary>
        public bool BackAway { get; set; }
        /// <summary>Share of shots that go past the target, for the measurements that stand for a person. 0 = never misses.</summary>
        public float MissRate { get; set; }
        /// <summary>Seconds from noticing an enemy to the first shot at it.</summary>
        public float ReactionSeconds { get; set; }
        /// <summary>Least time between two shots. 0 fires as fast as the weapon allows.</summary>
        public float ShotInterval { get; set; }
        public int Shots { get; set; }
        public int Hits { get; set; }
        public int Kills { get; set; }
        public int StuckEvents { get; set; }
        public int Teleports { get; set; }
        /// <summary>Supply count on the interaction frame, after any combat on the way.</summary>
        public int CountBeforeInteract { get; internal set; }
        public int SupplyCount(Config.PickupConfig.Kind kind) => kind switch
        {
            Config.PickupConfig.Kind.Ammo => Inventory.Ammo,
            Config.PickupConfig.Kind.HealthKit => Inventory.HealthKits,
            Config.PickupConfig.Kind.Bottle => Inventory.Bottles,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public E2EPlayerBot(E2EReport report) => this.report = report;

        public bool Alive => Player && Health && !Health.IsDead;
        public Vector3 Position => Player ? Player.transform.position : Vector3.zero;
        private Vector3 Eye => Camera && Camera.CameraTarget ? Camera.CameraTarget.position : Position + Vector3.up * 1.6f;

        /// <summary>Finds the player of the active scene. Call after every scene load.</summary>
        public bool Bind()
        {
            Release();
            Player = GameObject.FindWithTag("Player");
            if (!Player)
                return false;
            Motor = Player.GetComponent<PlayerMotor>();
            Camera = Player.GetComponent<PlayerCamera>();
            Interactor = Player.GetComponent<Interactor>();
            Inventory = Player.GetComponent<Inventory>();
            Health = Player.GetComponent<Health>();
            Weapon = Player.GetComponent<Weapon>();
            if (!Weapon)
                return false;
            Weapon.OnHit += CountHit;
            report.Intervention(E2EEvidence.InputBypass, "route and aim via scripted motor and camera");
            npcCacheTime = -1f;
            Stop();
            return Motor && Camera && Interactor && Inventory && Health && Weapon;
        }

        private void CountHit(bool lethal) => Hits++;

        /// <summary>Releases the scripted input so device input works again.</summary>
        public void Release()
        {
            if (!ReferenceEquals(Weapon, null))
                Weapon.OnHit -= CountHit;
            if (!Motor)
                return;
            Motor.ScriptedMove = null;
            Motor.ScriptedSprint = false;
        }

        /// <summary>The view the bot asked for last, so that a check can tell its own turning from one the game makes.</summary>
        public Quaternion Asked { get; private set; } = Quaternion.identity;

        public void Look(float yaw, float pitch)
        {
            Asked = Quaternion.Euler(pitch, yaw, 0f);
            Camera.SetLook(yaw, pitch);
        }

        public void Stop()
        {
            if (!Motor)
                return;
            Motor.ScriptedMove = Vector2.zero;
            Motor.ScriptedSprint = false;
        }

        // ---------------------------------------------------------------- navigation

        /// <summary>
        /// A point on the NavMesh near <paramref name="target"/> that has a complete path from the player, trying
        /// rings around it so closed doors and walls do not pick the far side. Returns false if none is found.
        /// </summary>
        public bool TryReachablePoint(Vector3 target, float searchRadius, out Vector3 point, out float pathLength, bool compareDoorSides = false)
        {
            point = target;
            pathLength = float.MaxValue;
            if (!OwnFloor(out NavMeshHit start))
                return false;

            float[] radii = { 0f, 0.8f, 1.5f, 2.5f, searchRadius };
            foreach (float radius in radii)
            {
                int samples = radius <= 0f ? 1 : 8;
                for (int i = 0; i < samples; i++)
                {
                    float angle = i * Mathf.PI * 2f / samples;
                    Vector3 probe = target + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, path) ||
                        path.status != NavMeshPathStatus.PathComplete)
                        continue;
                    float length = PathLength(path);
                    if (length < pathLength)
                    {
                        pathLength = length;
                        point = hit.position;
                    }
                }
                // The nearest polygon to a closed door can be on the far side of a complete loop.
                // Sample both faces before choosing which side to approach.
                if (pathLength < float.MaxValue && (!compareDoorSides || radius >= 0.8f))
                    return true;
            }
            return false;
        }

        /// <summary>Walks to <paramref name="target"/> along the NavMesh, fighting threats on the way.</summary>
        public IEnumerator MoveTo(Vector3 target, float arriveRadius, float timeout, bool sprint, E2EResult result,
            Func<bool> done = null)
        {
            result.Reset();
            float end = Time.time + timeout;
            Vector3[] corners = null;
            int corner = 0;
            float nextPlan = 0f;
            Vector3 lastProgressPosition = Position;
            float lastProgressTime = Time.time;
            bool unstickTried = false;

            while (true)
            {
                if (!Alive)
                {
                    result.Reason = "player is dead";
                    break;
                }
                if (done != null && done())
                {
                    result.Ok = true;
                    break;
                }
                Vector3 offset = target - Position;
                if (Flat(offset) <= arriveRadius && Mathf.Abs(offset.y) < 1.8f)
                {
                    result.Ok = true;
                    break;
                }
                if (Time.time > end)
                {
                    result.Reason = $"timeout after {timeout:F0}s walking to {target:F1}, at {Position:F1}";
                    break;
                }

                NpcBrain threat = CombatEnabled ? FindThreat() : null;
                if (threat)
                {
                    yield return Fight(threat);
                    nextPlan = 0f;
                    lastProgressPosition = Position;
                    lastProgressTime = Time.time;
                    continue;
                }
                MaybeUseKit();

                if (Time.time >= nextPlan)
                {
                    corners = Plan(target);
                    corner = 0;
                    nextPlan = Time.time + 0.5f;
                }

                Vector3 steer = target;
                if (corners != null && corners.Length > 0)
                {
                    while (corner < corners.Length - 1 && Flat(corners[corner] - Position) < 0.45f)
                        corner++;
                    steer = corners[corner];
                }
                Vector3 direction = steer - Position;
                direction.y = 0f;
                if (direction.sqrMagnitude < 0.0025f)
                {
                    direction = target - Position;
                    direction.y = 0f;
                }
                Look(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 12f);
                Motor.ScriptedMove = Vector2.up;
                Motor.ScriptedSprint = sprint || LongQuietWay(target);

                if ((Position - lastProgressPosition).sqrMagnitude > 0.35f * 0.35f)
                {
                    lastProgressPosition = Position;
                    lastProgressTime = Time.time;
                    unstickTried = false;
                }
                else if (Time.time - lastProgressTime > 0.3f && TryStepAround(direction, out Vector3 around))
                {
                    // An enemy stands in the way. A person goes round it instead of pushing on.
                    for (float t = 0f; t < 0.4f && Alive; t += Time.deltaTime)
                    {
                        Look(Mathf.Atan2(around.x, around.z) * Mathf.Rad2Deg, 12f);
                        Motor.ScriptedMove = Vector2.up;
                        Motor.ScriptedSprint = true;
                        yield return null;
                    }
                    nextPlan = 0f;
                }
                else if (!unstickTried && Time.time - lastProgressTime > 1.5f)
                {
                    // A person would hop and sidestep around a snag.
                    unstickTried = true;
                    StuckEvents++;
                    report.Info($"held up at {Position:F2} on the way to {target:F2}, hops aside");
                    Motor.RequestScriptedJump();
                    float side = (StuckEvents & 1) == 0 ? 1f : -1f;
                    for (float t = 0f; t < 0.5f && Alive; t += Time.deltaTime) // time stands still after a defeat
                    {
                        Motor.ScriptedMove = new Vector2(side, 0.3f);
                        yield return null;
                    }
                    nextPlan = 0f;
                }
                else if (Time.time - lastProgressTime > 6f)
                {
                    if (NeverTeleport)
                    {
                        result.Reason = $"boxed in at {Position:F1}";
                        break;
                    }
                    Vector3 to = corners != null && corners.Length > 0 ? corners[Mathf.Min(corner + 1, corners.Length - 1)] : target;
                    report.Intervention(E2EEvidence.Artificial,
                        $"teleport from {Position:F1} to {to:F1} after 6 s without progress");
                    Teleports++;
                    Motor.Teleport(to + Vector3.up * 0.1f, Camera.CameraTarget.eulerAngles.y);
                    lastProgressPosition = Position;
                    lastProgressTime = Time.time;
                    unstickTried = false;
                    nextPlan = 0f;
                }
                yield return null;
            }
            Stop();
        }

        // The free direction nearest to the wanted one, only while an enemy's body blocks that one.
        private bool TryStepAround(Vector3 wanted, out Vector3 around)
        {
            const float Reach = 1.6f, Bodies = 0.85f;
            around = default;
            wanted = Vector3.ProjectOnPlane(wanted, Vector3.up).normalized;
            NpcBrain[] all = UnityEngine.Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
            bool Blocked(Vector3 way)
            {
                foreach (NpcBrain npc in all)
                {
                    if (!npc || npc.IsDead || !npc.isActiveAndEnabled) continue;
                    Vector3 to = npc.transform.position - Position;
                    if (Mathf.Abs(to.y) > 1.8f) continue;
                    to.y = 0f;
                    float along = Mathf.Min(Vector3.Dot(to, way), Reach);
                    if (along > 0.05f && (to - way * along).magnitude < Bodies) return true;
                }
                return false;
            }
            if (wanted == Vector3.zero || !Blocked(wanted) ||
                !NavMesh.SamplePosition(Position, out NavMeshHit start, 1f, NavMesh.AllAreas))
                return false;
            for (int i = 1; i <= 24; i++)
            {
                Vector3 way = Quaternion.AngleAxis((i + 1) / 2 * 15f * ((i & 1) == 0 ? 1f : -1f), Vector3.up) * wanted;
                if (Blocked(way) || NavMesh.Raycast(start.position, start.position + way * Reach, out _, NavMesh.AllAreas)) continue;
                around = way;
                return true;
            }
            return false;
        }

        // The mesh the player stands on. A wide search favours a surface straight above over the closer step beside it: on
        // the edge of the Awakening stairs that was the next flight, 1.6 m higher and without a way on, so the bot turned
        // round for ever. Widens step by step, as NpcApproach does for the enemies.
        private bool OwnFloor(out NavMeshHit floor)
        {
            for (float reach = 0.5f; ; reach *= 2f)
                if (NavMesh.SamplePosition(Position, out floor, reach, NavMesh.AllAreas)) return true;
                else if (reach >= 2f) return false;
        }

        private Vector3[] Plan(Vector3 target)
        {
            if (!OwnFloor(out NavMeshHit start) ||
                !NavMesh.SamplePosition(target, out NavMeshHit goal, 3f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(start.position, goal.position, NavMesh.AllAreas, path))
                return null;
            return path.corners;
        }

        // ---------------------------------------------------------------- interaction

        /// <summary>
        /// The floor in front of a cabinet, before the part that opens. <see cref="OpenableContainer.InteractPosition"/>
        /// is measured from the pivot, which for a drawer is its back: the open drawer itself stands there.
        /// </summary>
        public static Vector3 InFrontOf(OpenableContainer box)
        {
            Transform unit = box.transform.parent ? box.transform.parent : box.transform;
            Vector3 across = Vector3.ProjectOnPlane(box.transform.position - unit.position, box.Outward);
            across.y = 0f;
            return unit.position + across * 0.5f + box.Outward * 1.25f;
        }

        /// <summary>
        /// Walks up to an interactable, looks at it and uses it through <see cref="Interactor"/>, which applies the
        /// real range and line-of-sight rules. The Hold E timing is skipped.
        /// </summary>
        public IEnumerator Interact(IInteractable target, Collider body, E2EResult result, bool allowArtificial = true,
            Func<IEnumerator> deviceInteraction = null)
        {
            result.Reset();
            CountBeforeInteract = -1;
            var walk = new E2EResult();
            for (int attempt = 0; attempt < 3 && !result.Ok; attempt++)
            {
                // A cabinet is used from its front. The walkable place nearest to its middle can be behind it, or on top.
                // A drawer opened from the side would stand in the way, so the player is in front of it before that.
                OpenableContainer box = target as OpenableContainer;
                if (!box) box = OpenableContainer.Of(target as Pickup);
                float arrive = box ? 0.35f : attempt == 0 ? 1.6f : 0.9f;
                Vector3 goal = box ? InFrontOf(box) : body.bounds.center;
                if (!TryReachablePoint(goal, 3f, out Vector3 stand, out _, target is Door))
                {
                    result.Reason = $"no reachable point near {body.name}";
                    break;
                }
                yield return MoveTo(stand, arrive, 60f, false, walk);
                if (!walk.Ok)
                {
                    result.Reason = walk.Reason;
                    break;
                }

                Vector3 aimPoint = attempt == 1 ? body.ClosestPoint(Eye) : body.bounds.center;
                for (int frame = 0; frame < 10; frame++)
                {
                    AimAt(aimPoint);
                    yield return null;
                }

                // The inside of an open drawer hands out what lies in it, so looking there is looking at the loot.
                IInteractable aimed = Interactor.GetTarget();
                if (ReferenceEquals(aimed, target) || box && box.IsOpen && ReferenceEquals(aimed, box) && target is Pickup inside && box.Prompt == inside.Prompt)
                {
                    if (deviceInteraction != null)
                    {
                        yield return deviceInteraction();
                        result.Ok = !body.gameObject.activeSelf;
                        result.Reason = result.Ok ? "" : "device interaction did not consume " + body.name;
                        yield break;
                    }
                    if (target is Pickup pickup && !allowArtificial &&
                        pickup.Config.ItemKind is Config.PickupConfig.Kind.Ammo or Config.PickupConfig.Kind.HealthKit or Config.PickupConfig.Kind.Bottle)
                        CountBeforeInteract = SupplyCount(pickup.Config.ItemKind);
                    report.Intervention(E2EEvidence.InputBypass, "interact through Interactor (Hold E timing skipped)");
                    result.Ok = Interactor.TryInteract();
                    if (!result.Ok)
                    {
                        result.Reason = $"{body.name} refused: '{target.Prompt}'";
                        yield break;
                    }
                }
            }

            if (!result.Ok && allowArtificial && Alive)
            {
                report.Issue("interact aim", $"could not target {body.name} with the camera ray from {Position:F1}");
                report.Intervention(E2EEvidence.Artificial, $"direct TryInteract on {body.name}");
                result.Ok = target.TryInteract(Inventory);
                result.Reason = result.Ok ? "" : $"{body.name} refused direct use: '{target.Prompt}'";
            }
            if (!result.Ok && result.Reason.Length == 0)
                result.Reason = $"crosshair never found it: at {Position:F2}, sees {(Interactor.Aimed.collider ? Interactor.Aimed.collider.name : "nothing")}, " +
                                $"recoil {Camera.Recoil:F2}, window focus {Application.isFocused}";
            Stop();
        }

        /// <summary>Turns the camera so its centre ray passes through <paramref name="point"/>.</summary>
        public void AimAt(Vector3 point)
        {
            Transform view = UnityEngine.Camera.main ? UnityEngine.Camera.main.transform : Camera.CameraTarget;
            Vector3 direction = point - view.position;
            if (direction.sqrMagnitude < 0.0001f)
                return;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            Look(yaw, pitch);
        }

        // ---------------------------------------------------------------- combat

        /// <summary>The closest enemy that is coming for the player (or very close) and can be shot.</summary>
        public NpcBrain FindThreat()
        {
            if (Time.time - npcCacheTime > 0.5f || npcCacheTime < 0f)
            {
                npcCache = UnityEngine.Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
                npcCacheTime = Time.time;
            }
            NpcBrain best = null;
            float bestDistance = float.MaxValue;
            foreach (NpcBrain npc in npcCache)
            {
                if (!IsThreat(npc))
                    continue;
                float distance = Vector3.Distance(npc.transform.position, Position);
                if (distance < bestDistance)
                {
                    best = npc;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private bool IsThreat(NpcBrain npc)
        {
            if (!npc || npc.IsDead || !npc.isActiveAndEnabled)
                return false;
            float distance = Vector3.Distance(npc.transform.position, Position);
            bool hostile = npc.State is NpcState.Chase or NpcState.Attack;
            if (MeleeOnly)
                return hostile && distance <= MeleeThreatRange && HasLineOfFire(npc);
            if (!Inventory.HasWeapon || Inventory.Ammo == 0)
                return false;
            return distance <= ThreatRange && (hostile || distance <= CloseThreatRange) && HasLineOfFire(npc);
        }

        private bool HasLineOfFire(NpcBrain npc)
        {
            Collider body = npc.GetComponent<Collider>();
            Transform view = UnityEngine.Camera.main ? UnityEngine.Camera.main.transform : Camera.CameraTarget;
            Vector3 from = view.position;
            Vector3 to = body ? body.bounds.center : npc.transform.position + Vector3.up;
            Vector3 direction = to - from;
            int count = Physics.RaycastNonAlloc(from, direction.normalized, hits, direction.magnitude + 0.5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Transform first = null;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(Player.transform) || hits[i].distance >= nearest)
                    continue;
                nearest = hits[i].distance;
                first = hits[i].collider.transform;
            }
            return first && first.IsChildOf(npc.transform);
        }

        /// <summary>Stands and shoots the enemy until it dies, stops being a threat, or ammo runs out.</summary>
        public IEnumerator Fight(NpcBrain npc)
        {
            Stop();
            if (MeleeOnly)
            {
                yield return MeleeFight(npc);
                yield break;
            }
            Collider body = npc.GetComponent<Collider>();
            // Let the third-person camera finish turning from the previous target before the first shot.
            // Recoil, line of sight, cooldown and all damage are still handled by the game.
            for (int frame = 0; frame < 4 && npc && !npc.IsDead && Alive; frame++)
            {
                AimAt(body.bounds.center);
                yield return null;
            }
            float end = Time.time + 12f, nextShot = Time.time + ReactionSeconds;
            while (Time.time < end && npc && !npc.IsDead && Alive && IsThreat(npc))
            {
                MaybeUseKit();
                AimAt(body.bounds.center);
                if (BackAway) Motor.ScriptedMove = Flat(npc.transform.position - Position) < 5f ? Vector2.down : Vector2.zero;
                yield return null;
                if (!npc || npc.IsDead || !Alive)
                    break;
                AimAt(body.bounds.center);
                if (Inventory.Loaded == 0 && !Weapon.IsReloading && Weapon.TryReload())
                    report.Intervention(E2EEvidence.InputBypass, "reload through Weapon.TryReload (R skipped)");
                bool ready = Time.time >= nextShot && !Weapon.IsReloading && HasLineOfFire(npc);
                if (ready && MissRate > 0f && UnityEngine.Random.value < MissRate)
                {
                    // Past the shoulder. The camera needs a few frames to follow before the shot leaves.
                    Vector3 past = body.bounds.center + Vector3.Cross(Vector3.up, (body.bounds.center - Position).normalized) * 1.4f + Vector3.up * 0.5f;
                    for (int frame = 0; frame < 3; frame++)
                    {
                        AimAt(past);
                        yield return null;
                    }
                }
                if (ready && Weapon.TryFire())
                {
                    nextShot = Time.time + ShotInterval;
                    Shots++;
                    report.Intervention(E2EEvidence.InputBypass, "fire through Weapon.TryFire (LMB skipped)");
                }
            }
            if (BackAway) Stop();
            if (npc && npc.IsDead)
            {
                Kills++;
                // Top off between fights when there is less than half a magazine left.
                if (Inventory.Loaded * 2 < Inventory.MagazineCapacity && Weapon.TryReload())
                    report.Intervention(E2EEvidence.InputBypass, "tactical reload through Weapon.TryReload (R skipped)");
            }
        }

        /// <summary>Holds a position, fighting anything that comes, until <paramref name="until"/> is true.</summary>
        public IEnumerator Hold(Vector3 point, Func<bool> until, float timeout)
        {
            float end = Time.time + timeout;
            float lookYaw = Camera.CameraTarget.eulerAngles.y;
            while (!until() && Time.time < end && Alive)
            {
                NpcBrain threat = CombatEnabled ? FindThreat() : null;
                if (threat)
                {
                    yield return Fight(threat);
                    continue;
                }
                MaybeUseKit();
                Vector3 offset = point - Position;
                offset.y = 0f;
                if (offset.magnitude > 2.5f)
                {
                    Look(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 12f);
                    Motor.ScriptedMove = Vector2.up;
                }
                else
                {
                    // Scan around, as a player watching every approach would.
                    Stop();
                    lookYaw += 90f * Time.deltaTime;
                    Look(lookYaw, 8f);
                }
                yield return null;
            }
            Stop();
        }

        internal void MaybeUseKit()
        {
            if (UseKits && Health.Current <= KitHealthThreshold && Inventory.HealthKits > 0 && Inventory.TryUseKit(Health))
                report.Intervention(E2EEvidence.InputBypass, "use health kit through Inventory.TryUseKit (H skipped)");
        }

        // ---------------------------------------------------------------- helpers

        public static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        public static float PathLength(NavMeshPath navPath)
        {
            float length = 0f;
            Vector3[] points = navPath.corners;
            for (int i = 1; i < points.Length; i++)
                length += Vector3.Distance(points[i - 1], points[i]);
            return length;
        }

        public static string Describe(Health health, Inventory inventory)
        {
            if (!health || !inventory)
                return "no player";
            var items = new List<string>(inventory.QuestItems);
            items.Sort(StringComparer.Ordinal);
            return $"hp={health.Current} ammo={inventory.Ammo} loaded={inventory.Loaded} kits={inventory.HealthKits} bottles={inventory.Bottles} " +
                   $"weapon={inventory.HasWeapon} axe={inventory.HasAxe} equipped={inventory.Equipped} items=[{string.Join(",", items)}]";
        }

        public static string Describe(Game.PlayerSnapshot snapshot)
        {
            if (snapshot == null)
                return "none";
            var items = new List<string>(snapshot.QuestItems);
            items.Sort(StringComparer.Ordinal);
            return $"hp={snapshot.Health} ammo={snapshot.Ammo} loaded={snapshot.Loaded} kits={snapshot.HealthKits} bottles={snapshot.Bottles} " +
                   $"weapon={snapshot.HasWeapon} axe={snapshot.HasAxe} equipped={snapshot.Equipped} items=[{string.Join(",", items)}]";
        }
    }
}
#endif
