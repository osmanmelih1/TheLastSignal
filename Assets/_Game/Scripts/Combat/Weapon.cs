using System;
using TheLastSignal.Config;
using TheLastSignal.Game;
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
        private GameSession session;
        private float nextShotTime;
        private float reloadEnds;

        public bool IsReloading { get; private set; }
        public float ReloadProgress => IsReloading ? Mathf.Clamp01(1f - (reloadEnds - Time.time) / config.ReloadSeconds) : 0f;
        public event Action<bool> ReloadChanged;
        public event Action<RaycastHit, bool> Impact;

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
            session = FindFirstObjectByType<GameSession>();
            if (!config)
            {
                Debug.LogError("Weapon requires a WeaponConfig.", this);
                enabled = false;
                return;
            }
            if (!TryGetComponent<WeaponFeedback>(out _))
                gameObject.AddComponent<WeaponFeedback>();
        }

        private void OnEnable()
        {
            health.OnDied += EndReload;
            inventory.OnChanged += HandleInventory;
            if (session) session.StateChanged += HandleState;
        }

        private void OnDisable()
        {
            if (health) health.OnDied -= EndReload;
            if (inventory) inventory.OnChanged -= HandleInventory;
            if (session) session.StateChanged -= HandleState;
            EndReload();
        }

        private void HandleInventory()
        {
            if (!inventory.PistolEquipped) EndReload();
        }

        private void HandleState(GameState previous, GameState next)
        {
            if (next is GameState.Won or GameState.Lost) EndReload();
        }

        private bool CanUse => isActiveAndEnabled && config && health && !health.IsDead && inventory &&
            inventory.PistolEquipped && Time.timeScale > 0f && (!session || session.IsPlaying) && !SceneFlow.IsTransitioning;

        public bool TryReload()
        {
            if (!CanUse || IsReloading || !inventory.CanReload)
                return false;

            reloadEnds = Time.time + config.ReloadSeconds;
            IsReloading = true;
            ReloadChanged?.Invoke(true);
            return true;
        }

        private void Update()
        {
            // Scaled time freezes on pause. Snapshots taken mid-reload still contain the original split.
            if (!IsReloading || !CanUse || Time.time < reloadEnds)
                return;

            inventory.FillMagazine();
            EndReload();
        }

        private void EndReload()
        {
            if (!IsReloading) return;
            IsReloading = false;
            ReloadChanged?.Invoke(false);
        }

        public bool TryFire()
        {
            if (!CanUse || !aim || IsReloading || Time.time < nextShotTime)
                return false;
            if (inventory.Loaded == 0)
            {
                nextShotTime = Time.time + config.ShotInterval;
                OnDryFire?.Invoke();
                return false;
            }

            Camera view = Camera.main;
            if (!view)
                return false;

            nextShotTime = Time.time + config.ShotInterval;
            if (!inventory.TrySpendRound()) return false;
            if (aim.TryGetHit(view, config.Range, config.HitMask, QueryTriggerInteraction.Ignore, out RaycastHit hit))
            {
                IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                bool damaged = target is Health body
                    ? body.ApplyDamageFrom(config.Damage, transform.position)
                    : target != null && target.ApplyDamage(config.Damage);
                if (damaged)
                    OnHit?.Invoke(target is Health targetHealth && targetHealth.IsDead);
                Impact?.Invoke(hit, damaged);
            }

            OnFired?.Invoke();
            return true;
        }
    }
}
