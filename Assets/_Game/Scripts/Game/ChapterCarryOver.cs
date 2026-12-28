using System.Collections.Generic;
using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>Player values carried from one chapter into the next.</summary>
    public sealed class PlayerSnapshot
    {
        public int Health { get; private set; }
        public int Ammo { get; private set; }
        public int Loaded { get; private set; }
        public int HealthKits { get; private set; }
        public int Bottles { get; private set; }
        public bool HasWeapon { get; private set; }
        public bool HasAxe { get; private set; }
        public WeaponSlot Equipped { get; private set; }
        public IReadOnlyList<string> QuestItems { get; private set; }

        public static PlayerSnapshot Capture(Health health, Inventory inventory) => new()
        {
            Health = health ? health.Current : 0,
            Ammo = inventory ? inventory.Ammo : 0,
            Loaded = inventory ? inventory.Loaded : 0,
            HealthKits = inventory ? inventory.HealthKits : 0,
            Bottles = inventory ? inventory.Bottles : 0,
            HasWeapon = inventory && inventory.HasWeapon,
            HasAxe = inventory && inventory.HasAxe,
            Equipped = inventory ? inventory.Equipped : WeaponSlot.None,
            QuestItems = inventory ? new List<string>(inventory.QuestItems) : new List<string>()
        };

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>A healthy player with axe and pistol, for chapter jumps of the developer panel.</summary>
        internal static PlayerSnapshot ForDevelopment(int ammo, int loaded, int kits, int bottles, params string[] items) => new()
        {
            Health = 100,
            Ammo = ammo,
            Loaded = loaded,
            HealthKits = kits,
            Bottles = bottles,
            HasWeapon = true,
            HasAxe = true,
            Equipped = WeaponSlot.Pistol,
            QuestItems = items
        };
#endif

        /// <summary>Writes the values without raising events. Call it before listeners snapshot in Start.</summary>
        public void ApplyTo(Health health, Inventory inventory)
        {
            if (health && Health > 0)
                health.RestoreCurrent(Health);
            if (inventory)
                inventory.RestoreState(Ammo, Loaded, HealthKits, Bottles, HasWeapon, QuestItems, HasAxe, Equipped);
        }
    }

    /// <summary>
    /// Holds the player state for the chapter being entered. It is kept, not consumed, so restarting a chapter
    /// restores the state the player had when entering it. Starting a chapter scene with nothing stored, or after
    /// <see cref="Clear"/> (new game), uses the scene's fresh player values. Lives only for one play session.
    /// </summary>
    public static class ChapterCarryOver
    {
        private static string chapterScene;
        private static PlayerSnapshot snapshot;

        public static bool HasState => snapshot != null;

        public static void Store(string sceneName, PlayerSnapshot state)
        {
            chapterScene = sceneName;
            snapshot = state;
        }

        public static bool TryGet(string sceneName, out PlayerSnapshot state)
        {
            state = snapshot != null && chapterScene == sceneName ? snapshot : null;
            return state != null;
        }

        /// <summary>Forgets any carried state. Call it when a new game starts.</summary>
        public static void Clear()
        {
            chapterScene = null;
            snapshot = null;
            WorldState.Clear(); // a new game also forgets taken loot and opened storage
            ChapterStreamer.ForgetRoute(); // and which doors lead back
        }

        // Static state survives play sessions when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Clear();
    }
}
