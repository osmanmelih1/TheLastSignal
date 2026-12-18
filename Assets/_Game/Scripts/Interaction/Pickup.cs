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
