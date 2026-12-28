using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>Tunable NPC movement, perception and attack values shared by every instance of a type.</summary>
    [CreateAssetMenu(menuName = "The Last Signal/NPC")]
    public class NpcConfig : ScriptableObject
    {
        [Header("Movement (m/s)")]
        [SerializeField, Min(0.1f)] private float patrolSpeed = 2f;
        [SerializeField, Min(0.1f)] private float investigateSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 6.5f;
        [SerializeField, Min(0.05f)] private float arriveDistance = 0.6f;
        [SerializeField, Min(0f)] private float patrolWaitTime = 1f;
        [Tooltip("Minimum time between path requests while chasing.")]
        [SerializeField, Min(0.05f)] private float repathInterval = 0.2f;
        [Tooltip("Seconds without progress before a stuck agent gives up on its destination.")]
        [SerializeField, Min(0.5f)] private float stuckTime = 2f;

        [Header("Vision")]
        [SerializeField, Min(0.5f)] private float viewDistance = 18f;
        [SerializeField, Range(1f, 360f)] private float viewAngle = 110f;
        [SerializeField, Min(0f)] private float eyeHeight = 1.6f;
        [Tooltip("Layers that block sight plus the target's layer.")]
        [SerializeField] private LayerMask sightMask = Physics.DefaultRaycastLayers;

        [Header("Hearing")]
        [Tooltip("Multiplies every sound radius. Above 1 hears further.")]
        [SerializeField, Min(0f)] private float hearingMultiplier = 1f;

        [Header("Attack")]
        [SerializeField, Min(0.1f)] private float attackRange = 1.6f;
        [SerializeField, Min(1)] private int attackDamage = 15;
        [Tooltip("Telegraph before the hit lands. The hit applies once, at the end.")]
        [SerializeField, Min(0f)] private float attackWindup = 0.35f;
        [SerializeField, Min(0.05f)] private float attackCooldown = 1.2f;

        [Header("Losing the target")]
        [Tooltip("Time without sight, or for hearing-led NPCs without an accepted sound, before a chase turns into a search.")]
        [SerializeField, Min(0f)] private float loseSightDelay = 0.5f;
        [SerializeField, Min(0f)] private float investigateWaitTime = 3f;
        [Tooltip("Time spent looking around the last known place. Counts from the arrival there.")]
        [SerializeField, Min(0f)] private float searchDuration = 6f;
        [SerializeField, Min(0.5f)] private float searchRadius = 5f;

        public float PatrolSpeed => patrolSpeed;
        public float InvestigateSpeed => investigateSpeed;
        public float ChaseSpeed => chaseSpeed;
        public float ArriveDistance => arriveDistance;
        public float PatrolWaitTime => patrolWaitTime;
        public float RepathInterval => repathInterval;
        public float StuckTime => stuckTime;
        public float ViewDistance => viewDistance;
        public float ViewAngle => viewAngle;
        public float EyeHeight => eyeHeight;
        public LayerMask SightMask => sightMask;
        public float HearingMultiplier => hearingMultiplier;
        public float AttackRange => attackRange;
        public int AttackDamage => attackDamage;
        public float AttackWindup => attackWindup;
        public float AttackCooldown => attackCooldown;
        public float LoseSightDelay => loseSightDelay;
        public float InvestigateWaitTime => investigateWaitTime;
        public float SearchDuration => searchDuration;
        public float SearchRadius => searchRadius;
    }
}
