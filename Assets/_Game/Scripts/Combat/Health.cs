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
        public bool IsDead => Current == 0;

        public event Action<int, int> OnChanged;
        public event Action OnDied;

        private void Awake() => Current = Maximum;

        public bool ApplyDamage(int amount)
        {
            if (amount <= 0 || IsDead)
                return false;

            Current = Mathf.Max(0, Current - amount);
            bool lethal = IsDead;
            OnChanged?.Invoke(Current, Maximum);
            if (lethal)
                OnDied?.Invoke();
            return true;
        }

        public bool Heal(int amount)
        {
            if (amount <= 0 || IsDead || Current >= Maximum)
                return false;

            Current += Mathf.Min(amount, Maximum - Current);
            OnChanged?.Invoke(Current, Maximum);
            return true;
        }
    }
}
