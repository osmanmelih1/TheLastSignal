using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Turns the upper body of the rigged player so the pistol in its hand points where the view points. The aim clip
    /// holds the pistol level and straight ahead; the pitch of the view and the sway of the hips are added here, after
    /// the Animator. Presentation only: shots still come from Weapon and PlayerAim. Does nothing without a rigged model.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerCamera))]
    public sealed class PlayerAimPose : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [Tooltip("Largest correction in degrees, so the back never folds when the view looks straight up or down.")]
        [SerializeField, Range(0f, 80f)] private float limit = 50f;
        [Tooltip("How far the muzzle jumps up with a shot, in degrees, and how long that takes to fade.")]
        [SerializeField, Range(0f, 15f)] private float kick = 6f;
        [SerializeField, Min(0.01f)] private float kickFade = 0.09f;
        [Tooltip("Seconds the arm needs to draw the pistol. The back waits for it instead of following the hand to the holster.")]
        [SerializeField, Min(0.01f)] private float drawSeconds = 0.6f;

        private PlayerCamera view;
        private PlayerMotor motor;
        private WeaponSocketRig sockets;
        private Combat.Health health;
        private Combat.Weapon weapon;
        private Transform chest;
        private float firedAt = -10f, heldFor;

        private void Awake()
        {
            view = GetComponent<PlayerCamera>();
            motor = GetComponent<PlayerMotor>();
            sockets = GetComponent<WeaponSocketRig>();
            health = GetComponent<Combat.Health>();
            weapon = GetComponent<Combat.Weapon>();
            if (!animator || !animator.isHuman) return;
            // Not the lower spine: in this skeleton the thighs hang below it and would turn too.
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        }

        private void OnEnable()
        {
            if (weapon) weapon.OnFired += HandleFired;
        }

        private void OnDisable()
        {
            if (weapon) weapon.OnFired -= HandleFired;
        }

        private void HandleFired() => firedAt = Time.time;

        private void LateUpdate()
        {
            bool held = sockets && sockets.ShowsInHand(WeaponSlot.Pistol);
            heldFor = held ? heldFor + Time.deltaTime : 0f;
            float weight = Mathf.Max(view.AimWeight, motor ? motor.ShotWeight : 0f); // aimed, or raised by a shot from the hip
            if (!chest || !held || (health && health.IsDead) ||
                !animator.isActiveAndEnabled || !view.CameraTarget || weight <= 0f || Time.timeScale <= 0f) return;
            Transform hand = sockets.HandSocketOf(WeaponSlot.Pistol);
            float jump = kick * Mathf.Exp(-(Time.time - firedAt) / kickFade);
            Vector3 along = Quaternion.AngleAxis(-jump, view.CameraTarget.right) * view.CameraTarget.forward;
            Quaternion turn = Quaternion.FromToRotation(hand.forward, along);
            turn = Quaternion.RotateTowards(Quaternion.identity, turn, limit);
            float drawn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(drawSeconds * 0.6f, drawSeconds, heldFor));
            chest.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight * drawn) * chest.rotation;
        }
    }
}
