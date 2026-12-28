using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Plans paths from a sighting or a remembered point. Only the brain can supply a live sighting.
    /// Keep the two path buffers per agent so candidate evaluation doesn't change the current path.
    /// </summary>
    internal sealed class NpcApproach
    {
        internal const float EdgeRadius = 4.5f;
        internal const float CloseEnough = 0.18f;
        private const float OccupiedPenalty = 12f;
        private readonly NpcBrain owner;
        private readonly NavMeshAgent agent;
        private NavMeshPath candidate = new();
        private NavMeshPath best = new();
        private readonly Vector3[] corners = new Vector3[16];
        private float bestScore;
        private Vector3 bestPoint;
        private Vector3 lastRequest;
        private bool lastVisible;
        private float retryAt;
        private Vector3 progressOrigin;
        private float progressTime;
        private Vector3 blockedPoint;
        private float avoidUntil;

        public bool HasApproach { get; private set; }
        public Vector3 Destination { get; private set; }
        /// <summary>True while every place at the target is taken and this one stages behind the others.</summary>
        public bool InSecondRow { get; private set; }

        public NpcApproach(NpcBrain owner, NavMeshAgent agent)
        {
            this.owner = owner;
            this.agent = agent;
        }

        public void Reset()
        {
            HasApproach = InSecondRow = false;
            retryAt = avoidUntil = 0f;
            MarkProgress();
        }

        private void MarkProgress()
        {
            progressOrigin = agent.nextPosition;
            progressTime = Time.time;
        }

        private bool Complete(Vector3 point) =>
            agent.CalculatePath(point, candidate) && candidate.status == NavMeshPathStatus.PathComplete;

        // Patrol, investigation and search must never follow a partial path to a sealed door.
        // SamplePosition with a wide radius favours a surface straight above or below the point (a roof over the
        // Awakening generator) over the closer floor beside it. Widen step by step, so the floor an NPC can reach wins.
        public bool MoveTo(Vector3 point, float radius)
        {
            Vector3 tried = Vector3.positiveInfinity;
            for (float reach = 0.5f; ; reach *= 2f)
            {
                bool last = reach >= radius;
                if (Sample(point, last ? radius : reach, out Vector3 goal) && goal != tried)
                {
                    tried = goal;
                    if (Complete(goal))
                    {
                        agent.isStopped = false;
                        return agent.SetPath(candidate);
                    }
                }
                if (last)
                    return false;
            }
        }

        private bool Sample(Vector3 point, float radius, out Vector3 goal)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            bool found = NavMesh.SamplePosition(point, out NavMeshHit hit, radius, filter);
            goal = hit.position;
            return found;
        }

        public void Pursue(Vector3 point, bool visible)
        {
            var config = owner.Config;
            bool stationary = (point - lastRequest).sqrMagnitude < 0.09f && visible == lastVisible;
            bool atGoal = !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + CloseEnough;

            // Reissuing a destination must not reset the no-progress timer.
            if (atGoal || (agent.nextPosition - progressOrigin).sqrMagnitude > 0.09f)
                MarkProgress();
            else if (Time.time - progressTime >= config.StuckTime)
            {
                blockedPoint = Destination;
                avoidUntil = Time.time + config.StuckTime;
                retryAt = 0f;
                MarkProgress();
            }

            if (stationary && Time.time < retryAt && !agent.isPathStale)
                return;
            lastRequest = point;
            lastVisible = visible;
            bool detour = Time.time < avoidUntil;
            bool near = (point - agent.nextPosition).sqrMagnitude < 36f;
            bool onFloor = Sample(point, 0.5f, out Vector3 floor);
            bool spread = visible && near && owner.HasNearbyPursuer(point);

            bool blockedAtContact = near && atGoal && HasApproach && stationary;
            if (onFloor && !spread && !detour && !blockedAtContact && Complete(floor))
            {
                InSecondRow = false;
                Commit(candidate, floor, visible ? config.AttackRange * 0.68f : CloseEnough);
                // Keep a valid route to a stationary target. Movement bypasses this cache.
                retryAt = Time.time + (near ? config.RepathInterval : 0.8f);
                return;
            }

            // Test the nearest edge too. Large planters can put even that edge outside melee range.
            bestScore = float.PositiveInfinity;
            if (Sample(point, EdgeRadius, out Vector3 edge))
                Consider(edge, point, visible, detour);

            float ring = config.AttackRange * 0.78f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 direction = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                if (Sample(point + direction * ring, 1.6f, out Vector3 slot))
                    Consider(slot, point, visible, detour);
                if (!onFloor && Sample(point + direction * 3.2f, 1.8f, out Vector3 rim))
                    Consider(rim, point, visible, detour);
            }

            // If the melee ring is full, stage on the approach side. A second row
            // leaves room to move up when an attacker dies or the target moves.
            InSecondRow = false;
            if (spread && bestScore >= OccupiedPenalty)
            {
                float inFront = bestScore;
                Vector3 fromTarget = Vector3.ProjectOnPlane(agent.nextPosition - point, Vector3.up).normalized;
                for (int i = 0; i < 12; i++)
                {
                    Vector3 direction = Quaternion.Euler(0f, i * 30f, 0f) * fromTarget;
                    if (Sample(point + direction * 2.8f, 0.6f, out Vector3 waitingPoint))
                        Consider(waitingPoint, point, true, detour);
                }
                InSecondRow = bestScore < inFront;
            }

            retryAt = Time.time + Mathf.Max(config.RepathInterval, 0.8f);
            if (bestScore < float.PositiveInfinity)
                Commit(best, bestPoint, 0.08f);
            else
            {
                HasApproach = false;
                agent.isStopped = true;
                agent.ResetPath();
            }
        }

        private void Consider(Vector3 slot, Vector3 point, bool visible, bool detour)
        {
            float distance = Vector3.Distance(slot, point);
            if (distance > EdgeRadius || (bestScore < float.PositiveInfinity && (slot - bestPoint).sqrMagnitude < 0.01f))
                return;

            float score = distance;
            if (visible)
            {
                if (distance < agent.radius * 2f || owner.Occupied(slot))
                    score += OccupiedPenalty;
                // Do not charge straight through the target for a free spot on its far side.
                Vector3 side = Vector3.ProjectOnPlane(agent.nextPosition - point, Vector3.up);
                if (Vector3.Dot(side, slot - point) < -0.5f * side.magnitude)
                    score += OccupiedPenalty;
                if (!owner.CanStrikeFrom(slot))
                    score += 6f;
            }
            if (detour && (slot - blockedPoint).sqrMagnitude < 1f)
                score += 10f;
            if (score >= bestScore || !Complete(slot))
                return;

            int count = candidate.GetCornersNonAlloc(corners);
            for (int i = 1; i < count; i++)
                score += 0.2f * Vector3.Distance(corners[i - 1], corners[i]);
            if (score >= bestScore)
                return;

            bestScore = score;
            bestPoint = slot;
            (best, candidate) = (candidate, best);
        }

        private void Commit(NavMeshPath path, Vector3 point, float stop)
        {
            bool same = HasApproach && (Destination - point).sqrMagnitude < 0.01f;
            Destination = point;
            agent.stoppingDistance = stop;
            if (same && !agent.isStopped && !agent.isPathStale && agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete)
                return;
            if ((agent.nextPosition - point).sqrMagnitude <= (stop + CloseEnough) * (stop + CloseEnough))
            {
                agent.isStopped = true;
                agent.ResetPath();
                HasApproach = true;
                return;
            }
            agent.isStopped = false;
            HasApproach = agent.SetPath(path);
        }
    }
}
