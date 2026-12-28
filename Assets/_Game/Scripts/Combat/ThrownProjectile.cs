using System;
using TheLastSignal.Audio;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// A physical thrown object (bottle). Flies on its Rigidbody, ignores the thrower's colliders and on
    /// its first valid collision publishes exactly one <see cref="SoundBus"/> event at the contact point,
    /// then breaks. Hearing NPCs investigate that point, never the thrower.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(Collider))]
    public sealed class ThrownProjectile : MonoBehaviour
    {
        [SerializeField] private SoundKind impactKind = SoundKind.BottleImpact;

        private Rigidbody body;
        private Collider[] ownColliders;
        private Transform thrower;
        private float noiseRadius;
        private float expiresAt;
        private bool launched;

        public bool HasImpacted { get; private set; }
        public Vector3 ImpactPoint { get; private set; }
        public Transform Thrower => thrower;

        /// <summary>
        /// Distance from the centre to the surface, averaged over every way the tumbling bottle can be turned. Works on the
        /// prefab too, whose colliders have no bounds yet.
        /// </summary>
        public float AverageReach
        {
            get
            {
                if (!TryGetComponent(out CapsuleCollider capsule)) return 0.1f;
                Vector3 scale = transform.localScale;
                int axis = capsule.direction;
                float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]), Mathf.Abs(scale[(axis + 2) % 3]));
                return radius + 0.5f * Mathf.Max(0f, capsule.height * Mathf.Abs(scale[axis]) * 0.5f - radius);
            }
        }

        /// <summary>Raised once, with the impact point, when the projectile breaks.</summary>
        public event Action<ThrownProjectile, Vector3> Impacted;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            ownColliders = GetComponentsInChildren<Collider>();
            // Fast, small object: continuous detection keeps it from passing through thin walls.
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <summary>Starts the flight. Can be called once.</summary>
        public void Launch(Vector3 velocity, GameObject owner, float impactNoiseRadius, float lifetime)
        {
            if (launched)
                return;

            launched = true;
            thrower = owner ? owner.transform : null;
            noiseRadius = impactNoiseRadius;
            expiresAt = Time.time + lifetime;

            // No instant collision with the player who threw it, whatever the layer matrix says.
            if (owner)
            {
                foreach (Collider other in owner.GetComponentsInChildren<Collider>())
                foreach (Collider own in ownColliders)
                    Physics.IgnoreCollision(own, other, true);
            }

            body.linearVelocity = velocity;
            body.angularVelocity = UnityEngine.Random.onUnitSphere * 8f;
        }

        private void Update()
        {
            if (launched && !HasImpacted && Time.time >= expiresAt)
                Destroy(gameObject);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!launched || HasImpacted || IsThrower(collision.collider))
                return;

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Break(point);
        }

        private bool IsThrower(Collider other) => thrower && other.transform.IsChildOf(thrower);

        private void Break(Vector3 point)
        {
            // Set before publishing so a re-entrant collision or listener cannot cause a second event.
            HasImpacted = true;
            ImpactPoint = point;
            foreach (Collider own in ownColliders)
                own.enabled = false;
            body.isKinematic = true;

            SoundBus.Publish(point, noiseRadius, impactKind, gameObject);
            Impacted?.Invoke(this, point);
            Destroy(gameObject);
        }
    }
}
