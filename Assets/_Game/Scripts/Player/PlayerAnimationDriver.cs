using TheLastSignal.Combat;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Feeds player movement and combat state to an Animator on the visual model (contract K-02 in
    /// ASSET-INTEGRATION-HANDOFF-01/ANIMATOR_CONTRACT.csv). Read-only towards gameplay: it only listens to PlayerMotor,
    /// PlayerCamera, Weapon, AxeMelee, BottleThrower, Health, Inventory and WeaponSocketRig. Works without an Animator.
    /// Parameters the controller does not define are skipped; a parameter with the right name but the wrong type is
    /// skipped with one warning. Root motion is forced off: the CharacterController stays the only movement authority.
    /// Parameters: Speed, MoveX, MoveY, Aim (float), Grounded, Crouch, Reload, Dead (bool), Armed (int),
    /// Fire, Melee, Throw, Heal, Hit (trigger).
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMotor))]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        [Tooltip("Animator on the model under Visual. Empty: the first Animator in children.")]
        [SerializeField] private Animator animator;
        [Tooltip("Transform MoveX/MoveY are measured against. Empty: the Animator's transform.")]
        [SerializeField] private Transform facing;
        [SerializeField, Min(0f)] private float damping = 0.1f;
        [Tooltip("Running down stairs leaves the ground for a few frames at every step. A drop shorter than this keeps the running pose; a jump shows at once.")]
        [SerializeField, Min(0f)] private float stepDownSeconds = 0.18f;

        [Header("Parameter names")]
        [SerializeField] private string speedFloat = "Speed";
        [SerializeField] private string moveXFloat = "MoveX";
        [SerializeField] private string moveYFloat = "MoveY";
        [SerializeField] private string aimFloat = "Aim";
        [SerializeField] private string groundedBool = "Grounded";
        [SerializeField] private string crouchBool = "Crouch";
        [SerializeField] private string reloadBool = "Reload";
        [SerializeField] private string deadBool = "Dead";
        [SerializeField] private string armedInt = "Armed";
        [SerializeField] private string fireTrigger = "Fire";
        [SerializeField] private string meleeTrigger = "Melee";
        [SerializeField] private string throwTrigger = "Throw";
        [SerializeField] private string healTrigger = "Heal";
        [SerializeField] private string hitTrigger = "Hit";

        private PlayerMotor motor;
        private PlayerCamera playerCamera;
        private Weapon weapon;
        private AxeMelee axe;
        private BottleThrower thrower;
        private Health health;
        private Inventory inventory;
        private WeaponSocketRig sockets;

        private int speedHash, moveXHash, moveYHash, aimHash, groundedHash, crouchHash, reloadHash, deadHash,
            armedHash, fireHash, meleeHash, throwHash, healHash, hitHash;
        private bool hasSpeed, hasMoveX, hasMoveY, hasAim, hasGrounded, hasCrouch, hasReload, hasDead, hasArmed,
            hasFire, hasMelee, hasThrow, hasHeal, hasHit;
        private bool bound;
        private CharacterController body;
        private float airTime;
        private const float JumpRise = 1f; // m/s upwards; the same limit the jump sound uses

        /// <summary>Planar speed divided by the sprint speed, clamped to 0..1 (Speed parameter).</summary>
        public float NormalizedSpeed { get; private set; }
        /// <summary>Armed value sent to the Animator (0 none, 1 pistol, 2 axe, 3 medkit, 4 bottle).</summary>
        public WeaponSlot Armed { get; private set; }

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            body = GetComponent<CharacterController>();
            playerCamera = GetComponent<PlayerCamera>();
            weapon = GetComponent<Weapon>();
            axe = GetComponent<AxeMelee>();
            thrower = GetComponent<BottleThrower>();
            health = GetComponent<Health>();
            inventory = GetComponent<Inventory>();
            sockets = GetComponent<WeaponSocketRig>();
            if (!animator)
                animator = GetComponentInChildren<Animator>();
            if (!animator || !animator.runtimeAnimatorController)
                return; // placeholder capsule: nothing to drive

            animator.applyRootMotion = false;
            if (!facing)
                facing = animator.transform;
            hasSpeed = Bind(speedFloat, AnimatorControllerParameterType.Float, out speedHash);
            hasMoveX = Bind(moveXFloat, AnimatorControllerParameterType.Float, out moveXHash);
            hasMoveY = Bind(moveYFloat, AnimatorControllerParameterType.Float, out moveYHash);
            hasAim = Bind(aimFloat, AnimatorControllerParameterType.Float, out aimHash);
            hasGrounded = Bind(groundedBool, AnimatorControllerParameterType.Bool, out groundedHash);
            hasCrouch = Bind(crouchBool, AnimatorControllerParameterType.Bool, out crouchHash);
            hasReload = Bind(reloadBool, AnimatorControllerParameterType.Bool, out reloadHash);
            hasDead = Bind(deadBool, AnimatorControllerParameterType.Bool, out deadHash);
            hasArmed = Bind(armedInt, AnimatorControllerParameterType.Int, out armedHash);
            hasFire = Bind(fireTrigger, AnimatorControllerParameterType.Trigger, out fireHash);
            hasMelee = Bind(meleeTrigger, AnimatorControllerParameterType.Trigger, out meleeHash);
            hasThrow = Bind(throwTrigger, AnimatorControllerParameterType.Trigger, out throwHash);
            hasHeal = Bind(healTrigger, AnimatorControllerParameterType.Trigger, out healHash);
            hasHit = Bind(hitTrigger, AnimatorControllerParameterType.Trigger, out hitHash);
            bound = true;
        }

        private bool Bind(string parameterName, AnimatorControllerParameterType type, out int hash)
        {
            hash = Animator.StringToHash(parameterName ?? string.Empty);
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
            ClearTriggers();
            if (axe)
            {
                axe.SwingStarted += HandleSwing;
                axe.SwingCancelled += ClearMelee;
            }
            if (weapon)
            {
                weapon.OnFired += HandleFired;
                weapon.ReloadChanged += HandleReloadChanged;
            }
            if (thrower)
                thrower.OnThrown += HandleThrown;
            if (inventory)
                inventory.OnKitUsed += HandleHealed;
            if (health)
                health.OnChanged += HandleHealthChanged;
        }

        private void OnDisable()
        {
            if (axe)
            {
                axe.SwingStarted -= HandleSwing;
                axe.SwingCancelled -= ClearMelee;
            }
            if (weapon)
            {
                weapon.OnFired -= HandleFired;
                weapon.ReloadChanged -= HandleReloadChanged;
            }
            if (thrower)
                thrower.OnThrown -= HandleThrown;
            if (inventory)
                inventory.OnKitUsed -= HandleHealed;
            if (health)
                health.OnChanged -= HandleHealthChanged;
            ClearTriggers();
        }

        private float? directed;

        /// <summary>A cutscene moves the body: upright, empty hands, walking at this pace. Null gives it back to the motor.</summary>
        internal void Direct(float? pace) => directed = pace;

        private void Update()
        {
            if (directed.HasValue)
            {
                Follow(directed.Value);
                return;
            }
            Vector3 planar = motor.PlanarVelocity;
            float reference = motor.SprintSpeed;
            NormalizedSpeed = reference > 0f ? Mathf.Clamp01(planar.magnitude / reference) : 0f;
            Armed = sockets ? sockets.Equipped : inventory ? inventory.Equipped : WeaponSlot.None;
            if (!bound || !animator)
                return;

            float dt = Time.deltaTime;
            bool dead = health && health.IsDead;
            // Defeat stops the game time in the same frame; without this the body would freeze on its feet.
            AnimatorUpdateMode clock = dead ? AnimatorUpdateMode.UnscaledTime : AnimatorUpdateMode.Normal;
            if (animator.updateMode != clock)
                animator.updateMode = clock;
            if (hasSpeed)
                animator.SetFloat(speedHash, NormalizedSpeed, damping, dt);
            if ((hasMoveX || hasMoveY) && facing)
            {
                // Relative to the model's facing; while aiming or just after a shot the model faces the camera yaw, so this is camera-relative.
                Vector3 local = facing.InverseTransformDirection(planar);
                local = reference > 0f ? Vector3.ClampMagnitude(local / reference, 1f) : Vector3.zero;
                if (hasMoveX) animator.SetFloat(moveXHash, local.x, damping, dt);
                if (hasMoveY) animator.SetFloat(moveYHash, local.z, damping, dt);
            }
            if (hasAim)
                animator.SetFloat(aimHash, playerCamera && Armed == WeaponSlot.Pistol ? Mathf.Max(playerCamera.AimWeight, motor.ShotWeight) : 0f);
            bool rising = !motor.IsGrounded && body && body.velocity.y > JumpRise;
            airTime = motor.IsGrounded ? 0f : rising ? stepDownSeconds : airTime + dt;
            if (hasGrounded)
                animator.SetBool(groundedHash, motor.IsGrounded || airTime < stepDownSeconds);
            if (hasCrouch)
                animator.SetBool(crouchHash, motor.IsCrouching);
            if (hasReload)
                animator.SetBool(reloadHash, !dead && weapon && weapon.IsReloading);
            if (hasDead)
                animator.SetBool(deadHash, dead);
            if (hasArmed)
                animator.SetInteger(armedHash, (int)Armed);
        }

        private void Follow(float pace)
        {
            NormalizedSpeed = motor.SprintSpeed > 0f ? Mathf.Clamp01(pace / motor.SprintSpeed) : 0f;
            Armed = WeaponSlot.None;
            if (!bound || !animator) return;
            float dt = Time.deltaTime;
            if (hasSpeed) animator.SetFloat(speedHash, NormalizedSpeed, damping, dt);
            if (hasMoveX) animator.SetFloat(moveXHash, 0f, damping, dt);
            if (hasMoveY) animator.SetFloat(moveYHash, NormalizedSpeed, damping, dt);
            if (hasAim) animator.SetFloat(aimHash, 0f);
            if (hasGrounded) animator.SetBool(groundedHash, true);
            if (hasCrouch) animator.SetBool(crouchHash, false);
            if (hasReload) animator.SetBool(reloadHash, false);
            if (hasArmed) animator.SetInteger(armedHash, (int)WeaponSlot.None);
        }

        private void HandleSwing()
        {
            if (hasMelee && animator && !(health && health.IsDead))
                animator.SetTrigger(meleeHash);
        }

        private void ClearMelee()
        {
            if (hasMelee && animator && animator.isActiveAndEnabled && animator.isInitialized)
                animator.ResetTrigger(meleeHash);
        }

        private void HandleFired()
        {
            if (hasFire && !(health && health.IsDead))
                animator.SetTrigger(fireHash);
        }

        private void HandleReloadChanged(bool reloading)
        {
            if (hasReload)
                animator.SetBool(reloadHash, reloading && !(health && health.IsDead));
        }

        private void HandleThrown(ThrownProjectile projectile)
        {
            if (hasThrow && !(health && health.IsDead))
                animator.SetTrigger(throwHash);
        }

        private void HandleHealed()
        {
            if (hasHeal && !(health && health.IsDead))
                animator.SetTrigger(healHash);
        }

        private void HandleHealthChanged(int current, int maximum)
        {
            if (current <= 0)
            {
                ClearTriggers(); // Queued actions must not play over the death clip.
                return;
            }
            if (hasHit && current < health.Previous)
                animator.SetTrigger(hitHash);
        }

        private void ClearTriggers()
        {
            if (!bound || !animator || !animator.isActiveAndEnabled || !animator.isInitialized)
                return;
            if (hasFire) animator.ResetTrigger(fireHash);
            if (hasMelee) animator.ResetTrigger(meleeHash);
            if (hasThrow) animator.ResetTrigger(throwHash);
            if (hasHeal) animator.ResetTrigger(healHash);
            if (hasHit) animator.ResetTrigger(hitHash);
        }
    }
}
