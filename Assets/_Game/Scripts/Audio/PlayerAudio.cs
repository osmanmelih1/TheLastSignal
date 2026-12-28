using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// The player's own sounds, added at runtime by the <see cref="AudioDirector"/>: weapon, dry fire, hit confirm,
    /// footsteps, jump and landing, pain, pickups, kit use and bottle throws. Observes existing events only;
    /// AI noise is published separately by <see cref="PlayerNoise"/> and <see cref="AxeMelee"/>, so a footstep that follows
    /// the foot of the model changes nothing for the enemies.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAudio : MonoBehaviour
    {
        private const float WalkInterval = 0.5f;
        private const float RunInterval = 0.32f;
        private const float CrouchInterval = 0.43f;
        // A crouched step keeps the level it had before the walking steps became louder (0.3 x 0.35).
        private const float CrouchLevel = 0.25f;
        // Running down stairs leaves the ground for a few frames at every step, and the model runs on.
        private const float StepDownSeconds = 0.18f;
        private const float MinimumSpeed = 0.6f;

        private PlayerMotor motor;
        private PlayerStamina stamina;
        private CharacterController controller;
        private Weapon weapon;
        private AxeMelee axe;
        private Health health;
        private Inventory inventory;
        private BottleThrower thrower;
        private int lastHealth, lastAmmo, lastKits, lastBottles;
        private bool lastWeapon, lastAxe, wasGrounded = true;
        private float stepTimer, airTime, fallSpeed, nextBreath;
        private bool winded, jumping;
        private FootContacts feet;

        private static AudioDirector Director => AudioDirector.Instance;

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            stamina = GetComponent<PlayerStamina>();
            controller = GetComponent<CharacterController>();
            weapon = GetComponent<Weapon>();
            axe = GetComponent<AxeMelee>();
            health = GetComponent<Health>();
            inventory = GetComponent<Inventory>();
            thrower = GetComponent<BottleThrower>();
            feet = new FootContacts(GetComponentInChildren<Animator>(), 0.11f, 0.009f);
            Snapshot();
        }

        private void OnEnable()
        {
            if (axe)
            {
                axe.SwingStarted += HandleSwing;
                axe.Impact += HandleMeleeImpact;
                axe.Blocked += HandleBlocked;
            }
            if (weapon)
            {
                weapon.Impact += HandleBullet;
                weapon.OnFired += HandleFired;
                weapon.ReloadChanged += HandleReload;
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
            if (axe)
            {
                axe.SwingStarted -= HandleSwing;
                axe.Impact -= HandleMeleeImpact;
                axe.Blocked -= HandleBlocked;
            }
            if (weapon)
            {
                weapon.Impact -= HandleBullet;
                weapon.OnFired -= HandleFired;
                weapon.ReloadChanged -= HandleReload;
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

        // Refresh after the session restores inventory without events at chapter entry.
        private void Start() => Snapshot();

        private void Snapshot()
        {
            if (health) lastHealth = health.Current;
            if (!inventory) return;
            lastAmmo = inventory.Ammo;
            lastKits = inventory.HealthKits;
            lastBottles = inventory.Bottles;
            lastWeapon = inventory.HasWeapon;
            lastAxe = inventory.HasAxe;
        }

        // Carried-over state is restored right after the scene loads; that is not a pickup.
        private static bool Settled => Director && Time.unscaledTime - Director.SceneStartTime > 0.5f;

        private static void Play(SoundCue cue, float volume = 1f, float pitch = 1f)
        {
            if (Director) Director.Play(cue, volume, pitch);
        }

        private void HandleFired() => Play(SoundCue.Gunshot);
        private void HandleSwing() => Play(SoundCue.AxeSwing);
        private void HandleMeleeImpact(RaycastHit hit, bool lethal)
        {
            HandleHit(lethal);
            At(SoundCue.AxeHit, hit);
        }

        private static void HandleBlocked(RaycastHit wall) => At(SoundCue.AxeBlocked, wall);
        // Bodies answer with their own sound, so only what did not bleed gets the crack of a wall.
        private static void HandleBullet(RaycastHit hit, bool damaged)
        {
            if (!damaged) At(SoundCue.BulletImpact, hit);
        }

        // A little off the surface, so the wall itself does not muffle its own sound.
        private static void At(SoundCue cue, RaycastHit hit)
        {
            if (Director) Director.Play(cue, hit.point + hit.normal * 0.12f, null);
        }

        private void HandleReload(bool active)
        {
            if (active) Play(SoundCue.Reload);
            else if (Director) Director.StopCue(SoundCue.Reload);
        }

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
                if ((inventory.HasWeapon && !lastWeapon) || (inventory.HasAxe && !lastAxe)) Play(SoundCue.PickupWeapon);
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
            // Keep the audible source just off the struck face. AI still receives the exact contact.
            Vector3 offset = projectile ? Vector3.ClampMagnitude(projectile.transform.position - point, 0.12f) : Vector3.zero;
            if (Director) Director.Play(SoundCue.BottleBreak, point + offset, null);
        }

        private void LateUpdate()
        {
            if (!motor || !health || health.IsDead || Time.deltaTime <= 0f) return;
            Breathe();
            bool grounded = motor.IsGrounded;
            float vertical = controller ? controller.velocity.y : 0f;
            if (wasGrounded && !grounded && vertical > 1f)
            {
                Play(SoundCue.Jump);
                jumping = true;
            }
            bool tracks = feet.Tracks, down = tracks && feet.Step();
            if (!grounded)
            {
                airTime += Time.deltaTime;
                fallSpeed = Mathf.Max(fallSpeed, -vertical);
            }
            else
            {
                if (!wasGrounded && airTime > 0.25f)
                {
                    if (Settled) Play(SoundCue.Land, Mathf.Clamp(0.5f + fallSpeed * 0.06f, 0.5f, 1f));
                    feet.Landed();
                    down = false;
                }
                airTime = 0f;
                fallSpeed = 0f;
                jumping = false;
            }
            wasGrounded = grounded;

            if (jumping || airTime > StepDownSeconds || motor.PlanarSpeed < MinimumSpeed)
            {
                stepTimer = 0f;
                return;
            }
            bool running = motor.IsSprinting;
            if (!tracks)
            {
                // No rigged model: a clock instead of the feet.
                stepTimer += Time.deltaTime;
                down = grounded && stepTimer >= (motor.IsCrouching ? CrouchInterval : running ? RunInterval : WalkInterval);
                if (down) stepTimer = 0f;
            }
            if (down) Play(running ? SoundCue.StepRun : SoundCue.StepWalk, motor.IsCrouching ? CrouchLevel : 1f);
        }

        // Only what the player hears of themselves. It is no event of the SoundBus: enemies hear the steps of a run, not this.
        private void Breathe()
        {
            if (!stamina) return;
            float ratio = stamina.Ratio;
            if (ratio <= 0.3f) winded = true;
            else if (ratio >= 0.75f) winded = false;
            bool hard = stamina.IsExhausted || ratio <= 0.3f, some = winded || motor.IsSprinting && ratio < 0.6f;
            if (!hard && !some)
            {
                nextBreath = Mathf.Max(nextBreath, Time.time + 0.2f);
                return;
            }
            if (Time.time < nextBreath || !Settled) return;
            if (hard) Play(SoundCue.PlayerBreath, Mathf.Lerp(1f, 0.6f, ratio / 0.3f));
            else Play(SoundCue.PlayerRecover, Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(0.3f, 0.75f, ratio)));
            nextBreath = Time.time + (hard ? Random.Range(0.95f, 1.1f) : motor.IsSprinting ? Random.Range(1.5f, 1.7f) : Random.Range(1.75f, 2.1f));
        }
    }
}
