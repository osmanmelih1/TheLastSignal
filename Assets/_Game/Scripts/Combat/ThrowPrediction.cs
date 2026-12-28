using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// Follows a thrown body in the same fixed steps as the physics engine and stops at the first thing it would touch.
    /// The body tumbles in flight, so its exact reach towards a surface is not known in advance; a sphere of its average
    /// reach is swept instead (<see cref="ThrownProjectile.AverageReach"/>). All buffers are made once.
    /// </summary>
    public sealed class ThrowPrediction
    {
        private const int StepsPerPoint = 2; // the arc bends by only 2 mm between two points
        private readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>The path from the hand to the first contact. Only the first <see cref="Count"/> entries are valid.</summary>
        public readonly Vector3[] Points;
        public int Count { get; private set; }
        /// <summary>False when the body flies further than the prediction looks.</summary>
        public bool HasImpact { get; private set; }
        public Vector3 ImpactPoint { get; private set; }
        public Vector3 ImpactNormal { get; private set; }
        public float FlightSeconds { get; private set; }

        public ThrowPrediction(float seconds) =>
            Points = new Vector3[Mathf.Max(2, Mathf.CeilToInt(seconds / (Time.fixedDeltaTime * StepsPerPoint)) + 1)];

        public void Clear()
        {
            Count = 0;
            HasImpact = false;
        }

        public void Run(Vector3 position, Vector3 velocity, float damping, float reach, int layers, Transform thrower)
        {
            Clear();
            float step = Time.fixedDeltaTime;
            Points[Count++] = position;
            while (Count < Points.Length)
            {
                Vector3 from = position;
                for (int i = 0; i < StepsPerPoint; i++)
                {
                    // Velocity first, then position: the order of the physics engine.
                    velocity += Physics.gravity * step;
                    velocity *= Mathf.Max(0f, 1f - damping * step);
                    position += velocity * step;
                }
                Vector3 way = position - from;
                float length = way.magnitude;
                if (length > 0.0001f && FindContact(from, way / length, length, reach, layers, thrower, out RaycastHit hit))
                {
                    HasImpact = true;
                    // Already touching at the start: physics reports no point then.
                    ImpactPoint = hit.distance > 0f ? hit.point : from;
                    ImpactNormal = hit.normal;
                    Points[Count++] = from + way / length * hit.distance;
                    FlightSeconds = (Count - 2 + hit.distance / length) * StepsPerPoint * step;
                    return;
                }
                Points[Count++] = position;
            }
            FlightSeconds = (Count - 1) * StepsPerPoint * step;
        }

        private bool FindContact(Vector3 from, Vector3 direction, float length, float reach, int layers, Transform thrower, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            int count = Physics.SphereCastNonAlloc(from, reach, direction, hits, length, layers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(thrower) || found && hits[i].distance >= nearest.distance)
                    continue;
                nearest = hits[i];
                found = true;
            }
            return found;
        }
    }
}
