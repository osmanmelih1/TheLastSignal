using System;
using UnityEngine;

namespace TheLastSignal.Combat
{
    [DisallowMultipleComponent]
    public sealed class Health : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1)] private int maxHealth = 100;

        public int Maximum => maxHealth;
        public int Current { get; private set; }
        /// <summary>Health just before the latest OnChanged (damage or heal); lets listeners tell the two apart.</summary>
        public int Previous { get; private set; }
        public bool IsDead => Current == 0;

        public event Action<int, int> OnChanged;
        public event Action OnDied;
        public event Action<Vector3> HitFrom;

        // Only surviving targets receive a location. Environmental damage has no attacker.
        public bool ApplyDamageFrom(int amount, Vector3 origin)
        {
            if (!ApplyDamage(amount)) return false;
            if (!IsDead) HitFrom?.Invoke(origin);
            return true;
        }

        private void Awake() => Current = Maximum;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Refuses all damage while the developer panel asks for it. Not part of release builds.</summary>
        internal bool Immune { get; set; }
#endif

        public bool ApplyDamage(int amount)
        {
            if (amount <= 0 || IsDead)
                return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Immune)
                return false;
#endif

            Previous = Current;
            Current = Mathf.Max(0, Current - amount);
            bool lethal = IsDead;
            OnChanged?.Invoke(Current, Maximum);
            if (lethal)
                OnDied?.Invoke();
            return true;
        }

        /// <summary>
        /// Sets the current health without raising events, for carrying the state into the next chapter. Call it
        /// before listeners take their initial snapshot in Start. Never restores a dead state.
        /// </summary>
        public void RestoreCurrent(int value) => Current = Mathf.Clamp(value, 1, Maximum);

        public bool Heal(int amount)
        {
            if (amount <= 0 || IsDead || Current >= Maximum)
                return false;

            Previous = Current;
            Current += Mathf.Min(amount, Maximum - Current);
            OnChanged?.Invoke(Current, Maximum);
            return true;
        }
    }
}
