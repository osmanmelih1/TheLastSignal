using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>Ordered, looping patrol waypoints. Uses child transforms when none are assigned.</summary>
    public sealed class PatrolRoute : MonoBehaviour
    {
        [SerializeField] private Transform[] points;

        public int Count => Points.Length;

        private Transform[] Points
        {
            get
            {
                if (points == null || points.Length == 0)
                {
                    points = new Transform[transform.childCount];
                    for (int i = 0; i < points.Length; i++)
                        points[i] = transform.GetChild(i);
                }
                return points;
            }
        }

        public Vector3 GetPoint(int index) => Points[(index % Count + Count) % Count].position;

        public int ClosestIndex(Vector3 position)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                float distance = (GetPoint(i) - position).sqrMagnitude;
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
            if (transform.childCount == 0 && (points == null || points.Length == 0))
                return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < Count; i++)
            {
                if (!Points[i])
                    continue;
                Gizmos.DrawWireSphere(GetPoint(i), 0.3f);
                if (Points[(i + 1) % Count])
                    Gizmos.DrawLine(GetPoint(i), GetPoint(i + 1));
            }
        }
    }
}
