using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Feeds NavMeshAgent velocity to an Animator. Works without an Animator so a rig can be added later.
    /// Parameters that the controller does not define are skipped.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(NavMeshAgent))]
    public sealed class AgentAnimationDriver : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private string speedParameter = "Speed";
        [SerializeField] private string attackTrigger = "Attack";
        [SerializeField] private string deadBool = "Dead";
        [SerializeField, Min(0f)] private float damping = 0.1f;

        private NavMeshAgent agent;
        private INpcAnimationSource source;
        private int speedHash;
        private int attackHash;
        private int deadHash;
        private bool hasSpeed;
        private bool hasAttack;
        private bool hasDead;

        /// <summary>Planar agent speed in m/s.</summary>
        public float Speed { get; private set; }
        /// <summary>Planar speed divided by the brain's reference speed, clamped to 0..1.</summary>
        public float NormalizedSpeed { get; private set; }

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            source = GetComponent<INpcAnimationSource>();
            if (!animator)
                animator = GetComponentInChildren<Animator>();
            if (!animator || !animator.runtimeAnimatorController)
                return;

            speedHash = Animator.StringToHash(speedParameter);
            attackHash = Animator.StringToHash(attackTrigger);
            deadHash = Animator.StringToHash(deadBool);
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                hasSpeed |= parameter.nameHash == speedHash && parameter.type == AnimatorControllerParameterType.Float;
                hasAttack |= parameter.nameHash == attackHash && parameter.type == AnimatorControllerParameterType.Trigger;
                hasDead |= parameter.nameHash == deadHash && parameter.type == AnimatorControllerParameterType.Bool;
            }
        }

        private void OnEnable()
        {
            if (source != null)
                source.AttackStarted += HandleAttack;
        }

        private void OnDisable()
        {
            if (source != null)
                source.AttackStarted -= HandleAttack;
        }

        private void Update()
        {
            Vector3 velocity = agent.enabled ? agent.velocity : Vector3.zero;
            velocity.y = 0f;
            Speed = velocity.magnitude;
            float reference = source != null ? source.ReferenceSpeed : agent.speed;
            NormalizedSpeed = reference > 0f ? Mathf.Clamp01(Speed / reference) : 0f;

            if (hasSpeed)
                animator.SetFloat(speedHash, NormalizedSpeed, damping, Time.deltaTime);
            if (hasDead)
                animator.SetBool(deadHash, source != null && source.IsDead);
        }

        private void HandleAttack()
        {
            if (hasAttack)
                animator.SetTrigger(attackHash);
        }
    }
}
