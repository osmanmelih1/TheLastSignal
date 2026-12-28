using TheLastSignal.Config;
using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>Distance, view cone and line-of-sight check. Each part is reported for testing.</summary>
    [DisallowMultipleComponent]
    public sealed class VisionSensor : MonoBehaviour
    {
        [SerializeField] private NpcConfig config;

        public bool LastInRange { get; private set; }
        public bool LastInCone { get; private set; }
        public bool LastLineOfSight { get; private set; }

        public NpcConfig Config
        {
            get => config;
            set => config = value;
        }

        public Vector3 Eye => transform.position + Vector3.up * (config ? config.EyeHeight : 1.6f);

        /// <summary>True when <paramref name="point"/> on <paramref name="target"/> is in range, inside the cone and unobstructed.</summary>
        public bool CanSee(Transform target, Vector3 point)
        {
            LastInRange = LastInCone = LastLineOfSight = false;
            if (!config || !target)
                return false;

            Vector3 eye = Eye;
            Vector3 offset = point - eye;
            float distance = offset.magnitude;
            LastInRange = distance <= config.ViewDistance;
            if (!LastInRange || distance < 0.001f)
                return false;

            // Compare against the horizontal facing so height differences do not shrink the cone.
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            float halfAngle = config.ViewAngle * 0.5f;
            LastInCone = flat.sqrMagnitude < 0.0001f || Vector3.Angle(transform.forward, flat) <= halfAngle;
            if (!LastInCone)
                return false;

            // The first solid hit must belong to the target. Triggers never block sight.
            LastLineOfSight = Physics.Raycast(eye, offset / distance, out RaycastHit hit, distance + 0.1f,
                                  config.SightMask, QueryTriggerInteraction.Ignore)
                              && hit.collider.transform.IsChildOf(target);
            return LastLineOfSight;
        }

        private void OnDrawGizmosSelected()
        {
            if (!config)
                return;

            Vector3 eye = Eye;
            Gizmos.color = new Color(1f, 0.8f, 0f, 0.8f);
            float half = config.ViewAngle * 0.5f;
            Vector3 left = Quaternion.Euler(0f, -half, 0f) * transform.forward * config.ViewDistance;
            Vector3 right = Quaternion.Euler(0f, half, 0f) * transform.forward * config.ViewDistance;
            Gizmos.DrawLine(eye, eye + left);
            Gizmos.DrawLine(eye, eye + right);
            Gizmos.DrawLine(eye + left, eye + right);
        }
    }
}
