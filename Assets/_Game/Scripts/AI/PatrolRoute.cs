using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>Ordered, looping patrol waypoints. Uses child transforms when none are assigned.</summary>
    public sealed class PatrolRoute : MonoBehaviour
    {
        [Tooltip("Ordered waypoints. Leave the list empty to follow direct children in hierarchy order.")]
        [SerializeField] private Transform[] points;

        private bool UsesChildren => points == null || points.Length == 0;
        public int Count => UsesChildren ? transform.childCount : points.Length;

        private Transform PointAt(int index) => UsesChildren ? transform.GetChild(index) : points[index];

        private void Awake()
        {
            if (!UsesChildren && System.Array.Exists(points, point => !point))
                Debug.LogWarning($"{name} contains missing patrol points. They will be skipped.", this);
        }

        public bool TryGetPoint(ref int index, out Vector3 position)
        {
            int count = Count;
            for (int i = 0; i < count; i++)
            {
                index = (index % count + count) % count;
                Transform point = PointAt(index);
                if (point)
                {
                    position = point.position;
                    return true;
                }
                index++;
            }
            position = default;
            return false;
        }

        public Vector3 GetPoint(int index) => TryGetPoint(ref index, out Vector3 point) ? point : transform.position;

        public int ClosestIndex(Vector3 position)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                Transform point = PointAt(i);
                if (!point)
                    continue;
                float distance = (point.position - position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < Count; i++)
            {
                Transform point = PointAt(i);
                if (!point)
                    continue;
                Gizmos.DrawWireSphere(point.position, 0.3f);
                Transform next = PointAt((i + 1) % Count);
                if (next)
                    Gizmos.DrawLine(point.position, next.position);
            }
        }
    }
}
