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

        // The shoulder camera often looks at an open shelf past its side wall, and an open leaf stands beside the player.
        private const float LootAssist = 0.34f, BehindLeaf = 0.16f, LootSearch = 0.8f;
        private Collider[] near = new Collider[64];
        private readonly RaycastHit[] between = new RaycastHit[16];

        private PlayerAim aim;
        private PlayerCamera view;
        private Inventory inventory;
        private Health health;

        private void Awake()
        {
            aim = GetComponent<PlayerAim>();
            view = GetComponent<PlayerCamera>();
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
        }

        /// <summary>What <see cref="GetTarget"/> hit last. Its collider is empty when nothing was in reach.</summary>
        public RaycastHit Aimed { get; private set; }

        public IInteractable GetTarget()
        {
            Aimed = default;
            if (!isActiveAndEnabled || !aim || !health || health.IsDead || Time.timeScale <= 0f || view && view.FreeLooking)
                return null;

            bool clear = aim.TryGetHit(Camera.main, range, interactionMask, QueryTriggerInteraction.Collide, out RaycastHit hit, out RaycastHit blocker);
            if (!hit.collider) return LadderAround();
            var target = hit.collider.GetComponentInParent<IInteractable>();
            if (clear)
                Aimed = hit;
            // Looking down into an open drawer from close by: the camera sees its bottom, the player its front. Both are
            // the same thing, so it answers; anything else in the way still blocks.
            else if (target != null && blocker.collider && ReferenceEquals(target, blocker.collider.GetComponentInParent<IInteractable>()))
                Aimed = blocker;
            else
                target = null;
            // An open leaf closes the cabinet, except right where it covers what still lies behind it.
            if (target is OpenableContainer { IsOpen: true, HasLoot: true } open && open.IsLeaf(hit.collider))
                return LootBeside(Camera.main, hit.point, BehindLeaf) ?? target;
            return target ?? LootBeside(Camera.main, hit.point, LootAssist) ?? LadderAround();
        }

        // The rescue ladder is open space, not a body. Who has run right into it has none of its sides in front, so
        // standing in it counts as looking at it.
        private IInteractable LadderAround()
        {
            if (!view || !view.CameraTarget) return null;
            int count = Physics.OverlapSphereNonAlloc(view.CameraTarget.position, 0.05f, near, interactionMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (near[i].TryGetComponent(out RescuePoint ladder)) return ladder;
            return null;
        }

        // Loot right beside the line of the crosshair: in an open container, or on the floor, where the look ends just beside
        // the thing. For a container the player has to stand in front, and nothing but the walls and doors of that same
        // cabinet may be in between: it is open, so a hand reaches around them.
        private IInteractable LootBeside(Camera camera, Vector3 around, float closest)
        {
            if (!view || !view.CameraTarget) return null;
            Vector3 eye = view.CameraTarget.position, from = camera.transform.position, along = camera.transform.forward;
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(around, LootSearch, near, interactionMask, QueryTriggerInteraction.Collide)) == near.Length)
                System.Array.Resize(ref near, near.Length * 2);
            Pickup best = null;
            for (int i = 0; i < count; i++)
            {
                if (!near[i].TryGetComponent(out Pickup pickup)) continue;
                OpenableContainer box = OpenableContainer.Of(pickup);
                if (box ? !box.IsOpen : closest <= BehindLeaf) continue;
                Vector3 loot = near[i].bounds.center;
                float beside = Vector3.Cross(along, loot - from).magnitude;
                if (!box) beside = Mathf.Min(beside, Vector3.Distance(near[i].ClosestPoint(around), around));
                if (beside >= closest || (loot - eye).sqrMagnitude > range * range || Vector3.Dot(loot - eye, along) <= 0f ||
                    box && Vector3.Dot(eye - loot, box.Outward) <= 0f || !Reaches(eye, loot, box ? box.transform : pickup.transform)) continue;
                closest = beside;
                best = pickup;
            }
            return best;
        }

        private bool Reaches(Vector3 eye, Vector3 loot, Transform holder)
        {
            Transform unit = holder.TryGetComponent(out OpenableContainer _) && holder.parent ? holder.parent : holder;
            Vector3 way = loot - eye;
            int count = Physics.RaycastNonAlloc(eye, way.normalized, between, way.magnitude, interactionMask, QueryTriggerInteraction.Ignore);
            if (count == between.Length) return false;
            for (int i = 0; i < count; i++)
                if (!between[i].collider.transform.IsChildOf(unit) && !between[i].collider.transform.IsChildOf(transform)) return false;
            return true;
        }

        public bool TryInteract() => inventory && GetTarget()?.TryInteract(inventory) == true;
    }
}
