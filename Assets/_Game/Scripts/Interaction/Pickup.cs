using TheLastSignal.Config;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class Pickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private PickupConfig config;
        private bool consumed;

        public string Prompt => config ? config.Prompt : string.Empty;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public PickupConfig Config => config;
#endif

        // Runs after GameSession restores a carried-over chapter state (execution order -50).
        private void Start()
        {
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

            gameObject.SetActive(false);
            return true;
        }
    }
}
