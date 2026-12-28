using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class Pickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private PickupConfig config;
        private bool consumed;
        private string stateKey;

        public string Prompt => config ? config.Prompt : string.Empty;

        /// <summary>True when this pickup can still give the item that an objective collects by <paramref name="itemId"/>.</summary>
        public bool Grants(string itemId) => !consumed && config && config.GrantsItem(itemId);
        /// <summary>True while this is a box of rounds that can still be taken.</summary>
        public bool HoldsAmmo => !consumed && config && config.IsAmmo;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public PickupConfig Config => config;
#endif

        // Runs after GameSession restores a carried-over chapter state (execution order -50).
        private void Start()
        {
            // Containers reparent their loot in Awake, so the key is taken here, after that.
            stateKey = WorldState.KeyOf(this);
            if (WorldState.IsSet(stateKey))
            {
                consumed = true;
                gameObject.SetActive(false);
                return;
            }
            // A weapon or quest item the player already carries in is not shown again, so a backup fuse
            // only appears when the chapter is started without one.
            GameObject player = GameObject.FindWithTag("Player");
            if (config && player && config.IsOwnedBy(player.GetComponent<Inventory>()))
                gameObject.SetActive(false);
        }

        public bool TryInteract(Inventory inventory)
        {
            if (consumed || !isActiveAndEnabled || !config || !inventory)
                return false;

            // Inventory listeners may call back before TryGrant returns.
            consumed = true;
            if (!config.TryGrant(inventory))
            {
                consumed = false;
                return false;
            }

            WorldState.Set(stateKey ?? WorldState.KeyOf(this), true);
            gameObject.SetActive(false);
            return true;
        }
    }
}
