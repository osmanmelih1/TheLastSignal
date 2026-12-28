using System;
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// A cabinet, locker or nightstand opened with the existing E interaction (contract K-04 in
    /// ASSET-INTEGRATION-HANDOFF-01 §6). Moves hinged doors (local axis rotation) and drawers (local slide), then
    /// exposes the <see cref="Pickup"/> children placed on its loot sockets. Loot stays in the existing Pickup/Inventory
    /// flow: Pickup grants the item and deactivates itself, so taken loot is never enabled or granted again.
    /// While open, the front of a drawer or the leaf of a door closes it again, whether loot is left or not. The inside
    /// of a drawer takes the next remaining loot, so its walls cannot hide a Pickup. Loot that is left stays in its
    /// place behind the closed front, out of reach, and is there again at the next opening. Missing parts, sockets or
    /// pickups are skipped.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OpenableContainer : MonoBehaviour, IInteractable
    {
        public enum Motion
        {
            Hinge,
            Slide
        }

        [Serializable]
        private sealed class MovingPart
        {
            [Tooltip("Door_L / Door_R / Drawer_NN. Pivot: hinge axis for doors, closed back-centre for drawers.")]
            public Transform part;
            public Motion motion = Motion.Hinge;
            [Tooltip("Local axis. Hinge: rotation axis (default +Y). Slide: travel direction (use +Z).")]
            public Vector3 localAxis = Vector3.up;
            [Tooltip("Hinge: degrees when open (contract 100, left door -100).")]
            public float openAngle = 100f;
            [Tooltip("Slide: meters when open (contract: 70% of drawer depth).")]
            [Min(0f)] public float slideDistance = 0.3f;

            [NonSerialized] public Vector3 closedPosition;
            [NonSerialized] public Quaternion closedRotation;
            [NonSerialized] public bool captured;
        }

        [SerializeField] private string openPrompt = "Open";
        [SerializeField] private string closePrompt = "Close";
        [SerializeField] private MovingPart[] parts = Array.Empty<MovingPart>();

        [Header("Timing")]
        [SerializeField, Min(0.01f)] private float openDuration = 0.4f;
        [SerializeField, Min(0.01f)] private float closeDuration = 0.4f;

        [Header("Loot")]
        [Tooltip("Pickups inside the container. Empty: every Pickup in children, inactive ones included.")]
        [SerializeField] private Pickup[] loot = Array.Empty<Pickup>();
        [Tooltip("Optional LootSocket_NN transforms. loot[i] is moved to lootSockets[i] at local zero on Awake.")]
        [SerializeField] private Transform[] lootSockets = Array.Empty<Transform>();

        [Header("Interaction point")]
        [Tooltip("Stand point 0.6 m in front, y 0, +Z facing the cabinet. Empty: 0.6 m along this transform's +Z.")]
        [SerializeField] private Transform interactPoint;
        [Tooltip("Max distance in meters between the player and the interaction point. 0 disables the check.")]
        [SerializeField, Min(0f)] private float maxInteractDistance;

        [Header("Noise")]
        [Tooltip("Hearing radius of the open/close noise. 0: silent.")]
        [SerializeField, Min(0f)] private float noiseRadius = 3f;

        private readonly List<Collider> lootColliders = new();
        private Coroutine motion;
        private bool targetOpen;
        private Interactor viewer;

        private string stateKey;
        public bool IsOpen { get; private set; }
        public bool IsMoving => motion != null;
        public bool HasLoot => NextLoot() != null;
        public event Action Opened;
        public event Action Closed;

        /// <summary>True when the pickup is part of this container's loot (taken or not).</summary>
        public bool Owns(Pickup pickup)
        {
            if (!pickup || loot == null) return false;
            foreach (Pickup p in loot)
                if (p == pickup) return true;
            return false;
        }

        // Loot on a shelf is not a child of the leaf in front of it, so every container signs for its own.
        private static readonly Dictionary<Pickup, OpenableContainer> owners = new();

        /// <summary>The container this pickup lies in, or null.</summary>
        public static OpenableContainer Of(Pickup pickup) =>
            pickup && owners.TryGetValue(pickup, out OpenableContainer box) && box ? box : null;

        private void OnDestroy()
        {
            foreach (Pickup pickup in loot)
                if (!ReferenceEquals(pickup, null) && owners.TryGetValue(pickup, out OpenableContainer box) && ReferenceEquals(box, this))
                    owners.Remove(pickup);
        }

        /// <summary>Where the player stands to use the container (for approach logic and checks).</summary>
        public Vector3 InteractPosition => transform.parent ? transform.parent.TransformPoint(standPoint) : standPoint;

        /// <summary>Away from the closed front, into the room.</summary>
        public Vector3 Outward => transform.parent ? transform.parent.TransformDirection(outward) : outward;

        // The leaf or drawer usually is this very transform. Both are taken while closed, or they would swing along.
        private Vector3 standPoint, outward;

        private void CaptureFront()
        {
            Vector3 stand = interactPoint ? interactPoint.position : transform.position + transform.forward * 0.6f;
            Vector3 away = Vector3.ProjectOnPlane(stand - transform.position, Vector3.up).normalized;
            standPoint = transform.parent ? transform.parent.InverseTransformPoint(stand) : stand;
            outward = transform.parent ? transform.parent.InverseTransformDirection(away) : away;
        }

        public string Prompt
        {
            get
            {
                if (IsMoving)
                    return string.Empty;
                if (!IsOpen)
                    return openPrompt;
                if (!viewer)
                {
                    GameObject player = GameObject.FindWithTag("Player");
                    if (player) viewer = player.GetComponent<Interactor>();
                }
                Pickup next = NextLoot();
                return next && !AimsAtFront(viewer) ? next.Prompt : closePrompt;
            }
        }

        /// <summary>True for a swinging leaf of this container. It may hide the shelf from the shoulder camera.</summary>
        public bool IsLeaf(Collider collider)
        {
            foreach (MovingPart p in parts)
                if (p != null && p.part && p.motion == Motion.Hinge && collider.transform.IsChildOf(p.part)) return true;
            return false;
        }

        // The leaf of a door never covers its shelf, so all of it closes. A drawer closes by its front, seen from
        // outside; its bottom and walls belong to what lies in it.
        private bool AimsAtFront(Interactor player)
        {
            if (!player || !player.Aimed.collider) return false;
            RaycastHit hit = player.Aimed;
            foreach (MovingPart p in parts)
            {
                if (p == null || !p.part || !hit.collider.transform.IsChildOf(p.part)) continue;
                if (p.motion == Motion.Hinge) return true;
                Vector3 outward = p.part.parent ? p.part.parent.rotation * p.closedRotation * p.localAxis : p.closedRotation * p.localAxis;
                return Vector3.Dot(hit.normal, outward.normalized) > 0.5f;
            }
            return false;
        }

        private void Awake()
        {
            CaptureFront();
            if (loot == null || loot.Length == 0)
                loot = GetComponentsInChildren<Pickup>(true);
            for (int i = 0; i < loot.Length; i++)
            {
                Pickup pickup = loot[i];
                if (!pickup)
                    continue;
                if (lootSockets != null && i < lootSockets.Length && lootSockets[i] && !pickup.transform.IsChildOf(lootSockets[i]))
                {
                    pickup.transform.SetParent(lootSockets[i], false);
                    pickup.transform.localPosition = Vector3.zero;
                    pickup.transform.localRotation = Quaternion.identity;
                }
                lootColliders.AddRange(pickup.GetComponents<Collider>());
                owners[pickup] = this;
            }

            foreach (MovingPart p in parts)
            {
                if (p == null || !p.part)
                    continue;
                p.closedPosition = p.part.localPosition;
                p.closedRotation = p.part.localRotation;
                p.captured = true;
            }
            SetLootReachable(false);
        }

        // A chapter loaded again shows the parts the player already opened, without noise or animation.
        private void Start()
        {
            stateKey = WorldState.KeyOf(this);
            if (!IsOpen && motion == null && WorldState.IsSet(stateKey))
            {
                targetOpen = true;
                Pose(1f);
                Finish(true);
            }
        }

        private void OnDisable()
        {
            // A disabled container must not stay half open with a stopped coroutine.
            if (motion == null)
                return;
            StopCoroutine(motion);
            motion = null;
            Pose(targetOpen ? 1f : 0f);
            Finish(targetOpen);
        }

        public bool TryInteract(Inventory inventory)
        {
            if (IsMoving || !isActiveAndEnabled || !inventory)
                return false;
            if (maxInteractDistance > 0f &&
                Vector3.Distance(inventory.transform.position, InteractPosition) > maxInteractDistance)
                return false;

            if (!IsOpen)
                return Begin(true, inventory);

            Pickup next = NextLoot();
            if (next && !AimsAtFront(inventory.GetComponent<Interactor>()))
                return next.TryInteract(inventory); // existing Pickup flow; it deactivates itself when granted
            return Begin(false, inventory);
        }

        private bool Begin(bool open, Inventory inventory)
        {
            targetOpen = open;
            if (!open)
                SetLootReachable(false);
            if (noiseRadius > 0f)
                SoundBus.Publish(transform.position, noiseRadius, SoundKind.Walk, inventory.gameObject);
            motion = StartCoroutine(Move(open));
            return true;
        }

        private IEnumerator Move(bool open)
        {
            float duration = open ? openDuration : closeDuration;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                Pose(open ? k : 1f - k);
                yield return null;
            }
            Pose(open ? 1f : 0f);
            motion = null;
            Finish(open);
        }

        private void Finish(bool open)
        {
            IsOpen = open;
            WorldState.Set(stateKey ?? WorldState.KeyOf(this), open);
            if (open)
            {
                SetLootReachable(true);
                Opened?.Invoke();
            }
            else
            {
                Closed?.Invoke();
            }
        }

        private void Pose(float amount)
        {
            foreach (MovingPart p in parts)
            {
                if (p == null || !p.part || !p.captured)
                    continue;
                Vector3 axis = p.localAxis.sqrMagnitude > 0f ? p.localAxis.normalized : Vector3.up;
                if (p.motion == Motion.Hinge)
                    p.part.localRotation = p.closedRotation * Quaternion.AngleAxis(p.openAngle * amount, axis);
                else
                    p.part.localPosition = p.closedPosition + p.closedRotation * axis * (p.slideDistance * amount);
            }
        }

        // Pickup colliders stay off until the container is open, so loot cannot be taken through a closed door.
        // Pickups already taken are inactive and stay inactive; only their colliders are toggled here.
        private void SetLootReachable(bool reachable)
        {
            foreach (Collider c in lootColliders)
                if (c)
                    c.enabled = reachable;
        }

        private Pickup NextLoot()
        {
            if (loot == null)
                return null;
            foreach (Pickup pickup in loot)
                if (pickup && pickup.isActiveAndEnabled && !string.IsNullOrEmpty(pickup.Prompt))
                    return pickup;
            return null;
        }
    }
}
