using System;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Throws one bottle from the inventory toward the camera centre. Input is read by
    /// <see cref="PlayerActions"/>, which already gates pause, death and camera readiness. The throw and its preview
    /// (<see cref="BottleAimView"/>) both start from <see cref="TryPlan"/>, so they cannot drift apart.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Inventory), typeof(PlayerCamera), typeof(Health))]
    public sealed class BottleThrower : MonoBehaviour
    {
        [SerializeField] private ThrowableConfig config;

        private Inventory inventory;
        private PlayerCamera playerCamera;
        private Health health;
        private float nextThrowTime, reach, damping;
        private int flightLayers;
        private readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>Raised with the spawned projectile after a successful throw.</summary>
        public event Action<ThrownProjectile> OnThrown;

        /// <summary>The thrown bottle prefab. Its look is also the bottle in the hand, so both always match.</summary>
        public GameObject BottleModel => config && config.ProjectilePrefab ? config.ProjectilePrefab.gameObject : null;

        /// <summary>The arc and the impact ring shown while aiming.</summary>
        public BottleAimView AimView { get; private set; }

        /// <summary>One throw, decided completely: where the bottle appears, which way it points and how it leaves.</summary>
        private readonly struct Launch
        {
            public readonly Vector3 Origin, Direction, Velocity;

            public Launch(Vector3 origin, Vector3 direction, Vector3 velocity)
            {
                Origin = origin;
                Direction = direction;
                Velocity = velocity;
            }
        }

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            playerCamera = GetComponent<PlayerCamera>();
            health = GetComponent<Health>();
            if (!config || !config.ProjectilePrefab)
            {
                Debug.LogError("BottleThrower requires a ThrowableConfig with a projectile prefab.", this);
                enabled = false;
                return;
            }
            ThrownProjectile bottle = config.ProjectilePrefab;
            reach = bottle.AverageReach;
            damping = bottle.TryGetComponent(out Rigidbody body) ? body.linearDamping : 0f;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics.GetIgnoreLayerCollision(bottle.gameObject.layer, layer))
                    flightLayers |= 1 << layer;
            AimView = BottleAimView.Create(this, playerCamera, config);
        }

        private void OnDisable()
        {
            if (AimView) AimView.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (AimView) AimView.gameObject.SetActive(true);
        }

        /// <summary>Works out the throw that would happen now. False when there is nothing to throw or it is not allowed.</summary>
        private bool TryPlan(out Launch launch)
        {
            launch = default;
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
            launch = new Launch(eye + direction * spawnDistance, direction,
                direction * config.ThrowSpeed + Vector3.up * config.UpwardSpeed);
            return true;
        }

        /// <summary>Fills in the flight of the throw that would happen now.</summary>
        internal bool TryPredict(ThrowPrediction prediction)
        {
            if (!TryPlan(out Launch launch))
                return false;
            prediction.Run(launch.Origin, launch.Velocity, damping, reach, flightLayers, transform);
            return true;
        }

        public bool TryThrow()
        {
            if (!TryPlan(out Launch launch) || !inventory.TrySpendBottle())
                return false;

            nextThrowTime = Time.time + config.Cooldown;
            ThrownProjectile projectile = Instantiate(config.ProjectilePrefab, launch.Origin,
                Quaternion.LookRotation(launch.Direction));
            projectile.Launch(launch.Velocity, gameObject, config.ImpactNoiseRadius, config.MaxLifetime);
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
