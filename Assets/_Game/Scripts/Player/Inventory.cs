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
        [Tooltip("Off in production chapters: the weapon must be picked up before the player can fire.")]
        [SerializeField] private bool startsWithWeapon = true;

        /// <summary>Item id that <see cref="HasItem"/> maps to <see cref="HasWeapon"/>, for objectives.</summary>
        public const string WeaponItemId = "weapon";

        private readonly HashSet<string> questItems = new();

        public int Ammo { get; private set; }
        public int HealthKits { get; private set; }
        public int Bottles { get; private set; }
        public bool HasWeapon { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int KitCapacity => kitCapacity;
        public int AmmoCapacity => ammoCapacity;
#endif
        public int BottleCapacity => bottleCapacity;
        public int QuestItemCount => questItems.Count;
        public event Action OnChanged;
        public event Action<string> OnQuestItemAdded;

        private void Awake()
        {
            Ammo = Mathf.Clamp(startingAmmo, 0, ammoCapacity);
            HasWeapon = startsWithWeapon;
        }

        /// <summary>Gives the weapon once, with optional rounds. Refused when the weapon is already held.</summary>
        public bool TryAddWeapon(int ammo)
        {
            if (HasWeapon)
                return false;

            HasWeapon = true;
            if (ammo > 0)
                Ammo = Mathf.Min(ammoCapacity, Ammo + ammo);
            OnChanged?.Invoke();
            return true;
        }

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

        /// <summary>Quest item check that also treats <see cref="WeaponItemId"/> as the held weapon.</summary>
        public bool HasItem(string id) => id == WeaponItemId ? HasWeapon : HasQuestItem(id);

        public IReadOnlyCollection<string> QuestItems => questItems;

        /// <summary>
        /// Overwrites the contents without raising events, for carrying the state into the next chapter. Call it
        /// before listeners take their initial snapshot in Start.
        /// </summary>
        public void RestoreState(int ammo, int kits, int bottles, bool hasWeapon, IEnumerable<string> items)
        {
            Ammo = Mathf.Clamp(ammo, 0, ammoCapacity);
            HealthKits = Mathf.Clamp(kits, 0, kitCapacity);
            Bottles = Mathf.Clamp(bottles, 0, bottleCapacity);
            HasWeapon = hasWeapon;
            questItems.Clear();
            if (items != null)
                foreach (string id in items)
                    if (!string.IsNullOrWhiteSpace(id))
                        questItems.Add(id);
        }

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
