using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>Publishes the player's footstep and gunshot noise to the <see cref="SoundBus"/>.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMotor), typeof(Health))]
    public sealed class PlayerNoise : MonoBehaviour
    {
        [SerializeField] private NoiseConfig config;

        private PlayerMotor motor;
        private Health health;
        private Weapon weapon;
        private float stepTimer;

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            health = GetComponent<Health>();
            weapon = GetComponent<Weapon>();
            if (!config)
            {
                Debug.LogError("PlayerNoise requires a NoiseConfig.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (weapon)
                weapon.OnFired += HandleFired;
        }

        private void OnDisable()
        {
            if (weapon)
                weapon.OnFired -= HandleFired;
        }

        private void HandleFired()
        {
            if (config)
                SoundBus.Publish(transform.position, config.GunshotRadius, SoundKind.Gunshot, gameObject);
        }

        private void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            if (health.IsDead || !motor.IsGrounded || motor.PlanarSpeed < config.MinimumMoveSpeed)
            {
                stepTimer = 0f;
                return;
            }

            bool running = motor.IsSprinting;
            stepTimer += Time.deltaTime;
            float interval = motor.IsCrouching ? config.CrouchStepInterval : running ? config.RunStepInterval : config.WalkStepInterval;
            if (stepTimer < interval)
                return;

            stepTimer = 0f;
            float radius = motor.IsCrouching ? config.CrouchRadius : running ? config.RunRadius : config.WalkRadius;
            SoundBus.Publish(transform.position, radius,
                running ? SoundKind.Run : SoundKind.Walk, gameObject);
        }
    }
}
