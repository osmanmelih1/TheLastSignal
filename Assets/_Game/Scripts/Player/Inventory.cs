using System;
using System.Collections.Generic;
using TheLastSignal.Combat;
using UnityEngine;

namespace TheLastSignal.Player
{
    [DisallowMultipleComponent]
    public sealed class Inventory : MonoBehaviour
    {
        [SerializeField, Min(0)] private int startingAmmo = 12;
        [SerializeField, Min(1)] private int ammoCapacity = 60;
        [SerializeField, Min(1)] private int kitCapacity = 3;
        [SerializeField, Min(1)] private int healingPerKit = 35;
        [SerializeField, Min(1)] private int bottleCapacity = 3;

        private readonly HashSet<string> questItems = new();

        public int Ammo { get; private set; }
        public int HealthKits { get; private set; }
        public int Bottles { get; private set; }
        public int BottleCapacity => bottleCapacity;
        public int QuestItemCount => questItems.Count;
        public event Action OnChanged;
        public event Action<string> OnQuestItemAdded;

        private void Awake() => Ammo = Mathf.Clamp(startingAmmo, 0, ammoCapacity);

        public bool TryAddAmmo(int amount)
        {
            if (amount <= 0 || Ammo >= ammoCapacity)
                return false;

            Ammo += Mathf.Min(amount, ammoCapacity - Ammo);
            OnChanged?.Invoke();
            return true;
        }

        public bool TrySpendRound()
        {
            if (Ammo <= 0)
                return false;

            Ammo--;
            OnChanged?.Invoke();
            return true;
        }

        public bool TryAddKit()
        {
            if (HealthKits >= kitCapacity)
                return false;

            HealthKits++;
            OnChanged?.Invoke();
            return true;
        }

        public bool TryUseKit(Health health)
        {
            if (!health || HealthKits == 0 || health.IsDead || health.Current >= health.Maximum)
                return false;

            HealthKits--;
            health.Heal(healingPerKit);
            OnChanged?.Invoke();
            return true;
        }

        public bool TryAddBottle()
        {
            if (Bottles >= bottleCapacity)
                return false;

            Bottles++;
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Removes one bottle for a throw. A throw without bottles is refused.</summary>
        public bool TrySpendBottle()
        {
            if (Bottles <= 0)
                return false;

            Bottles--;
            OnChanged?.Invoke();
            return true;
        }

        public bool HasQuestItem(string id) => questItems.Contains(id);

        public bool TryAddQuestItem(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !questItems.Add(id))
                return false;

            OnQuestItemAdded?.Invoke(id);
            OnChanged?.Invoke();
            return true;
        }
    }
}
