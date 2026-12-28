using TheLastSignal.Combat;
using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>Tuning for a thrown distraction object such as the bottle. Values are provisional.</summary>
    [CreateAssetMenu(menuName = "The Last Signal/Throwable")]
    public sealed class ThrowableConfig : ScriptableObject
    {
        [SerializeField] private ThrownProjectile projectilePrefab;
        [Tooltip("Launch speed along the aim direction, in m/s.")]
        [SerializeField, Min(1f)] private float throwSpeed = 14f;
        [Tooltip("Extra upward speed that gives the throw an arc, in m/s.")]
        [SerializeField, Min(0f)] private float upwardSpeed = 2.5f;
        [SerializeField, Min(0.05f)] private float cooldown = 0.8f;
        [Tooltip("Spawn distance in front of the camera target (eye) along the aim direction.")]
        [SerializeField, Min(0.1f)] private float spawnDistance = 0.6f;
        [Tooltip("Aim point is found up to this distance from the camera.")]
        [SerializeField, Min(1f)] private float aimRange = 60f;
        [Tooltip("Hearing radius of the impact noise in meters (GAME_DESIGN.md: bottle 15).")]
        [SerializeField, Min(0f)] private float impactNoiseRadius = 15f;
        [Tooltip("The projectile is removed without noise if it has not hit anything after this time.")]
        [SerializeField, Min(1f)] private float maxLifetime = 8f;
        [Tooltip("Layers that block the spawn point and receive the throw. Exclude the Projectile layer.")]
        [SerializeField] private LayerMask blockingMask = ~((1 << 2) | (1 << 10));

        [Header("Aim preview (hold RMB with the bottle in the hand)")]
        [Tooltip("How far ahead the flight path is drawn, in seconds of flight.")]
        [SerializeField, Range(0.5f, 5f)] private float previewSeconds = 2.4f;
        [Tooltip("Width of the line in meters. The far end is drawn a little wider.")]
        [SerializeField, Range(0.005f, 0.1f)] private float previewWidth = 0.03f;
        [SerializeField] private Color previewColor = new(1f, 0.86f, 0.5f, 0.85f);

        public float PreviewSeconds => previewSeconds;
        public float PreviewWidth => previewWidth;
        public Color PreviewColor => previewColor;
        public ThrownProjectile ProjectilePrefab => projectilePrefab;
        public float ThrowSpeed => throwSpeed;
        public float UpwardSpeed => upwardSpeed;
        public float Cooldown => cooldown;
        public float SpawnDistance => spawnDistance;
        public float AimRange => aimRange;
        public float ImpactNoiseRadius => impactNoiseRadius;
        public float MaxLifetime => maxLifetime;
        public LayerMask BlockingMask => blockingMask;
    }
}
