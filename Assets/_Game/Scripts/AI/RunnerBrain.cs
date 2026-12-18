using System;
using System.Collections;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    public enum RunnerState
    {
        Patrol,
        Investigate,
        Chase,
        Attack,
        Search,
        Dead
    }

    /// <summary>
    /// Vision-led Runner finite state machine. Sight starts a chase from any living state. Sounds send it to
    /// investigate the sound's location. Losing sight leads to a timed search, then back to patrol.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent), typeof(Health), typeof(VisionSensor))]
    [RequireComponent(typeof(HearingSensor))]
    public sealed class RunnerBrain : MonoBehaviour, INpcAnimationSource
    {
        [SerializeField] private NpcConfig config;
        [SerializeField] private PatrolRoute patrolRoute;
        [Tooltip("Leave empty to use the Health on the object tagged Player.")]
        [SerializeField] private Health target;
        [Tooltip("Child that topples on death. Leave empty to skip the effect.")]
        [SerializeField] private Transform visual;

        private const float NavMeshSnapDistance = 2f;
        private const float StillSpeedSqr = 0.04f;

        private NavMeshAgent agent;
        private Health health;
        private VisionSensor vision;
        private HearingSensor hearing;
        private Collider targetBody;

        private int patrolIndex;
        private bool waiting;
        private float waitUntil;
        private float stuckTimer;
        private float nextRepathTime;
        private float lastSeenTime = float.NegativeInfinity;
        private float searchEndTime;
        private float nextAttackTime;
        private float attackHitTime;
        private bool attackPending;

        public RunnerState State { get; private set; }
        public bool CanSeeTarget { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        public Vector3 InvestigatePoint { get; private set; }
        public Health Target => target;
        public NpcConfig Config => config;
        public bool IsDead => State == RunnerState.Dead;
        public float ReferenceSpeed => config ? config.ChaseSpeed : 1f;

        public event Action<RunnerState, RunnerState> StateChanged;
        public event Action AttackStarted;
        /// <summary>Raised once per attack when its windup ends. True when the hit damaged the target.</summary>
        public event Action<bool> AttackResolved;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            vision = GetComponent<VisionSensor>();
            hearing = GetComponent<HearingSensor>();
            if (!config)
            {
                Debug.LogError("RunnerBrain requires an NpcConfig.", this);
                enabled = false;
                return;
            }

            if (!vision.Config)
                vision.Config = config;
            if (!hearing.Config)
                hearing.Config = config;
        }

        private void OnEnable() => health.OnDied += HandleDied;
        private void OnDisable() => health.OnDied -= HandleDied;

        private void Start()
        {
            if (!target)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                    target = player.GetComponent<Health>();
            }
            targetBody = target ? target.GetComponent<Collider>() : null;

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
                Debug.LogWarning($"{name} has no target. It will patrol and investigate only.", this);
            Enter(RunnerState.Patrol, true);
        }

        private void Update()
        {
            if (IsDead || !agent.isOnNavMesh)
                return;

            bool targetAlive = target && target.isActiveAndEnabled && !target.IsDead;
            CanSeeTarget = targetAlive && vision.CanSee(target.transform, TargetPoint);
            if (CanSeeTarget)
            {
                lastSeenTime = Time.time;
                LastKnownPosition = target.transform.position;
            }

            bool heard = hearing.TryConsume(out SoundEvent sound);
            switch (State)
            {
                case RunnerState.Patrol:
                    if (CanSeeTarget) Enter(RunnerState.Chase);
                    else if (heard) Investigate(sound.Position);
                    else UpdatePatrol();
                    break;
                case RunnerState.Investigate:
                    if (CanSeeTarget) Enter(RunnerState.Chase);
                    else if (heard) Investigate(sound.Position);
                    else UpdateInvestigate();
                    break;
                case RunnerState.Chase:
                    UpdateChase(targetAlive, heard, sound);
                    break;
                case RunnerState.Attack:
                    UpdateAttack(targetAlive);
                    break;
                case RunnerState.Search:
                    if (CanSeeTarget) Enter(RunnerState.Chase);
                    else if (heard) Investigate(sound.Position);
                    else UpdateSearch();
                    break;
            }
        }

        private Vector3 TargetPoint => targetBody ? targetBody.bounds.center : target.transform.position + Vector3.up;

        private void Enter(RunnerState next, bool force = false)
        {
            if (IsDead || (!force && next == State))
                return;

            RunnerState previous = State;
            State = next;
            attackPending = false;
            waiting = false;
            stuckTimer = 0f;
            agent.stoppingDistance = 0f;

            switch (next)
            {
                case RunnerState.Patrol:
                    agent.speed = config.PatrolSpeed;
                    if (patrolRoute && patrolRoute.Count > 0)
                    {
                        patrolIndex = patrolRoute.ClosestIndex(transform.position);
                        MoveTo(patrolRoute.GetPoint(patrolIndex));
                    }
                    else
                        Stop();
                    break;
                case RunnerState.Investigate:
                    agent.speed = config.InvestigateSpeed;
                    if (!MoveTo(InvestigatePoint))
                        waiting = BeginWait(config.InvestigateWaitTime);
                    break;
                case RunnerState.Chase:
                    agent.speed = config.ChaseSpeed;
                    agent.stoppingDistance = config.AttackRange * 0.8f;
                    nextRepathTime = 0f;
                    break;
                case RunnerState.Attack:
                    Stop();
                    break;
                case RunnerState.Search:
                    agent.speed = config.InvestigateSpeed;
                    searchEndTime = Time.time + config.SearchDuration;
                    if (!MoveTo(LastKnownPosition))
                        waiting = BeginWait(1f);
                    break;
            }

            StateChanged?.Invoke(previous, next);
        }

        private void Investigate(Vector3 point)
        {
            InvestigatePoint = point;
            if (State != RunnerState.Investigate)
            {
                Enter(RunnerState.Investigate);
                return;
            }

            // A new sound while investigating redirects without restarting the state.
            waiting = false;
            if (!MoveTo(point))
                waiting = BeginWait(config.InvestigateWaitTime);
        }

        private void UpdatePatrol()
        {
            if (!patrolRoute || patrolRoute.Count == 0)
                return;

            if (waiting)
            {
                if (Time.time < waitUntil)
                    return;
                waiting = false;
                patrolIndex++;
                MoveTo(patrolRoute.GetPoint(patrolIndex));
                return;
            }

            if (Arrived() || Stuck())
                waiting = BeginWait(config.PatrolWaitTime);
        }

        private void UpdateInvestigate()
        {
            if (waiting)
            {
                LookAround();
                if (Time.time >= waitUntil)
                    Enter(RunnerState.Patrol);
                return;
            }

            if (Arrived() || Stuck())
                waiting = BeginWait(config.InvestigateWaitTime);
        }

        private void UpdateChase(bool targetAlive, bool heard, SoundEvent sound)
        {
            if (!targetAlive)
            {
                Enter(RunnerState.Patrol);
                return;
            }

            if (CanSeeTarget)
            {
                if (InAttackRange())
                {
                    Enter(RunnerState.Attack);
                    return;
                }
                RepathTo(target.transform.position);
                return;
            }

            // Out of sight: only a sound may update where the target is believed to be.
            if (heard)
                LastKnownPosition = sound.Position;
            if (Time.time - lastSeenTime > config.LoseSightDelay)
            {
                Enter(RunnerState.Search);
                return;
            }
            RepathTo(LastKnownPosition);
        }

        private void UpdateAttack(bool targetAlive)
        {
            if (targetAlive)
                FaceTarget();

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
                Enter(RunnerState.Patrol);
            else if (!CanSeeTarget || !InAttackRange())
                Enter(RunnerState.Chase);
            else if (Time.time >= nextAttackTime)
            {
                attackPending = true;
                attackHitTime = Time.time + config.AttackWindup;
                AttackStarted?.Invoke();
            }
        }

        private void UpdateSearch()
        {
            if (Time.time >= searchEndTime)
            {
                Enter(RunnerState.Patrol);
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

        private bool InAttackRange()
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

        private bool MoveTo(Vector3 point)
        {
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, NavMeshSnapDistance, agent.areaMask))
                return false;

            agent.isStopped = false;
            stuckTimer = 0f;
            return agent.SetDestination(hit.position);
        }

        private void Stop()
        {
            if (!agent.isOnNavMesh)
                return;
            agent.isStopped = true;
            agent.ResetPath();
        }

        private bool BeginWait(float seconds)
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

        private void FaceTarget()
        {
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(direction), agent.angularSpeed * Time.deltaTime);
        }

        private void LookAround() => transform.Rotate(0f, 90f * Time.deltaTime, 0f);

        private void HandleDied()
        {
            if (IsDead)
                return;

            RunnerState previous = State;
            State = RunnerState.Dead;
            attackPending = false;
            CanSeeTarget = false;
            Stop();
            agent.enabled = false;
            hearing.enabled = false;
            foreach (Collider part in GetComponentsInChildren<Collider>())
                part.enabled = false;
            if (visual && isActiveAndEnabled)
                StartCoroutine(Topple());
            StateChanged?.Invoke(previous, RunnerState.Dead);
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
