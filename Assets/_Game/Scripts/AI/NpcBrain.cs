using System;
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    /// <summary>States shared by NPC types. Each brain uses the subset it needs.</summary>
    public enum NpcState
    {
        Patrol,
        Listen,
        Investigate,
        Chase,
        Attack,
        Search,
        Dead
    }

    public enum MeleePhase { Ready, Windup, Recovery }

    /// <summary>
    /// Shared NPC finite state machine plumbing: sensing each frame, NavMesh movement, stuck recovery,
    /// single-hit attacks and death. Subclasses decide transitions in <see cref="Think"/>.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health), typeof(VisionSensor))]
    [RequireComponent(typeof(HearingSensor))]
    public abstract class NpcBrain : MonoBehaviour, INpcAnimationSource
    {
        [SerializeField] protected NpcConfig config;
        [SerializeField] protected PatrolRoute patrolRoute;
        [Tooltip("Leave empty to use the Health on the object tagged Player.")]
        [SerializeField] protected Health target;
        [Tooltip("Child that topples on death. Leave empty to skip the effect. Skipped when the AgentAnimationDriver drives a Dead bool.")]
        [SerializeField] protected Transform visual;

        [Tooltip("Simultaneous melee windups against the same target. Use the same value on both types. 0 disables the limit.")]
        [SerializeField, Min(0)] private int maxConcurrentWindups = 2;

        [Tooltip("How long a sound holds attention before a different one that is not louder may take over.")]
        [SerializeField, Min(0f)] protected float focusSeconds = 1f;

        [Tooltip("Extra space in meters for local avoidance only. Does not enlarge the collider or attack range.")]
        [SerializeField, Range(0f, 0.25f)] private float avoidancePadding = 0.16f;

        private const float NavMeshSnapDistance = 2f;
        private const float DoorRoom = 10f;
        // Scene residents and all wave sources share the chapter budget. OnEnable runs
        // synchronously during Instantiate, before the next entry can claim a slot.
        private static readonly HashSet<NpcBrain> active = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActive() => active.Clear();

        internal static IReadOnlyCollection<NpcBrain> Active => active;

        public static int CountActiveIn(UnityEngine.SceneManagement.Scene scene)
        {
            int count = 0;
            foreach (NpcBrain npc in active)
                if (npc && npc.gameObject.scene == scene)
                    count++;
            return count;
        }

        private const float MaxMeleeHeight = 1.25f;
        private NpcApproach approach;
        private const float StillSpeedSqr = 0.04f;

        protected NavMeshAgent agent;
        protected Health health;
        protected VisionSensor vision;
        protected HearingSensor hearing;
        private Collider targetBody;

        protected int patrolIndex;
        /// <summary>When set, the next Patrol entry continues to the following waypoint instead of the closest.</summary>
        protected bool resumeNextWaypoint;
        protected bool waiting;
        protected float waitUntil;
        private float stuckTimer;
        private float nextRepathTime;
        /// <summary>Last time the target was seen, or for hearing-led brains, last accepted sound cue.</summary>
        protected float lastCueTime = float.NegativeInfinity;
        private float searchEndTime;
        // How the target moved when it was last in sight, and where that was. Never read from a hidden target.
        private Vector3 seenVelocity, seenAt;
        private bool sawTarget;
        // The sound this NPC is walking to.
        private SoundEvent followed;
        private bool following;
        private const float ClearerBy = 0.1f, RunningSpeed = 0.5f;
        private float nextAttackTime;
        private float attackHitTime;
        private float recoverUntil;
        private bool attackPending;
        private Vector3? pendingHitOrigin;
        private bool started, resume, falling;
        private Vector3 post;
        private float asleepSince;
        private (Vector3 position, Quaternion rotation) fallen;
        private string stateKey;

        /// <summary>Set by the wave that spawned this NPC. Only enemies placed in the chapter are remembered as fallen.</summary>
        internal bool IsReinforcement { get; set; }

        /// <summary>Cooldown continues even when movement resumes after a swing.</summary>
        public MeleePhase AttackPhase => attackPending ? MeleePhase.Windup :
            Time.time < nextAttackTime ? MeleePhase.Recovery : MeleePhase.Ready;
        public uint AttackSequence { get; private set; }

        public NpcState State { get; private set; }
        public bool CanSeeTarget { get; private set; }
        public Vector3 LastKnownPosition { get; protected set; }
        public Vector3 InvestigatePoint { get; protected set; }
        public Health Target => target;
        public NpcConfig Config => config;
        public bool IsDead => State == NpcState.Dead;
        /// <summary>True in the second row around a target that has no free side left. It stands on purpose, it is not stuck.</summary>
        public bool WaitsForRoom => State == NpcState.Chase && approach.InSecondRow;
        /// <summary>True while it keeps out of sight after being hit from a place it cannot get to.</summary>
        public bool TakesCover => coverUntil > 0f;
        /// <summary>This NPC's own body, the part that falls over on death.</summary>
        public Transform Visual => visual;
        public bool IsListening => State == NpcState.Listen;
        public float ReferenceSpeed => config ? config.ChaseSpeed : 1f;

        public event Action<NpcState, NpcState> StateChanged;
        public event Action AttackStarted;
        /// <summary>Raised once per attack when its windup ends. True when the hit damaged the target.</summary>
        public event Action<bool> AttackResolved;

        /// <summary>
        /// Sets the patrol route of an NPC spawned at runtime. Call it before the NPC's first Start, for example right
        /// after Instantiate; a later call takes effect at the next Patrol entry.
        /// </summary>
        public void AssignPatrolRoute(PatrolRoute route) => patrolRoute = route;

        /// <summary>Whether a heard sound keeps a chase alive while the target is out of sight.</summary>
        protected virtual bool SoundSustainsChase => false;

        protected virtual void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            approach = new NpcApproach(this, agent);
            health = GetComponent<Health>();
            vision = GetComponent<VisionSensor>();
            hearing = GetComponent<HearingSensor>();
            // A copied NPC can still point at the body it was copied from. It would then stay standing when it dies
            // and knock the other one over instead.
            if (visual && (visual == transform || !visual.IsChildOf(transform)))
            {
                Debug.LogWarning($"{name} pointed at the body of {visual.root.name}/{visual.parent?.name}. Using its own Visual.", this);
                visual = transform.Find("Visual");
            }
            if (!config)
            {
                Debug.LogError($"{GetType().Name} requires an NpcConfig.", this);
                enabled = false;
                return;
            }

            if (!vision.Config)
                vision.Config = config;
            if (!hearing.Config)
                hearing.Config = config;
        }

        protected virtual void OnEnable()
        {
            health.OnDied += HandleDied;
            health.HitFrom += RememberHit;
            if (IsDead)
                return;
            active.Add(this);
            // The chapter was switched off while the player was away: the agent has lost its path.
            resume = started;
        }

        protected virtual void OnDisable()
        {
            attackPending = false;
            health.OnDied -= HandleDied;
            health.HitFrom -= RememberHit;
            pendingHitOrigin = null;
            asleepSince = Time.time;
            active.Remove(this);
            // Switching the chapter off ends the fall early; the body must not be found standing askew.
            if (falling && visual)
                visual.SetPositionAndRotation(fallen.position, fallen.rotation);
            falling = false;
        }

        protected virtual void Start()
        {
            if (!IsReinforcement)
            {
                stateKey = WorldState.KeyOf(this);
                if (WorldState.IsSet(stateKey))
                {
                    // Killed before the player left this chapter; it was loaded again since.
                    gameObject.SetActive(false);
                    return;
                }
            }
            if (!target)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                    target = player.GetComponent<Health>();
            }
            targetBody = target ? target.GetComponent<Collider>() : null;
            // Start runs once, including for agents that are later disabled and re-enabled.
            agent.radius += avoidancePadding;

            // The prefabs keep the agent disabled: an agent enabled while its scene loads is created before the
            // NavMeshSurface adds the scene's NavMesh data and logs "Failed to create agent" in builds.
            if (!agent.enabled || !agent.isOnNavMesh)
            {
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, NavMeshSnapDistance, filter))
                {
                    Debug.LogError($"{name} has no matching NavMesh within {NavMeshSnapDistance} m.", this);
                    enabled = false;
                    return;
                }
                if (!agent.enabled)
                {
                    transform.position = hit.position;
                    agent.enabled = true;
                }
                else
                    agent.Warp(hit.position);

                if (!agent.isOnNavMesh)
                {
                    Debug.LogError($"{name} could not bind to the NavMesh.", this);
                    enabled = false;
                    return;
                }
            }

            if (!target)
                Debug.LogWarning($"{name} has no target. It will patrol and react to sounds only.", this);
            started = true;
            post = transform.position;
            Enter(NpcState.Patrol, true);
        }

        private void Resume()
        {
            resume = false;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, NavMeshSnapDistance, filter))
                agent.Warp(hit.position);
            if (!agent.isOnNavMesh) return;
            LeaveDoor(Time.time - asleepSince);
            Enter(NpcState.Patrol, true);
        }

        // Whoever chased the player to a chapter door stood right behind it when the chapter was switched off. After a trip
        // three or four of them were a wall across the doorway that nobody could walk through. The chapter wakes behind its
        // closed door, so meanwhile they have gone back the way they came, at the pace of a patrol.
        private void LeaveDoor(float secondsAway)
        {
            ChapterScene chapter = ChapterScene.Find(gameObject.scene.name);
            if (!chapter || !AtDoor(chapter.Entrance) && !(chapter.Exit && AtDoor(chapter.Exit.Door))) return;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            var way = new NavMeshPath();
            if (!NavMesh.CalculatePath(transform.position, post, filter, way) || way.status != NavMeshPathStatus.PathComplete) return;
            float left = Mathf.Max(DoorRoom, config.PatrolSpeed * secondsAway);
            Vector3 place = transform.position;
            foreach (Vector3 corner in way.corners)
            {
                float length = Vector3.Distance(place, corner);
                place = Vector3.MoveTowards(place, corner, left);
                left -= length;
                if (left <= 0f) break;
            }
            agent.Warp(place);
        }

        private bool AtDoor(PassageDoor door) =>
            door && (door.transform.position - transform.position).sqrMagnitude < DoorRoom * DoorRoom;

        private void RememberHit(Vector3 origin) => pendingHitOrigin = origin;

        protected virtual void Update()
        {
            if (resume && !IsDead)
                Resume();
            if (IsDead || !agent.isOnNavMesh || Time.deltaTime <= 0f)
                return;

            bool targetAlive = target && target.isActiveAndEnabled && !target.IsDead;
            CanSeeTarget = targetAlive && vision.CanSee(target.transform, TargetPoint);
            if (CanSeeTarget)
            {
                lastCueTime = Time.time;
                RememberSight(target.transform.position);
            }
            sawTarget = CanSeeTarget;

            bool heard = hearing.TryConsume(out SoundEvent sound);
            if (TakesCover)
            {
                pendingHitOrigin = null;
                UpdateCover(targetAlive);
                return;
            }
            // Resolve after this frame's sight check. Never interrupt a melee windup or
            // refresh a hidden target from its Transform. A normal sound can redirect later.
            if (pendingHitOrigin is Vector3 origin)
            {
                pendingHitOrigin = null;
                if (!CanSeeTarget)
                {
                    LastKnownPosition = origin;
                    lastCueTime = Time.time;
                    if (State != NpcState.Attack)
                    {
                        Investigate(origin);
                        return;
                    }
                }
                else if (State == NpcState.Chase && heldBack >= HeldBackSeconds && TakeCover())
                    return;
            }
            Think(targetAlive, heard, sound);
        }

        private void RememberSight(Vector3 position)
        {
            Vector3 velocity = sawTarget ? (position - seenAt) / Time.deltaTime : Vector3.zero;
            velocity.y = 0f;
            // A teleport is not a direction.
            seenVelocity = !sawTarget || velocity.sqrMagnitude > 200f ? Vector3.zero
                : Vector3.Lerp(seenVelocity, velocity, 1f - Mathf.Exp(-10f * Time.deltaTime));
            LastKnownPosition = seenAt = position;
        }

        /// <summary>Decides this frame's transitions. <paramref name="heard"/> is true when a sound reached the NPC.</summary>
        protected abstract void Think(bool targetAlive, bool heard, SoundEvent sound);

        private Vector3 TargetPoint => targetBody ? targetBody.bounds.center : target.transform.position + Vector3.up;

        protected void Enter(NpcState next, bool force = false)
        {
            if (IsDead || (!force && next == State))
                return;

            NpcState previous = State;
            State = next;
            attackPending = false;
            waiting = false;
            stuckTimer = heldBack = coverUntil = 0f;
            approach.Reset();
            agent.stoppingDistance = 0f;
            OnEnter(next);
            StateChanged?.Invoke(previous, next);
        }

        /// <summary>Sets up movement for a new state. Override to add states, and call the base for shared ones.</summary>
        protected virtual void OnEnter(NpcState state)
        {
            switch (state)
            {
                case NpcState.Patrol:
                    agent.speed = config.PatrolSpeed;
                    if (patrolRoute && patrolRoute.Count > 0)
                    {
                        patrolIndex = resumeNextWaypoint ? patrolIndex + 1 : patrolRoute.ClosestIndex(transform.position);
                        MoveToPatrolPoint();
                    }
                    else
                        Stop();
                    resumeNextWaypoint = false;
                    break;
                case NpcState.Investigate:
                    agent.speed = config.InvestigateSpeed;
                    if (!MoveTo(InvestigatePoint, NpcApproach.EdgeRadius))
                        waiting = BeginWait(config.InvestigateWaitTime);
                    break;
                case NpcState.Chase:
                    agent.speed = config.ChaseSpeed;
                    Stop();
                    nextRepathTime = 0f;
                    break;
                case NpcState.Attack:
                    Stop();
                    // ResetPath alone still lets a sprinting agent coast into the player during windup.
                    agent.velocity = Vector3.zero;
                    break;
                case NpcState.Search:
                    agent.speed = config.InvestigateSpeed;
                    // The clock starts at the place itself, so a long way there does not use up the search.
                    searchEndTime = float.PositiveInfinity;
                    if (!MoveTo(LastKnownPosition, NpcApproach.EdgeRadius))
                        BeginSearch();
                    break;
            }
        }

        /// <summary>Walks to a heard sound and keeps to it, see <see cref="TurnsTo"/>.</summary>
        protected void Investigate(SoundEvent sound)
        {
            Investigate(sound.Position);
            followed = sound;
            following = true;
        }

        /// <summary>How clearly a sound is heard from here: 1 at its source, 0 at the edge of its reach.</summary>
        private float Clarity(SoundEvent sound)
        {
            float reach = sound.Radius * config.HearingMultiplier;
            return reach <= 0f ? 0f : 1f - Vector3.Distance(sound.Position, transform.position) / reach;
        }

        /// <summary>
        /// Whether a sound may call an NPC away from the one it is walking to. A louder one always does, and so does the
        /// next noise of the same source, for example the steps of somebody walking away. Anything else has to come after
        /// <see cref="focusSeconds"/> and be heard more clearly from here, so equal noises on two sides cannot keep it
        /// turning round. On arrival every sound counts again.
        /// </summary>
        protected bool TurnsTo(SoundEvent sound)
        {
            if (State != NpcState.Investigate || waiting || !following || sound.Radius > followed.Radius ||
                sound.Source && sound.Source == followed.Source && sound.Kind == followed.Kind)
                return true;
            return sound.Time - followed.Time >= focusSeconds && Clarity(sound) > Clarity(followed) + ClearerBy;
        }

        protected void Investigate(Vector3 point)
        {
            following = false;
            if (State == NpcState.Investigate && !waiting && agent.hasPath &&
                (InvestigatePoint - point).sqrMagnitude < 0.25f)
                return;

            InvestigatePoint = point;
            if (State != NpcState.Investigate)
            {
                Enter(NpcState.Investigate);
                return;
            }

            // A new sound while investigating redirects without restarting the state.
            waiting = false;
            if (!MoveTo(point, NpcApproach.EdgeRadius))
                waiting = BeginWait(config.InvestigateWaitTime);
        }

        /// <summary>Starts or continues a chase toward a heard position, never the target's live position.</summary>
        protected void ChaseSound(Vector3 point)
        {
            LastKnownPosition = point;
            lastCueTime = Time.time;
            Enter(NpcState.Chase);
        }

        private void MoveToPatrolPoint()
        {
            if (!patrolRoute.TryGetPoint(ref patrolIndex, out Vector3 point) || !MoveTo(point))
                Stop();
        }

        /// <summary>Follows the route. Returns true on the frame the NPC reaches a waypoint or gives up on it.</summary>
        protected bool UpdatePatrol()
        {
            if (!patrolRoute || patrolRoute.Count == 0)
                return false;

            if (waiting)
            {
                if (Time.time < waitUntil)
                    return false;
                waiting = false;
                patrolIndex++;
                MoveToPatrolPoint();
                return false;
            }

            return Arrived() || Stuck();
        }

        protected void WaitAtWaypoint() => waiting = BeginWait(config.PatrolWaitTime);

        /// <summary>Moves to the investigate point. Returns true on the frame the NPC arrives or gives up.</summary>
        protected bool UpdateInvestigateMove() => !waiting && (Arrived() || Stuck());

        protected void UpdateChase(bool targetAlive, bool heard, SoundEvent sound)
        {
            if (!targetAlive)
            {
                Enter(NpcState.Patrol);
                return;
            }

            if (CanSeeTarget)
            {
                if (InAttackRange())
                {
                    Enter(NpcState.Attack);
                    return;
                }
                RepathTo(LastKnownPosition);
                // At the end of its way and still too far off to strike.
                heldBack = !approach.InSecondRow && !agent.pathPending && agent.velocity.sqrMagnitude < StillSpeedSqr &&
                    (agent.isStopped || !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + NpcApproach.CloseEnough)
                    ? heldBack + Time.deltaTime : 0f;
                return;
            }
            heldBack = 0f;

            // Out of sight: only a sound may update where the target is believed to be.
            if (heard)
            {
                LastKnownPosition = sound.Position;
                if (SoundSustainsChase)
                    lastCueTime = Time.time;
            }
            if (Time.time - lastCueTime > config.LoseSightDelay)
            {
                Enter(NpcState.Search);
                return;
            }
            RepathTo(LastKnownPosition);
        }

        protected void UpdateAttack(bool targetAlive)
        {
            // Turning toward a hidden live target would give away movement behind cover.
            if (targetAlive)
                FacePoint(LastKnownPosition);

            if (attackPending)
            {
                // Timed fallback when there is no attack clip or the event is missing.
                if (Time.time >= attackHitTime)
                    ResolveAttack(AttackSequence);
                return;
            }

            if (!targetAlive)
                Enter(NpcState.Patrol);
            else if (Time.time < recoverUntil)
                return;
            else if (!CanSeeTarget || !InAttackRange())
                Enter(NpcState.Chase);
            else if (Time.time >= nextAttackTime && HasAttackSlot())
            {
                attackPending = true;
                AttackSequence++;
                attackHitTime = Time.time + config.AttackWindup;
                AttackStarted?.Invoke();
            }
        }

        // Only a pending strike owns a slot. Resolution, disable and death release it
        // synchronously without a separate queue that could survive a chapter restart.
        private bool HasAttackSlot()
        {
            if (maxConcurrentWindups <= 0)
                return true;
            int occupied = 0;
            foreach (NpcBrain other in active)
                if (other.attackPending && other.target == target && ++occupied >= maxConcurrentWindups)
                    return false;
            return true;
        }

        /// <summary>
        /// A future animation relay can capture the sequence on AttackStarted and submit it at contact.
        /// Early, stale, duplicate, interrupted and paused events cannot deliver a hit.
        /// </summary>
        public void ResolveAttack(uint sequence)
        {
            if (!isActiveAndEnabled || State != NpcState.Attack || !attackPending || sequence != AttackSequence ||
                Time.timeScale <= 0f || Time.time < attackHitTime)
                return;

            attackPending = false;
            nextAttackTime = Time.time + config.AttackCooldown;
            recoverUntil = Time.time + Mathf.Min(config.AttackCooldown, config.AttackWindup * 0.5f);
            bool landed = agent.isOnNavMesh && target && target.isActiveAndEnabled && !target.IsDead &&
                vision.CanSee(target.transform, TargetPoint) && InAttackRange() && target.ApplyDamage(config.AttackDamage);
            AttackResolved?.Invoke(landed);
        }

        private void BeginSearch()
        {
            if (float.IsPositiveInfinity(searchEndTime))
            {
                searchEndTime = Time.time + config.SearchDuration;
                // Run on the way the target was seen running, as far as the floor goes, before looking around.
                if (seenVelocity.sqrMagnitude > RunningSpeed * RunningSpeed && (LastKnownPosition - seenAt).sqrMagnitude < 0.01f)
                {
                    Vector3 ahead = transform.position + seenVelocity.normalized * config.SearchRadius;
                    if (agent.Raycast(ahead, out NavMeshHit edge)) ahead = edge.position;
                    seenVelocity = Vector3.zero;
                    if ((ahead - transform.position).sqrMagnitude > 1f && MoveTo(ahead))
                        return;
                }
            }
            waiting = BeginWait(1f);
        }

        protected void UpdateSearch()
        {
            if (Time.time >= searchEndTime)
            {
                Enter(NpcState.Patrol);
                return;
            }

            if (waiting)
            {
                LookAround();
                if (Time.time < waitUntil)
                    return;
                waiting = false;
                if (!MoveTo(RandomSearchPoint()))
                    waiting = BeginWait(0.5f);
                return;
            }

            if (Arrived() || Stuck())
                BeginSearch();
        }

        private Vector3 RandomSearchPoint()
        {
            Vector2 offset = UnityEngine.Random.insideUnitCircle * config.SearchRadius;
            return LastKnownPosition + new Vector3(offset.x, 0f, offset.y);
        }

        // ---------- hit from a place it cannot get to

        private const float HeldBackSeconds = 0.4f, CoverSeconds = 7f, CoverPause = 2f, CoverBreak = 3f;
        private float heldBack, coverUntil;

        /// <summary>
        /// Somebody in an open chapter door, or on top of something, can shoot at an NPC that cannot reach them. It does
        /// not stand there as a target: it runs to the nearest floor out of sight, waits, and comes back to look. NPCs
        /// never change chapters. The roof is held against waves that press on, so they do not do this.
        /// </summary>
        private bool TakeCover()
        {
            if (!ChapterStreamer.CanTurnBack)
                return false;
            Vector3 seenFrom = TargetPoint + Vector3.up * 0.5f, here = transform.position;
            Vector3 away = Vector3.ProjectOnPlane(here - TargetPoint, Vector3.up).normalized;
            for (float reach = 2.5f; reach <= 20f; reach += 2.5f)
                for (int i = 0; i < 24; i++)
                {
                    // Straight away from the shooter first, then to both sides.
                    float turn = (i + 1) / 2 * 15f * (i % 2 == 0 ? 1f : -1f);
                    Vector3 point = here + Quaternion.Euler(0f, turn, 0f) * away * reach;
                    if (!NavMesh.SamplePosition(point, out NavMeshHit floor, 1.2f, new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask }) ||
                        !Hidden(floor.position + Vector3.up * 0.7f) || !Hidden(floor.position + Vector3.up * config.EyeHeight) ||
                        !MoveTo(floor.position, 0.5f))
                        continue;
                    NpcState before = State;
                    State = NpcState.Investigate;
                    InvestigatePoint = floor.position;
                    following = waiting = attackPending = false;
                    heldBack = 0f;
                    agent.stoppingDistance = 0f;
                    agent.speed = config.ChaseSpeed;
                    coverUntil = Time.time + CoverSeconds;
                    StateChanged?.Invoke(before, State);
                    return true;
                }
            return false;

            bool Hidden(Vector3 point) => Physics.Linecast(seenFrom, point, out RaycastHit wall, config.SightMask, QueryTriggerInteraction.Ignore) &&
                !wall.transform.IsChildOf(transform) && !wall.transform.IsChildOf(target.transform);
        }

        private void UpdateCover(bool targetAlive)
        {
            if (!targetAlive)
            {
                Enter(NpcState.Patrol);
                return;
            }
            // Whoever comes within reach, or up to its cover, is met.
            if (CanSeeTarget && (InAttackRange() || waiting && Vector3.Distance(transform.position, target.transform.position) < CoverBreak))
            {
                Enter(NpcState.Chase);
                return;
            }
            if (!waiting && (Arrived() || Stuck()))
            {
                waiting = BeginWait(CoverPause);
                coverUntil = Mathf.Min(coverUntil, waitUntil);
            }
            if (waiting)
                FacePoint(LastKnownPosition);
            if (Time.time >= coverUntil)
                Enter(NpcState.Search); // back to where the shooter was seen last
        }

        private bool InAttackRange() => CanStrikeFrom(transform.position);

        internal bool CanStrikeFrom(Vector3 feet)
        {
            Vector3 offset = target.transform.position - feet;
            if (Mathf.Abs(offset.y) > MaxMeleeHeight)
                return false;
            offset.y = 0f;
            if (offset.sqrMagnitude > config.AttackRange * config.AttackRange)
                return false;

            // Vision is checked separately. A low wall can clear the eye ray but block a strike.
            Vector3 shoulder = feet + Vector3.up * (config.EyeHeight - 0.3f);
            return Physics.Linecast(shoulder, TargetPoint, out RaycastHit hit, config.SightMask,
                QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(target.transform);
        }

        internal bool HasNearbyPursuer(Vector3 point)
        {
            foreach (NpcBrain other in active)
            {
                if (other == this || other.target != target || other.State is not (NpcState.Chase or NpcState.Attack))
                    continue;
                if ((other.transform.position - point).sqrMagnitude < 36f)
                    return true;
            }
            return false;
        }

        internal bool Occupied(Vector3 slot)
        {
            foreach (NpcBrain other in active)
            {
                if (other == this || other.gameObject.scene != gameObject.scene)
                    continue;
                float clearance = agent.radius + other.agent.radius + 0.12f;
                if ((other.transform.position - slot).sqrMagnitude < clearance * clearance)
                    return true;
                if (other.State == NpcState.Chase && other.approach.HasApproach &&
                    (other.approach.Destination - slot).sqrMagnitude < clearance * clearance)
                    return true;
            }
            return false;
        }

        private void RepathTo(Vector3 point)
        {
            if (Time.time >= nextRepathTime)
            {
                nextRepathTime = Time.time + config.RepathInterval;
                approach.Pursue(point, CanSeeTarget);
            }

            // Hold the accessible edge while the target remains visible. Losing sight
            // still follows the normal memory timer and search/return transitions.
            if (agent.isStopped || (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + NpcApproach.CloseEnough))
                FacePoint(point);
        }

        protected bool MoveTo(Vector3 point, float radius = NavMeshSnapDistance)
        {
            stuckTimer = 0f;
            return approach.MoveTo(point, radius);
        }

        protected void Stop()
        {
            if (!agent.isOnNavMesh)
                return;
            agent.isStopped = true;
            agent.ResetPath();
        }

        protected bool BeginWait(float seconds)
        {
            Stop();
            waitUntil = Time.time + seconds;
            return true;
        }

        private bool Arrived() =>
            !agent.pathPending && agent.remainingDistance <= Mathf.Max(config.ArriveDistance, agent.stoppingDistance);

        /// <summary>True when the path is invalid or the agent has made no progress for the configured time.</summary>
        private bool Stuck()
        {
            if (agent.pathPending)
            {
                stuckTimer = 0f;
                return false;
            }
            if (!agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathInvalid)
                return true;

            stuckTimer = agent.velocity.sqrMagnitude < StillSpeedSqr ? stuckTimer + Time.deltaTime : 0f;
            return stuckTimer >= config.StuckTime;
        }

        protected void FacePoint(Vector3 point)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(direction), agent.angularSpeed * Time.deltaTime);
        }

        protected void LookAround() => transform.Rotate(0f, 90f * Time.deltaTime, 0f);

        private void HandleDied()
        {
            if (IsDead)
                return;

            NpcState previous = State;
            State = NpcState.Dead;
            WorldState.Set(stateKey, true);
            active.Remove(this);
            attackPending = false;
            CanSeeTarget = false;
            Stop();
            agent.enabled = false;
            hearing.enabled = false;
            foreach (Collider part in GetComponentsInChildren<Collider>())
                part.enabled = false;
            // A rigged model with a real death clip plays that; rotating its Visual as well would tip the animated pose
            // over a second time. Everything else, including a rig that has no death clip yet, falls over here.
            bool riggedDeath = TryGetComponent(out AgentAnimationDriver driver) && driver.DrivesDeathPose;
            if (visual && isActiveAndEnabled && !riggedDeath)
                StartCoroutine(Topple());
            if (riggedDeath && isActiveAndEnabled)
                DeathPoseGround.Follow(this, driver.Model);
            StateChanged?.Invoke(previous, NpcState.Dead);
        }

        private const float FallLength = 1.9f, FallSeconds = 0.5f;

        // Falls toward open floor and comes to rest on it, not inside a wall or half below the ground.
        private IEnumerator Topple()
        {
            Vector3 pivot = transform.position;
            Vector3 fall = FallDirection(pivot);
            Vector3 axis = Vector3.Cross(Vector3.up, fall);
            float thickness = 0f;
            foreach (Renderer part in visual.GetComponentsInChildren<Renderer>())
                thickness = Mathf.Max(thickness, Mathf.Min(part.bounds.extents.x, part.bounds.extents.z));
            Vector3 start = visual.position - pivot;
            Quaternion upright = visual.rotation, down = Quaternion.AngleAxis(90f, axis);
            fallen = (pivot + down * start + Vector3.up * thickness, down * upright);
            falling = true;
            for (float t = 0f; t < 1f;)
            {
                yield return null;
                t = Mathf.Min(1f, t + Time.deltaTime / FallSeconds);
                Quaternion turn = Quaternion.AngleAxis(90f * t * t, axis);
                visual.SetPositionAndRotation(pivot + turn * start + Vector3.up * (thickness * t), turn * upright);
            }
            falling = false;
        }

        private Vector3 FallDirection(Vector3 pivot)
        {
            Vector3 chest = pivot + Vector3.up * 0.6f, best = transform.forward;
            float most = -1f;
            foreach (Vector3 way in new[] { transform.forward, -transform.forward, transform.right, -transform.right })
            {
                float free = Physics.Raycast(chest, way, out RaycastHit hit, FallLength, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) ? hit.distance : FallLength;
                if (free <= most) continue;
                most = free;
                best = way;
            }
            return best;
        }
    }
}
