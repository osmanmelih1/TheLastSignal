using System;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Throws one bottle from the inventory toward the camera centre. Input is read by
    /// <see cref="PlayerActions"/>, which already gates pause, death and camera readiness.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Inventory), typeof(PlayerCamera), typeof(Health))]
    public sealed class BottleThrower : MonoBehaviour
    {
        [SerializeField] private ThrowableConfig config;

        private Inventory inventory;
        private PlayerCamera playerCamera;
        private Health health;
        private float nextThrowTime;
        private readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>Raised with the spawned projectile after a successful throw.</summary>
        public event Action<ThrownProjectile> OnThrown;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            playerCamera = GetComponent<PlayerCamera>();
            health = GetComponent<Health>();
            if (!config || !config.ProjectilePrefab)
            {
                Debug.LogError("BottleThrower requires a ThrowableConfig with a projectile prefab.", this);
                enabled = false;
            }
        }

        public bool TryThrow()
        {
            if (!isActiveAndEnabled || health.IsDead || Time.timeScale <= 0f || Time.time < nextThrowTime ||
                inventory.Bottles <= 0 || !playerCamera.CameraTarget)
                return false;

            Camera view = Camera.main;
            if (!view)
                return false;

            Vector3 eye = playerCamera.CameraTarget.position;
            Vector3 aimPoint = FindAimPoint(view);
            Vector3 direction = aimPoint - eye;
            if (direction.sqrMagnitude < 0.01f)
                direction = view.transform.forward;
            direction.Normalize();

            // Keep the spawn point on the player's side of any wall directly in front of the eye.
            float spawnDistance = config.SpawnDistance;
            if (FindBlocker(new Ray(eye, direction), spawnDistance + 0.15f, out RaycastHit blocker))
                spawnDistance = Mathf.Max(0f, blocker.distance - 0.15f);
            Vector3 spawn = eye + direction * spawnDistance;

            if (!inventory.TrySpendBottle())
                return false;

            nextThrowTime = Time.time + config.Cooldown;
            ThrownProjectile projectile = Instantiate(config.ProjectilePrefab, spawn,
                Quaternion.LookRotation(direction));
            projectile.Launch(direction * config.ThrowSpeed + Vector3.up * config.UpwardSpeed, gameObject,
                config.ImpactNoiseRadius, config.MaxLifetime);
            OnThrown?.Invoke(projectile);
            return true;
        }

        private Vector3 FindAimPoint(Camera view)
        {
            Ray ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            ray.origin = view.transform.position;
            return FindBlocker(ray, config.AimRange, out RaycastHit hit)
                ? hit.point
                : ray.GetPoint(config.AimRange);
        }

        private bool FindBlocker(Ray ray, float distance, out RaycastHit nearest)
        {
            nearest = default;
            int count = Physics.RaycastNonAlloc(ray, hits, distance, config.BlockingMask,
                QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform) || (found && hits[i].distance >= nearest.distance))
                    continue;
                nearest = hits[i];
                found = true;
            }
            return found;
        }
    }
}
