using UnityEngine;

namespace TheLastSignal.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerCamera))]
    public sealed class PlayerAim : MonoBehaviour
    {
        private PlayerCamera playerCamera;
        private RaycastHit[] hits = new RaycastHit[8];

        private void Awake() => playerCamera = GetComponent<PlayerCamera>();

        /// <summary>
        /// The world point under the crosshair, seen from the player and not from the camera behind it. Anything
        /// between the camera and the player is skipped. Without a surface in range it is the point at that range.
        /// </summary>
        public Vector3 PointUnderCrosshair(Camera view, float range) => PointUnderCrosshair(view, range, out _);

        /// <param name="covered">What the crosshair covers, or null when nothing is in range.</param>
        public Vector3 PointUnderCrosshair(Camera view, float range, out Collider covered)
        {
            covered = null;
            Vector3 eye = playerCamera && playerCamera.CameraTarget ? playerCamera.CameraTarget.position : transform.position;
            if (!view)
                return eye + (playerCamera && playerCamera.CameraTarget ? playerCamera.CameraTarget.forward : transform.forward) * range;

            Vector3 along = view.transform.forward;
            Vector3 start = view.transform.position;
            start += along * Mathf.Max(0f, Vector3.Dot(eye - start, along));
            int count;
            while ((count = Physics.RaycastNonAlloc(start, along, hits, range, Physics.DefaultRaycastLayers,
                       QueryTriggerInteraction.Ignore)) == hits.Length)
                System.Array.Resize(ref hits, hits.Length * 2);
            float distance = range;
            for (int i = 0; i < count; i++)
                if (hits[i].distance < distance && !hits[i].collider.transform.IsChildOf(transform))
                {
                    distance = hits[i].distance;
                    covered = hits[i].collider;
                }
            return start + along * distance;
        }

        public bool TryGetHit(Camera view, float range, LayerMask mask,
            QueryTriggerInteraction triggers, out RaycastHit hit) => TryGetHit(view, range, mask, triggers, out hit, out _);

        /// <summary>
        /// As above. When something stands between the player and the point under the crosshair, the answer is false,
        /// <paramref name="hit"/> still names that point and <paramref name="blocker"/> what stands in the way.
        /// </summary>
        public bool TryGetHit(Camera view, float range, LayerMask mask,
            QueryTriggerInteraction triggers, out RaycastHit hit, out RaycastHit blocker)
        {
            hit = blocker = default;
            if (!view || !playerCamera || !playerCamera.CameraTarget)
                return false;

            Vector3 eye = playerCamera.CameraTarget.position;
            Ray ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            ray.origin = view.transform.position;
            float distance = range + Vector3.Distance(ray.origin, eye);

            // The controller shares the Default layer with the world. Ignore only this hierarchy.
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, hits, distance, mask, triggers)) == hits.Length)
                System.Array.Resize(ref hits, hits.Length * 2);

            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= distance || hits[i].collider.transform.IsChildOf(transform))
                    continue;

                hit = hits[i];
                distance = hit.distance;
            }

            if (!hit.collider)
                return false;

            // Measure reach from the player and reject shots or interactions around cover.
            Vector3 offset = hit.point - eye;
            if (offset.sqrMagnitude > range * range || Vector3.Dot(offset, ray.direction) <= 0f)
                return false;

            return !Physics.Linecast(eye, hit.point, out blocker, mask, QueryTriggerInteraction.Ignore)
                || blocker.collider == hit.collider;
        }
    }
}
