using System;
using System.Collections;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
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
        [Tooltip("Child that topples on death. Leave empty to skip the effect.")]
        [SerializeField] protected Transform visual;

        private const float NavMeshSnapDistance = 2f;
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
        private float nextAttackTime;
        private float attackHitTime;
        private bool attackPending;

        public NpcState State { get; private set; }
        public bool CanSeeTarget { get; private set; }
        public Vector3 LastKnownPosition { get; protected set; }
        public Vector3 InvestigatePoint { get; protected set; }
        public Health Target => target;
        public NpcConfig Config => config;
        public bool IsDead => State == NpcState.Dead;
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
            health = GetComponent<Health>();
            vision = GetComponent<VisionSensor>();
            hearing = GetComponent<HearingSensor>();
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

        protected virtual void OnEnable() => health.OnDied += HandleDied;
        protected virtual void OnDisable() => health.OnDied -= HandleDied;

        protected virtual void Start()
        {
            if (!target)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                    target = player.GetComponent<Health>();
            }
            targetBody = target ? target.GetComponent<Collider>() : null;

            // The prefabs keep the agent disabled: an agent enabled while its scene loads is created before the
            // NavMeshSurface adds the scene's NavMesh data and logs "Failed to create agent" in builds.
            if (!agent.enabled)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit spawn, NavMeshSnapDistance, agent.areaMask))
                    transform.position = spawn.position;
                agent.enabled = true;
            }

            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, NavMeshSnapDistance, agent.areaMask))
                    agent.Warp(hit.position);
                else
                {
                    Debug.LogError($"{name} is not on a NavMesh. Bake the scene's NavMeshSurface.", this);
                    enabled = false;
                    return;
                }
            }

            if (!target)
                Debug.LogWarning($"{name} has no target. It will patrol and react to sounds only.", this);
            Enter(NpcState.Patrol, true);
        }

        protected virtual void Update()
        {
            if (IsDead || !agent.isOnNavMesh)
                return;

            bool targetAlive = target && target.isActiveAndEnabled && !target.IsDead;
            CanSeeTarget = targetAlive && vision.CanSee(target.transform, TargetPoint);
            if (CanSeeTarget)
            {
                lastCueTime = Time.time;
                LastKnownPosition = target.transform.position;
            }

            bool heard = hearing.TryConsume(out SoundEvent sound);
            Think(targetAlive, heard, sound);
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
            stuckTimer = 0f;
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
                        MoveTo(patrolRoute.GetPoint(patrolIndex));
                    }
                    else
                        Stop();
                    resumeNextWaypoint = false;
                    break;
                case NpcState.Investigate:
                    agent.speed = config.InvestigateSpeed;
                    if (!MoveTo(InvestigatePoint))
                        waiting = BeginWait(config.InvestigateWaitTime);
                    break;
                case NpcState.Chase:
                    agent.speed = config.ChaseSpeed;
                    agent.stoppingDistance = config.AttackRange * 0.8f;
                    nextRepathTime = 0f;
                    break;
                case NpcState.Attack:
                    Stop();
                    break;
                case NpcState.Search:
                    agent.speed = config.InvestigateSpeed;
                    searchEndTime = Time.time + config.SearchDuration;
                    if (!MoveTo(LastKnownPosition))
                        waiting = BeginWait(1f);
                    break;
            }
        }

        protected void Investigate(Vector3 point)
        {
            InvestigatePoint = point;
            if (State != NpcState.Investigate)
            {
                Enter(NpcState.Investigate);
                return;
            }

            // A new sound while investigating redirects without restarting the state.
            waiting = false;
            if (!MoveTo(point))
                waiting = BeginWait(config.InvestigateWaitTime);
        }

        /// <summary>Starts or continues a chase toward a heard position, never the target's live position.</summary>
        protected void ChaseSound(Vector3 point)
        {
            LastKnownPosition = point;
            lastCueTime = Time.time;
            Enter(NpcState.Chase);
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
                MoveTo(patrolRoute.GetPoint(patrolIndex));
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
                RepathTo(target.transform.position);
                return;
            }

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
            if (targetAlive)
                FacePoint(target.transform.position);

            if (attackPending)
            {
                if (Time.time < attackHitTime)
                    return;

                // Resolve exactly once: the target must still be alive, in range and visible.
                attackPending = false;
                nextAttackTime = Time.time + config.AttackCooldown;
                bool landed = targetAlive && InAttackRange() && CanSeeTarget && target.ApplyDamage(config.AttackDamage);
                AttackResolved?.Invoke(landed);
                return;
            }

            if (!targetAlive)
                Enter(NpcState.Patrol);
            else if (!CanSeeTarget || !InAttackRange())
                Enter(NpcState.Chase);
            else if (Time.time >= nextAttackTime)
            {
                attackPending = true;
                attackHitTime = Time.time + config.AttackWindup;
                AttackStarted?.Invoke();
            }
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
                waiting = BeginWait(1f);
        }

        private Vector3 RandomSearchPoint()
        {
            Vector2 offset = UnityEngine.Random.insideUnitCircle * config.SearchRadius;
            return LastKnownPosition + new Vector3(offset.x, 0f, offset.y);
        }

        protected bool InAttackRange()
        {
            Vector3 offset = target.transform.position - transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= config.AttackRange * config.AttackRange;
        }

        private void RepathTo(Vector3 point)
        {
            // Avoid a path request every frame.
            if (Time.time < nextRepathTime)
                return;
            nextRepathTime = Time.time + config.RepathInterval;
            if (!MoveTo(point))
                Stuck();
        }

        protected bool MoveTo(Vector3 point)
        {
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, NavMeshSnapDistance, agent.areaMask))
                return false;

            agent.isStopped = false;
            stuckTimer = 0f;
            return agent.SetDestination(hit.position);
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
            attackPending = false;
            CanSeeTarget = false;
            Stop();
            agent.enabled = false;
            hearing.enabled = false;
            foreach (Collider part in GetComponentsInChildren<Collider>())
                part.enabled = false;
            if (visual && isActiveAndEnabled)
                StartCoroutine(Topple());
            StateChanged?.Invoke(previous, NpcState.Dead);
        }

        private IEnumerator Topple()
        {
            float turned = 0f;
            Vector3 pivot = transform.position;
            Vector3 axis = transform.right;
            while (turned < 90f)
            {
                float step = Mathf.Min(90f - turned, 180f * Time.deltaTime);
                visual.RotateAround(pivot, axis, step);
                turned += step;
                yield return null;
            }
        }
    }
}
