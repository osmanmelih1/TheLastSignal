using System;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// One scaled-time windup per press. The swing goes where the crosshair points: the direction follows the view until
    /// the damage frame, and the body turns with it (<see cref="PlayerMotor"/>). Animation and weapon meshes never drive
    /// damage.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Inventory), typeof(Health))]
    public sealed class AxeMelee : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damage = 40;
        [SerializeField, Min(0.1f)] private float reach = 1.8f;
        [Tooltip("Full horizontal arc in degrees.")]
        [SerializeField, Range(1f, 180f)] private float angle = 90f;
        [SerializeField, Min(0f)] private float windup = 0.3f;
        [Tooltip("Minimum seconds between swing starts. A pending swing cannot be repeated.")]
        [SerializeField, Min(0.01f)] private float cooldown = 0.9f;
        [SerializeField, Min(0f)] private float noiseRadius = 4f;
        [Tooltip("The body keeps facing the swing this long after the damage frame.")]
        [SerializeField, Min(0f)] private float followThrough = 0.25f;
        [Tooltip("Collider-free axe model shown in the hand until WeaponSocketRig has its own visual. " +
                 "Grip at the origin, +Y along the handle, +Z towards the edge. Optional.")]
        [SerializeField] private GameObject handVisual;

        // A surface beside the shoulder must not turn the swing away from the view. A target within reach may turn it
        // further: at arm's length the shoulder camera looks at it from well to the side.
        private const float AimRange = 12f, MaxAimTurn = 30f, MaxTargetTurn = 65f;

        private readonly MeleeSweep sweep = new();
        private Inventory inventory;
        private Health health;
        private PlayerCamera view;
        private PlayerAim aim;
        private CharacterController body;
        private GameSession session;
        private float strikeAt, readyAt, struckAt = float.NegativeInfinity, contactDistance = 1f;

        public bool IsWindingUp { get; private set; }
        /// <summary>True from the press until the end of the follow-through. The body faces <see cref="Direction"/>.</summary>
        public bool IsSwinging => IsWindingUp || Time.time < struckAt + followThrough;
        /// <summary>From the chest to the point under the crosshair, including up and down.</summary>
        public Vector3 Direction { get; private set; }
        public float Reach => reach;
        /// <summary>Where the head should arrive: what the crosshair covers, or the end of the reach when that is further.</summary>
        public Vector3 Contact => Origin + Direction * contactDistance;
        // The controller centre follows crouch. Never strike from the offset third-person camera.
        public Vector3 Origin => body ? transform.TransformPoint(body.center) : transform.position + Vector3.up;
        public float Windup => windup;
        public float Cooldown => Mathf.Max(windup, cooldown);
        public GameObject HandVisual => handVisual;
        public event Action SwingStarted;
        public event Action SwingCancelled;
        /// <summary>One confirmed impact per damaged target. The bool marks a lethal hit.</summary>
        public event Action<RaycastHit, bool> Impact;
        /// <summary>The swing hurt nobody and ended in a wall or another solid thing.</summary>
        public event Action<RaycastHit> Blocked;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
            view = GetComponent<PlayerCamera>();
            aim = GetComponent<PlayerAim>();
            body = GetComponent<CharacterController>();
            session = FindFirstObjectByType<GameSession>();
        }

        private void OnEnable()
        {
            health.OnDied += Cancel;
            inventory.OnChanged += HandleInventory;
            if (session) session.StateChanged += HandleState;
        }

        private void OnDisable()
        {
            if (health) health.OnDied -= Cancel;
            if (inventory) inventory.OnChanged -= HandleInventory;
            if (session) session.StateChanged -= HandleState;
            Cancel();
        }

        private void HandleInventory()
        {
            if (inventory.Equipped != WeaponSlot.Axe) Cancel();
        }

        private void HandleState(GameState previous, GameState next)
        {
            if (next is GameState.Won or GameState.Lost) Cancel();
        }

        private void Cancel()
        {
            if (!IsWindingUp) return;
            IsWindingUp = false;
            struckAt = float.NegativeInfinity;
            SwingCancelled?.Invoke();
        }

        private bool CanSwing => isActiveAndEnabled && inventory && inventory.Equipped == WeaponSlot.Axe &&
            health && !health.IsDead && !SceneFlow.IsTransitioning;

        public bool TryAttack()
        {
            if (!CanSwing || IsWindingUp || Time.time < readyAt || Time.timeScale <= 0f ||
                (session && !session.IsPlaying))
                return false;

            Direction = FindDirection();
            strikeAt = Time.time + windup;
            readyAt = Time.time + Mathf.Max(windup, cooldown);
            IsWindingUp = true;
            SwingStarted?.Invoke();
            return true;
        }

        // The camera hangs behind one shoulder, so its forward axis passes beside a target that stands close. Aim from
        // the chest at what the crosshair covers instead.
        private Vector3 FindDirection()
        {
            contactDistance = reach * 0.85f;
            if (!view || !view.CameraTarget)
                return transform.forward;
            Vector3 forward = view.CameraTarget.forward;
            if (!aim) return forward;
            Vector3 offset = aim.PointUnderCrosshair(Camera.main, AimRange, out Collider covered) - Origin;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            Vector3 flatView = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude < 0.01f || Vector3.Dot(flat, flatView) <= 0f)
                return forward;
            contactDistance = Mathf.Clamp(offset.magnitude, 0.5f, contactDistance);
            bool atTarget = covered && offset.magnitude <= reach && covered.GetComponentInParent<IDamageable>() != null;
            float limit = atTarget ? MaxTargetTurn : MaxAimTurn;
            float turn = Mathf.Clamp(Vector3.SignedAngle(flatView, flat, Vector3.up), -limit, limit);
            float rise = Mathf.Atan2(offset.y, flat.magnitude) * Mathf.Rad2Deg;
            return Quaternion.LookRotation(Quaternion.AngleAxis(turn, Vector3.up) * flatView) *
                   Quaternion.Euler(-rise, 0f, 0f) * Vector3.forward;
        }

        // Sample after movement and switching, including doors moved by Transform this frame.
        private void LateUpdate()
        {
            if (!IsWindingUp) return;
            if (!CanSwing)
            {
                Cancel();
                return;
            }
            if (Time.timeScale <= 0f || (session && !session.IsPlaying)) return;
            if (view) Direction = FindDirection();
            if (Time.time < strikeAt) return;

            IsWindingUp = false;
            struckAt = Time.time;
            Physics.SyncTransforms();
            sweep.Strike(transform, Origin, Direction, reach, angle, damage, Impact, out RaycastHit wall);
            if (wall.collider) Blocked?.Invoke(wall);
            SoundBus.Publish(transform.position, noiseRadius, SoundKind.Melee, gameObject);
        }
    }
}
