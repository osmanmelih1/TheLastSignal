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
        [SerializeField, Min(1)] private int magazineCapacity = 8;
        [SerializeField, Min(1)] private int kitCapacity = 3;
        [SerializeField, Min(1)] private int healingPerKit = 35;
        [SerializeField, Min(1)] private int bottleCapacity = 3;
        [Tooltip("Off in production chapters: the weapon must be picked up before the player can fire.")]
        [SerializeField] private bool startsWithWeapon = true;

        /// <summary>Item id that <see cref="HasItem"/> maps to <see cref="HasWeapon"/>, for objectives.</summary>
        public const string WeaponItemId = "weapon";
        /// <summary>Item id that <see cref="HasItem"/> maps to <see cref="HasAxe"/>, for objectives.</summary>
        public const string AxeItemId = "axe";

        private readonly HashSet<string> questItems = new();
        // The weapon that was in the hands before the current choice. Empty hands, medkit and bottle are never
        // remembered here: the quick switch only knows weapons, and a used up item gives the hands back to this one.
        private WeaponSlot lastWeapon;

        // Total includes the loaded rounds. A reload only changes their distribution.
        public int Ammo { get; private set; }
        public int Loaded { get; private set; }
        public int Reserve => Ammo - Loaded;
        public int MagazineCapacity => Mathf.Min(magazineCapacity, ammoCapacity);
        public bool CanReload => PistolEquipped && Loaded < MagazineCapacity && Reserve > 0;
        public int HealthKits { get; private set; }
        public int Bottles { get; private set; }
        // "weapon" remains the pistol for existing objectives, encounters and pickups.
        public bool HasWeapon { get; private set; }
        public bool HasAxe { get; private set; }
        public WeaponSlot Equipped { get; private set; }
        public bool PistolEquipped => Equipped == WeaponSlot.Pistol;
        public int KitCapacity => kitCapacity;
        public int AmmoCapacity => ammoCapacity;
        public int BottleCapacity => bottleCapacity;
        public int QuestItemCount => questItems.Count;
        public event Action OnChanged;
        public event Action<string> OnQuestItemAdded;
        /// <summary>Raised after one kit was used up for healing.</summary>
        public event Action OnKitUsed;
        /// <summary>Raised when a carried kit was not used because the player is at full health.</summary>
        public event Action OnKitRefused;

        private void Awake()
        {
            Ammo = Mathf.Clamp(startingAmmo, 0, ammoCapacity);
            HasWeapon = startsWithWeapon;
            Equipped = HasWeapon ? WeaponSlot.Pistol : WeaponSlot.None;
            Loaded = HasWeapon ? Mathf.Min(Ammo, MagazineCapacity) : 0;
        }

        /// <summary>Gives the weapon once, with optional rounds. Refused when the weapon is already held.</summary>
        public bool TryAddWeapon(int ammo)
        {
            if (HasWeapon)
                return false;

            HasWeapon = true;
            Hold(WeaponSlot.Pistol);
            if (ammo > 0)
                Ammo += Mathf.Min(ammo, ammoCapacity - Ammo);
            Loaded = Mathf.Min(Ammo, MagazineCapacity);
            OnChanged?.Invoke();
            return true;
        }

        public bool TryAddAxe()
        {
            if (HasAxe)
                return false;

            HasAxe = true;
            Hold(WeaponSlot.Axe);
            OnChanged?.Invoke();
            return true;
        }

        private void Hold(WeaponSlot slot)
        {
            if (IsWeapon(Equipped) && Equipped != slot)
                lastWeapon = Equipped;
            Equipped = slot;
        }

        private static bool IsWeapon(WeaponSlot slot) => slot is WeaponSlot.Pistol or WeaponSlot.Axe;

        // The last kit or bottle is gone: nothing may stay in the hand that is not carried any more.
        private void DropUsedUpItem()
        {
            if (!Owns(Equipped))
                Equipped = Owns(lastWeapon) ? lastWeapon : WeaponSlot.None;
        }

        public bool Owns(WeaponSlot slot) => slot switch
        {
            WeaponSlot.None => true,
            WeaponSlot.Pistol => HasWeapon,
            WeaponSlot.Axe => HasAxe,
            WeaponSlot.Medkit => HealthKits > 0,
            WeaponSlot.Bottle => Bottles > 0,
            _ => false
        };

        public bool TryEquip(WeaponSlot slot)
        {
            if (slot == Equipped || !Owns(slot))
                return false;

            Hold(slot);
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>A weapon key: takes the weapon out, or puts it away when it is already in the hands.</summary>
        public bool ToggleWeapon(WeaponSlot weapon) =>
            weapon != WeaponSlot.None && Owns(weapon) &&
            TryEquip(Equipped == weapon ? WeaponSlot.None : weapon);

        /// <summary>
        /// The owned weapon that the quick switch takes out next: the one held before, or the other owned weapon when
        /// nothing is remembered (after a restart). None when there is no weapon to switch to.
        /// </summary>
        public WeaponSlot QuickSwitchTarget
        {
            get
            {
                if (lastWeapon != WeaponSlot.None && lastWeapon != Equipped && Owns(lastWeapon))
                    return lastWeapon;
                for (WeaponSlot slot = WeaponSlot.Pistol; slot <= WeaponSlot.Axe; slot++)
                    if (slot != Equipped && Owns(slot))
                        return slot;
                return WeaponSlot.None;
            }
        }

        public bool QuickSwitch() => QuickSwitchTarget != WeaponSlot.None && TryEquip(QuickSwitchTarget);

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
            if (Loaded <= 0 || !PistolEquipped)
                return false;

            Loaded--;
            Ammo--;
            OnChanged?.Invoke();
            return true;
        }

        internal bool FillMagazine()
        {
            if (!CanReload)
                return false;

            Loaded = Mathf.Min(Ammo, MagazineCapacity);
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
            if (!health || HealthKits == 0 || health.IsDead)
                return false;
            if (health.Current >= health.Maximum)
            {
                OnKitRefused?.Invoke();
                return false;
            }

            HealthKits--;
            DropUsedUpItem();
            health.Heal(healingPerKit);
            OnChanged?.Invoke();
            OnKitUsed?.Invoke();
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
            DropUsedUpItem();
            OnChanged?.Invoke();
            return true;
        }

        public bool HasQuestItem(string id) => questItems.Contains(id);

        /// <summary>Quest item check that also knows the pistol and the axe by their item ids.</summary>
        public bool HasItem(string id) => id switch
        {
            WeaponItemId => HasWeapon,
            AxeItemId => HasAxe,
            _ => HasQuestItem(id)
        };

        public IReadOnlyCollection<string> QuestItems => questItems;

        /// <summary>
        /// Overwrites the contents without raising events, for carrying the state into the next chapter. Call it
        /// before listeners take their initial snapshot in Start.
        /// </summary>
        public void RestoreState(int ammo, int loaded, int kits, int bottles, bool hasWeapon, IEnumerable<string> items,
            bool hasAxe = false, WeaponSlot? equipped = null)
        {
            Ammo = Mathf.Clamp(ammo, 0, ammoCapacity);
            HealthKits = Mathf.Clamp(kits, 0, kitCapacity);
            Bottles = Mathf.Clamp(bottles, 0, bottleCapacity);
            HasWeapon = hasWeapon;
            HasAxe = hasAxe;
            WeaponSlot requested = equipped ?? (hasWeapon ? WeaponSlot.Pistol : WeaponSlot.None);
            Equipped = Owns(requested) ? requested : WeaponSlot.None;
            lastWeapon = WeaponSlot.None;
            Loaded = HasWeapon ? Mathf.Clamp(loaded, 0, Mathf.Min(Ammo, MagazineCapacity)) : 0;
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
