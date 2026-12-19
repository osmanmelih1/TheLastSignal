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
        public bool UseKits { get; set; } = true;
        public int Shots { get; set; }
        public int Hits { get; set; }
        public int Kills { get; set; }
        public int StuckEvents { get; set; }
        public int Teleports { get; set; }
        /// <summary>Supply count on the interaction frame, after any combat on the way.</summary>
        public int CountBeforeInteract { get; private set; }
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
        public bool TryReachablePoint(Vector3 target, float searchRadius, out Vector3 point, out float pathLength)
        {
            point = target;
            pathLength = float.MaxValue;
            if (!NavMesh.SamplePosition(Position, out NavMeshHit start, 2f, NavMesh.AllAreas))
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
                if (pathLength < float.MaxValue)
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
                Camera.SetLook(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 12f);
                Motor.ScriptedMove = Vector2.up;
                Motor.ScriptedSprint = sprint;

                if ((Position - lastProgressPosition).sqrMagnitude > 0.35f * 0.35f)
                {
                    lastProgressPosition = Position;
                    lastProgressTime = Time.time;
                    unstickTried = false;
                }
                else if (!unstickTried && Time.time - lastProgressTime > 1.5f)
                {
                    // A person would hop and sidestep around a snag.
                    unstickTried = true;
                    StuckEvents++;
                    Motor.RequestScriptedJump();
                    float side = (StuckEvents & 1) == 0 ? 1f : -1f;
                    for (float t = 0f; t < 0.5f; t += Time.deltaTime)
                    {
                        Motor.ScriptedMove = new Vector2(side, 0.3f);
                        yield return null;
                    }
                    nextPlan = 0f;
                }
                else if (Time.time - lastProgressTime > 6f)
                {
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

        private Vector3[] Plan(Vector3 target)
        {
            if (!NavMesh.SamplePosition(Position, out NavMeshHit start, 2f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(target, out NavMeshHit goal, 3f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(start.position, goal.position, NavMesh.AllAreas, path))
                return null;
            return path.corners;
        }

        // ---------------------------------------------------------------- interaction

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
                float arrive = attempt == 0 ? 1.6f : 0.9f;
                if (!TryReachablePoint(body.bounds.center, 3f, out Vector3 stand, out _))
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

                if (ReferenceEquals(Interactor.GetTarget(), target))
                {
                    if (deviceInteraction != null)
                    {
                        yield return deviceInteraction();
                        result.Ok = !body.gameObject.activeSelf;
                        result.Reason = result.Ok ? "" : "device interaction did not consume " + body.name;
                        yield break;
                    }
                    if (target is Pickup pickup && !allowArtificial)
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
            Camera.SetLook(yaw, pitch);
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
            if (!npc || npc.IsDead || !npc.isActiveAndEnabled || !Inventory.HasWeapon || Inventory.Ammo == 0)
                return false;
            float distance = Vector3.Distance(npc.transform.position, Position);
            bool hostile = npc.State is NpcState.Chase or NpcState.Attack;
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
            Collider body = npc.GetComponent<Collider>();
            float end = Time.time + 12f;
            while (Time.time < end && npc && !npc.IsDead && Alive && IsThreat(npc))
            {
                MaybeUseKit();
                AimAt(body.bounds.center);
                yield return null;
                if (!npc || npc.IsDead || !Alive)
                    break;
                AimAt(body.bounds.center);
                if (HasLineOfFire(npc) && Weapon.TryFire())
                {
                    Shots++;
                    report.Intervention(E2EEvidence.InputBypass, "fire through Weapon.TryFire (LMB skipped)");
                }
            }
            if (npc && npc.IsDead)
                Kills++;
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
                    Camera.SetLook(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 12f);
                    Motor.ScriptedMove = Vector2.up;
                }
                else
                {
                    // Scan around, as a player watching every approach would.
                    Stop();
                    lookYaw += 90f * Time.deltaTime;
                    Camera.SetLook(lookYaw, 8f);
                }
                yield return null;
            }
            Stop();
        }

        private void MaybeUseKit()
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
            return $"hp={health.Current} ammo={inventory.Ammo} kits={inventory.HealthKits} bottles={inventory.Bottles} " +
                   $"weapon={inventory.HasWeapon} items=[{string.Join(",", items)}]";
        }

        public static string Describe(Game.PlayerSnapshot snapshot)
        {
            if (snapshot == null)
                return "none";
            var items = new List<string>(snapshot.QuestItems);
            items.Sort(StringComparer.Ordinal);
            return $"hp={snapshot.Health} ammo={snapshot.Ammo} kits={snapshot.HealthKits} bottles={snapshot.Bottles} " +
                   $"weapon={snapshot.HasWeapon} items=[{string.Join(",", items)}]";
        }
    }
}
#endif
