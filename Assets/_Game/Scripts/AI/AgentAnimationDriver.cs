using TheLastSignal.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Feeds the NPC brain and NavMeshAgent to an Animator. Works without an Animator so a rig can be added later.
    /// Animator contract (agreed with the art side): Speed float 0-1, Attack trigger, Dead bool, IsListening bool,
    /// Hit trigger, Apply Root Motion off. Parameters the controller does not define are skipped; a parameter with the
    /// right name but the wrong type is skipped with one warning. The NavMeshAgent stays the only movement authority.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(NavMeshAgent))]
    public sealed class AgentAnimationDriver : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private string speedParameter = "Speed";
        [SerializeField] private string attackTrigger = "Attack";
        [SerializeField] private string deadBool = "Dead";
        [SerializeField] private string listeningBool = "IsListening";
        [SerializeField] private string hitTrigger = "Hit";
        [SerializeField, Min(0f)] private float damping = 0.1f;

        private NavMeshAgent agent;
        private INpcAnimationSource source;
        private Health health;
        private int speedHash, attackHash, deadHash, listeningHash, hitHash;
        private bool hasSpeed, hasAttack, hasDead, hasDeathClip, hasListening, hasHit;

        /// <summary>Planar agent speed in m/s.</summary>
        public float Speed { get; private set; }
        /// <summary>Planar speed divided by the brain's reference speed, clamped to 0..1.</summary>
        public float NormalizedSpeed { get; private set; }
        /// <summary>
        /// True when a controller with a Dead bool and a death clip is bound, so that clip shows the death and NpcBrain
        /// must not topple the Visual. False for placeholders and for rigs whose controller has no death clip yet:
        /// the bool alone would leave a dead NPC standing.
        /// </summary>
        public bool DrivesDeathPose => hasDead && hasDeathClip && animator && animator.isActiveAndEnabled;

        internal Animator Model => animator;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            source = GetComponent<INpcAnimationSource>();
            health = GetComponent<Health>();
            if (!animator)
                animator = GetComponentInChildren<Animator>();
            if (!animator || !animator.runtimeAnimatorController)
                return;

            // Root motion would fight the NavMeshAgent; movement authority stays with the agent.
            animator.applyRootMotion = false;
            // A chapter that is switched off and on again must find its dead still lying.
            animator.keepAnimatorStateOnDisable = true;
            hasSpeed = Bind(speedParameter, AnimatorControllerParameterType.Float, out speedHash);
            hasAttack = Bind(attackTrigger, AnimatorControllerParameterType.Trigger, out attackHash);
            hasDead = Bind(deadBool, AnimatorControllerParameterType.Bool, out deadHash);
            hasDeathClip = HasDeathClip(animator.runtimeAnimatorController);
            hasListening = Bind(listeningBool, AnimatorControllerParameterType.Bool, out listeningHash);
            hasHit = Bind(hitTrigger, AnimatorControllerParameterType.Trigger, out hitHash);
        }

        private static bool HasDeathClip(RuntimeAnimatorController controller)
        {
            foreach (AnimationClip clip in controller.animationClips)
                if (clip && clip.length > 0.1f && !clip.empty &&
                    (Named(clip, "death") || Named(clip, "dead") || Named(clip, "die") || Named(clip, "dying")))
                    return true;
            return false;

            static bool Named(AnimationClip clip, string part) =>
                clip.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool Bind(string parameterName, AnimatorControllerParameterType type, out int hash)
        {
            hash = Animator.StringToHash(parameterName);
            if (string.IsNullOrEmpty(parameterName))
                return false;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash != hash)
                    continue;
                if (parameter.type == type)
                    return true;
                Debug.LogWarning($"{name}: Animator parameter '{parameterName}' is {parameter.type}, expected {type}. " +
                                 "It is ignored.", this);
                return false;
            }
            return false;
        }

        private void OnEnable()
        {
            ClearTriggers(); // a pooled or re-enabled NPC must not replay an Attack or Hit queued earlier
            if (source != null)
                source.AttackStarted += HandleAttack;
            if (health)
                health.OnChanged += HandleHealthChanged;
        }

        private void OnDisable()
        {
            if (source != null)
                source.AttackStarted -= HandleAttack;
            if (health)
                health.OnChanged -= HandleHealthChanged;
            ClearTriggers();
        }

        private void Update()
        {
            Vector3 velocity = agent.enabled ? agent.velocity : Vector3.zero;
            velocity.y = 0f;
            Speed = velocity.magnitude;
            float reference = source != null ? source.ReferenceSpeed : agent.speed;
            NormalizedSpeed = reference > 0f ? Mathf.Clamp01(Speed / reference) : 0f;

            bool dead = source != null && source.IsDead;
            if (hasSpeed)
                animator.SetFloat(speedHash, NormalizedSpeed, damping, Time.deltaTime);
            if (hasDead)
                animator.SetBool(deadHash, dead);
            if (hasListening)
                animator.SetBool(listeningHash, !dead && source != null && source.IsListening);
        }

        private void HandleAttack()
        {
            if (hasAttack)
                animator.SetTrigger(attackHash);
        }

        private void HandleHealthChanged(int current, int maximum)
        {
            // Health.Previous is the value right before this change, so silent RestoreCurrent calls, pooling and
            // several hits in one frame cannot hide a hit or turn a heal into one. A lethal hit is shown by Dead.
            bool damaged = current < health.Previous;
            if (!damaged || current <= 0 || (source != null && source.IsDead))
            {
                if (current <= 0)
                    ClearTriggers();
                return;
            }

            if (hasHit)
                animator.SetTrigger(hitHash);
        }

        // A queued Attack or Hit must not play after death, disable or pooling.
        private void ClearTriggers()
        {
            if (!animator || !animator.isActiveAndEnabled || !animator.isInitialized)
                return; // an uninitialised Animator starts with default (unset) parameters anyway
            if (hasAttack)
                animator.ResetTrigger(attackHash);
            if (hasHit)
                animator.ResetTrigger(hitHash);
        }
    }
}
