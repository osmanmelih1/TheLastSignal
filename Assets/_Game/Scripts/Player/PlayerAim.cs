using UnityEngine;

namespace TheLastSignal.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerCamera))]
    public sealed class PlayerAim : MonoBehaviour
    {
        private PlayerCamera playerCamera;
        private RaycastHit[] hits = new RaycastHit[8];

        private void Awake() => playerCamera = GetComponent<PlayerCamera>();

        public bool TryGetHit(Camera view, float range, LayerMask mask,
            QueryTriggerInteraction triggers, out RaycastHit hit)
        {
            hit = default;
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

            return !Physics.Linecast(eye, hit.point, out RaycastHit blocker, mask, QueryTriggerInteraction.Ignore)
                || blocker.collider == hit.collider;
        }
    }
}
