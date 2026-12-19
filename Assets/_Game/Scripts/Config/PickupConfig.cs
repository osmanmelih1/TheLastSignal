using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Config
{
    [CreateAssetMenu(menuName = "The Last Signal/Pickup")]
    public sealed class PickupConfig : ScriptableObject
    {
        // Append new kinds at the end: assets store the numeric value.
        public enum Kind { Ammo, HealthKit, QuestItem, Bottle, Weapon }

        [SerializeField] private Kind kind;
        [SerializeField] private string prompt;
        [Tooltip("Rounds granted by Ammo, and by Weapon together with the weapon.")]
        [SerializeField, Min(1)] private int ammoAmount = 8;
        [SerializeField] private string questItemId;

        public string Prompt => prompt;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public Kind ItemKind => kind;

        /// <summary>True when collecting this pickup gives the item an objective collects by <paramref name="itemId"/>.</summary>
        public bool GrantsItem(string itemId) =>
            kind == Kind.Weapon ? itemId == Inventory.WeaponItemId : kind == Kind.QuestItem && itemId == questItemId;
        public int AmmoAmount => ammoAmount;
#endif

        /// <summary>True when the player already owns this one-of-a-kind item (quest item or weapon).</summary>
        public bool IsOwnedBy(Inventory inventory) => inventory && kind switch
        {
            Kind.QuestItem => inventory.HasQuestItem(questItemId),
            Kind.Weapon => inventory.HasWeapon,
            _ => false
        };

        public bool TryGrant(Inventory inventory)
        {
            return kind switch
            {
                Kind.Ammo => inventory.TryAddAmmo(ammoAmount),
                Kind.HealthKit => inventory.TryAddKit(),
                Kind.QuestItem => inventory.TryAddQuestItem(questItemId),
                Kind.Bottle => inventory.TryAddBottle(),
                Kind.Weapon => inventory.TryAddWeapon(ammoAmount),
                _ => false
            };
        }
    }
}
