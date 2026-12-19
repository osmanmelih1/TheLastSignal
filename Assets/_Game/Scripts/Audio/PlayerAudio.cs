using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// The player's own sounds, added at runtime by the <see cref="AudioDirector"/>: weapon, dry fire, hit confirm,
    /// footsteps, jump and landing, pain, pickups, kit use and bottle throws. Observes existing events only;
    /// AI noise is still published by <see cref="PlayerNoise"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAudio : MonoBehaviour
    {
        private const float WalkInterval = 0.5f;
        private const float RunInterval = 0.32f;
        private const float MinimumSpeed = 0.6f;

        private PlayerMotor motor;
        private CharacterController controller;
        private Weapon weapon;
        private Health health;
        private Inventory inventory;
        private BottleThrower thrower;
        private int lastHealth, lastAmmo, lastKits, lastBottles;
        private bool lastWeapon, wasGrounded = true;
        private float stepTimer, airTime, fallSpeed;

        private static AudioDirector Director => AudioDirector.Instance;

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            controller = GetComponent<CharacterController>();
            weapon = GetComponent<Weapon>();
            health = GetComponent<Health>();
            inventory = GetComponent<Inventory>();
            thrower = GetComponent<BottleThrower>();
            Snapshot();
        }

        private void OnEnable()
        {
            if (weapon)
            {
                weapon.OnFired += HandleFired;
                weapon.OnDryFire += HandleDryFire;
                weapon.OnHit += HandleHit;
            }
            if (health)
            {
                health.OnChanged += HandleHealth;
                health.OnDied += HandleDied;
            }
            if (inventory)
            {
                inventory.OnChanged += HandleInventory;
                inventory.OnQuestItemAdded += HandleQuestItem;
            }
            if (thrower)
                thrower.OnThrown += HandleThrown;
        }

        private void OnDisable()
        {
            if (weapon)
            {
                weapon.OnFired -= HandleFired;
                weapon.OnDryFire -= HandleDryFire;
                weapon.OnHit -= HandleHit;
            }
            if (health)
            {
                health.OnChanged -= HandleHealth;
                health.OnDied -= HandleDied;
            }
            if (inventory)
            {
                inventory.OnChanged -= HandleInventory;
                inventory.OnQuestItemAdded -= HandleQuestItem;
            }
            if (thrower)
                thrower.OnThrown -= HandleThrown;
        }

        private void Snapshot()
        {
            if (health) lastHealth = health.Current;
            if (!inventory) return;
            lastAmmo = inventory.Ammo;
            lastKits = inventory.HealthKits;
            lastBottles = inventory.Bottles;
            lastWeapon = inventory.HasWeapon;
        }

        // Carried-over state is restored right after the scene loads; that is not a pickup.
        private static bool Settled => Director && Time.unscaledTime - Director.SceneStartTime > 0.5f;

        private static void Play(SoundCue cue, float volume = 1f, float pitch = 1f)
        {
            if (Director) Director.Play(cue, volume, pitch);
        }

        private void HandleFired() => Play(SoundCue.Gunshot);
        private void HandleDryFire() => Play(SoundCue.DryFire);
        private void HandleHit(bool lethal) => Play(SoundCue.Hitmarker, 1f, lethal ? 0.8f : 1f);

        private void HandleHealth(int current, int maximum)
        {
            if (current < lastHealth && current > 0 && Settled)
                Play(SoundCue.PlayerHurt);
            lastHealth = current;
        }

        private void HandleDied() => Play(SoundCue.PlayerDeath);

        private void HandleInventory()
        {
            if (!inventory) return;
            if (Settled)
            {
                if (inventory.HasWeapon && !lastWeapon) Play(SoundCue.PickupWeapon);
                else if (inventory.Ammo > lastAmmo) Play(SoundCue.PickupAmmo);
                if (inventory.HealthKits > lastKits) Play(SoundCue.PickupKit);
                else if (inventory.HealthKits < lastKits) Play(SoundCue.KitUse);
                if (inventory.Bottles > lastBottles) Play(SoundCue.PickupItem);
            }
            Snapshot();
        }

        private void HandleQuestItem(string id)
        {
            if (Settled) Play(SoundCue.PickupItem);
        }

        private void HandleThrown(ThrownProjectile projectile)
        {
            Play(SoundCue.BottleThrow);
            if (projectile)
                projectile.Impacted += HandleImpact;
        }

        private void HandleImpact(ThrownProjectile projectile, Vector3 point)
        {
            if (projectile) projectile.Impacted -= HandleImpact;
            if (Director) Director.Play(SoundCue.BottleBreak, point, null);
        }

        private void Update()
        {
            if (!motor || !health || health.IsDead || Time.deltaTime <= 0f) return;
            bool grounded = motor.IsGrounded;
            float vertical = controller ? controller.velocity.y : 0f;
            if (wasGrounded && !grounded && vertical > 1f)
                Play(SoundCue.Jump);
            if (!grounded)
            {
                airTime += Time.deltaTime;
                fallSpeed = Mathf.Max(fallSpeed, -vertical);
            }
            else
            {
                if (!wasGrounded && airTime > 0.25f && Settled)
                    Play(SoundCue.Land, Mathf.Clamp(0.5f + fallSpeed * 0.06f, 0.5f, 1f));
                airTime = 0f;
                fallSpeed = 0f;
            }
            wasGrounded = grounded;

            if (!grounded || motor.PlanarSpeed < MinimumSpeed)
            {
                stepTimer = 0f;
                return;
            }
            bool running = motor.IsSprinting;
            stepTimer += Time.deltaTime;
            if (stepTimer < (running ? RunInterval : WalkInterval)) return;
            stepTimer = 0f;
            Play(running ? SoundCue.StepRun : SoundCue.StepWalk);
        }
    }
}
