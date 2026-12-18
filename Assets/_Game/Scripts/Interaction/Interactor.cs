using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Inventory), typeof(PlayerAim), typeof(Health))]
    public sealed class Interactor : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float range = 3f;
        [SerializeField] private LayerMask interactionMask = Physics.DefaultRaycastLayers;

        private PlayerAim aim;
        private Inventory inventory;
        private Health health;

        private void Awake()
        {
            aim = GetComponent<PlayerAim>();
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
        }

        public IInteractable GetTarget()
        {
            if (!isActiveAndEnabled || !aim || !health || health.IsDead || Time.timeScale <= 0f)
                return null;

            return aim.TryGetHit(Camera.main, range, interactionMask, QueryTriggerInteraction.Collide, out RaycastHit hit)
                ? hit.collider.GetComponentInParent<IInteractable>()
                : null;
        }

        public bool TryInteract() => inventory && GetTarget()?.TryInteract(inventory) == true;
    }
}
