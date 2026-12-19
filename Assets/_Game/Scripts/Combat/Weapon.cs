using System;
using TheLastSignal.Config;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Inventory), typeof(PlayerAim), typeof(Health))]
    public sealed class Weapon : MonoBehaviour
    {
        [SerializeField] private WeaponConfig config;

        private Inventory inventory;
        private Health health;
        private PlayerAim aim;
        private float nextShotTime;

        public event Action OnFired;
        /// <summary>Raised when a shot damages a target. The argument is true when the hit was lethal.</summary>
        public event Action<bool> OnHit;
        /// <summary>Raised when the trigger is pulled on an empty weapon (presentation only, no noise).</summary>
        public event Action OnDryFire;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
            aim = GetComponent<PlayerAim>();
            if (!config)
            {
                Debug.LogError("Weapon requires a WeaponConfig.", this);
                enabled = false;
            }
        }

        public bool TryFire()
        {
            if (!isActiveAndEnabled || !config || !health || health.IsDead || !inventory || !aim ||
                Time.timeScale <= 0f || Time.time < nextShotTime || !inventory.HasWeapon)
                return false;
            if (inventory.Ammo == 0)
            {
                nextShotTime = Time.time + config.ShotInterval;
                OnDryFire?.Invoke();
                return false;
            }

            Camera view = Camera.main;
            if (!view)
                return false;

            nextShotTime = Time.time + config.ShotInterval;
            inventory.TrySpendRound();
            if (aim.TryGetHit(view, config.Range, config.HitMask, QueryTriggerInteraction.Ignore, out RaycastHit hit))
            {
                IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && target.ApplyDamage(config.Damage))
                    OnHit?.Invoke(target is Health targetHealth && targetHealth.IsDead);
            }

            OnFired?.Invoke();
            return true;
        }
    }
}
