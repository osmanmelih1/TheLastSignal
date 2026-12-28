using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Companion
{
    // A path consumer, not another obstacle in Runner/Listener local avoidance.
    // Follow only complete routes. Validate short steps again in case a door carved the path.
    internal sealed class CompanionNavigation
    {
        private readonly NavMeshQueryFilter filter;
        private readonly NavMeshPath path = new(), probe = new();
        private readonly LayerMask scenery;
        private readonly Vector3[] probed = new Vector3[32];
        private Vector3[] corners = new Vector3[32];
        private int index, count;
        private float side = 1f;
        public bool Moving => index < count;
        /// <summary>In an open doorway the floor of either chapter carries her.</summary>
        public bool BetweenChapters;
        public Vector3 Destination { get; private set; }

        public CompanionNavigation(int agentType, int areas, LayerMask scenery)
        {
            filter = new NavMeshQueryFilter { agentTypeID = agentType, areaMask = areas };
            this.scenery = scenery;
        }

        public void Stop() => count = index = 0;

        public bool Sample(Vector3 raw, float radius, out Vector3 feet)
        {
            bool found = NavMesh.SamplePosition(raw, out NavMeshHit hit, radius, filter);
            feet = hit.position;
            return found && Mathf.Abs(raw.y - feet.y) <= Mathf.Min(radius, 0.85f);
        }

        public bool Straight(Vector3 from, Vector3 to) =>
            !NavMesh.Raycast(from, to, out _, filter);

        /// <summary>Together, not on two sides of a wall: a free line, or a way round that is hardly longer.</summary>
        // On the very edge of the mesh the ray hits at once, even with the other one two steps away in the open.
        public bool Together(Vector3 from, Vector3 to) =>
            Straight(from, to) || Walk(from, to) <= Vector3.Distance(from, to) * 1.25f + 0.5f;

        /// <summary>Length of the way on foot, infinite without a complete one.</summary>
        public float Walk(Vector3 from, Vector3 to)
        {
            if (!NavMesh.CalculatePath(from, to, filter, probe) || probe.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;
            int size = probe.GetCornersNonAlloc(probed);
            if (size >= probed.Length) return float.PositiveInfinity;
            float length = 0f;
            for (int i = 1; i < size; i++) length += Vector3.Distance(probed[i - 1], probed[i]);
            return length;
        }

        /// <summary>No wall and no closed door between two places on the mesh. The mesh leads through a closed sliding door.</summary>
        public bool Open(Vector3 from, Vector3 to) => !Physics.Linecast(from + Vector3.up * 1.2f, to + Vector3.up * 1.2f,
            scenery, QueryTriggerInteraction.Ignore);

        /// <summary>As <see cref="Walk"/>, but infinite when a closed door is on the way.</summary>
        public float OpenWalk(Vector3 from, Vector3 to)
        {
            float length = Walk(from, to);
            if (float.IsInfinity(length)) return length;
            int size = probe.GetCornersNonAlloc(probed);
            for (int i = 1; i < size; i++)
                if (!Open(probed[i - 1], probed[i])) return float.PositiveInfinity;
            return length;
        }

        /// <summary>No line from the lens to her body: there is scenery in front of all of it.</summary>
        public bool Covered(Vector3 lens, Vector3 feet)
        {
            Vector3 aside = Vector3.Cross(Vector3.up, feet - lens).normalized * 0.4f;
            for (int i = 0; i < 6; i++)
            {
                Vector3 part = feet + Vector3.up * (i < 3 ? 0.3f : 1.7f) + aside * (i % 3 - 1);
                if (!Physics.Linecast(lens, part, scenery, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        // NavMesh queries are global, including during additive loads. Check physical floor ownership too.
        public bool OnFloor(Vector3 feet, Scene scene) => OnFloor(feet, scene, out _);

        // The mesh can float over the real ground at the edge of a slope or a kerb, so the ray looks a little deeper.
        public bool OnFloor(Vector3 feet, Scene scene, out float height)
        {
            bool found = Physics.Raycast(feet + Vector3.up * 0.48f, Vector3.down, out RaycastHit hit, 1.5f, scenery,
                QueryTriggerInteraction.Ignore);
            // A thin ray falls into the crack between a landing and its stairs. A foot does not.
            if (!Stands(found, hit, scene))
                found = Physics.SphereCast(feet + Vector3.up * 0.6f, 0.12f, Vector3.down, out hit, 0.9f, scenery,
                    QueryTriggerInteraction.Ignore);
            height = found ? hit.point.y : feet.y;
            return Stands(found, hit, scene);
        }

        private bool Stands(bool found, RaycastHit hit, Scene scene) =>
            found && (BetweenChapters || hit.collider.gameObject.scene == scene) && hit.normal.y > 0.45f;

        /// <summary>A line she can walk without a NavMesh: nothing in the way of her body and floor all along.</summary>
        public bool FreeLine(Vector3 from, Vector3 to, Scene scene)
        {
            Vector3 way = to - from;
            float length = way.magnitude;
            if (length < 0.01f) return true;
            if (Physics.CapsuleCast(from + Vector3.up * 0.68f, from + Vector3.up * 1.42f, 0.22f, way / length, length,
                    scenery, QueryTriggerInteraction.Ignore)) return false;
            for (float along = 0.4f; along < length; along += 0.4f)
            {
                Vector3 point = from + way * (along / length);
                if (!OnFloor(point, scene, out float height) || Mathf.Abs(height - point.y) > 0.4f) return false;
            }
            return true;
        }

        public bool Clear(Vector3 feet) => !Touches(feet, 0.22f);

        /// <summary>How deep something solid reaches into her: 0 free, 1 a sleeve, 2 a shoulder, 3 her middle line.</summary>
        public int Inside(Vector3 feet) => !Touches(feet, 0.22f) ? 0 : !Touches(feet, 0.14f) ? 1 : !Touches(feet, 0.05f) ? 2 : 3;
        public const int Sleeve = 1, Anything = 3;

        private bool Touches(Vector3 feet, float radius) => Physics.CheckCapsule(feet + Vector3.up * 0.68f,
            feet + Vector3.up * 1.42f, radius, scenery, QueryTriggerInteraction.Ignore);

        public bool CanPlace(Vector3 requested, float radius, Scene scene, out Vector3 feet) =>
            Sample(requested, radius, out feet) && OnFloor(feet, scene) && Clear(feet);

        public bool Plan(Vector3 from, Vector3 to)
        {
            if (!NavMesh.CalculatePath(from, to, filter, path) || path.status != NavMeshPathStatus.PathComplete)
                return false;
            int size = path.GetCornersNonAlloc(corners);
            if (size >= corners.Length) // Never walk a truncated path.
            {
                corners = path.corners;
                size = corners.Length;
            }
            if (size == 0 || (corners[size - 1] - to).sqrMagnitude > 0.09f)
            {
                Stop();
                return false;
            }
            count = size;
            index = 0;
            Destination = to;
            SkipReached(from);
            return true;
        }

        private static float Flat(Vector3 way) => new Vector2(way.x, way.z).magnitude;

        // A corner is a point on the very edge of the mesh. It has to be reached exactly: turning a few centimetres before
        // it would lead across what the path goes round, and every further step would be refused.
        private void SkipReached(Vector3 position)
        {
            while (Moving && Flat(corners[index] - position) <= (index == count - 1 ? 0.15f : 0.01f) &&
                   Mathf.Abs(corners[index].y - position.y) < 0.6f)
                index++;
        }

        // The path is complete, so a point next to it is on this side of every wall. The ray is only asked when the mesh
        // pushed the step away: along an edge it reports a hit at once.
        private bool Step(Vector3 from, Vector3 wanted, Scene scene, int allowed, out Vector3 floor) =>
            Sample(wanted, 0.28f, out floor) && (Flat(floor - wanted) < 0.05f || Straight(from, floor)) &&
            (allowed >= Anything || Inside(floor) <= allowed) && OnFloor(floor, scene);

        /// <param name="squeeze">How deep props the mesh leads through may reach into her (<see cref="Inside"/>). Only after she has stood still for a while.</param>
        public bool Advance(Vector3 position, float distance, Scene scene, Vector3 player,
            float clearance, int squeeze, out Vector3 next)
        {
            next = position;
            if (!Moving) return false;
            if (distance <= 0f) return true;
            distance = Mathf.Min(distance, 0.32f);
            Vector3 corner = corners[index], way = corner - position;
            float left = Flat(way);
            Vector3 step = left <= distance ? corner : position + way * (distance / left);
            // Touching something is no licence to walk into it: a step may leave her as deep as she is, never deeper.
            int inside = Inside(position);
            if (!Step(position, step, scene, Mathf.Max(squeeze, inside), out Vector3 floor) &&
                !Dodge(position, way, distance, scene, inside, out floor))
            {
                Stop();
                return false;
            }

            float separation = (floor - player).sqrMagnitude;
            if (separation < clearance * clearance && separation < (position - player).sqrMagnitude)
            {
                Stop();
                return false;
            }
            next = floor;
            SkipReached(next);
            return true;
        }

        // Some props stand on the mesh without a hole in it. Slide along them, on the same side until the way is free.
        private bool Dodge(Vector3 position, Vector3 way, float distance, Scene scene, int inside, out Vector3 floor)
        {
            way.y = 0f;
            way = way.normalized * distance;
            for (int turn = 0; turn < 2; turn++, side = -side)
                for (float angle = 40f; angle < 101f; angle += 30f)
                    if (Step(position, position + Quaternion.AngleAxis(angle * side, Vector3.up) * way, scene, inside, out floor))
                        return true;
            floor = position;
            return false;
        }
    }
}
