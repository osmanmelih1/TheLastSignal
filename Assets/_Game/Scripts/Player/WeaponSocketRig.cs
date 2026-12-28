using System;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// What the player holds. Values match the Animator contract's Armed int (0 none, 1 pistol, 2 axe, 3 medkit,
    /// 4 bottle) and are stored in chapter snapshots, so existing numbers never change.
    /// </summary>
    public enum WeaponSlot
    {
        None = 0,
        Pistol = 1,
        Axe = 2,
        Medkit = 3,
        Bottle = 4
    }

    /// <summary>
    /// Presentation only: moves weapon visuals between hand and stow sockets (pistol hand/holster, axe hand/back).
    /// Medkit and bottle visuals only appear in the hand; on the body they are hidden.
    /// Inventory owns the equipment and the selected slot. No socket is needed for gameplay.
    /// Sockets are taken from the fields, then searched by name under the model (Socket_Hand_R, Socket_Holster_R,
    /// Socket_Back), then optionally created on Humanoid bones at runtime. Missing model, Animator, socket or weapon
    /// visual is skipped silently, so the placeholder player keeps working.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponSocketRig : MonoBehaviour
    {
        [Serializable]
        private sealed class Mount
        {
            [Tooltip("Weapon visual instance (child of the model). Leave empty until the art exists.")]
            public Transform visual;
            [Tooltip("Socket used while this weapon is equipped. Empty: found by name or Humanoid bone.")]
            public Transform handSocket;
            [Tooltip("Socket used while this weapon is owned but not equipped. Empty: found by name or Humanoid bone.")]
            public Transform stowSocket;
            [Tooltip("Hide the visual instead of stowing it when no stow socket is found.")]
            public bool hideWhenStowSocketMissing = true;

            [NonSerialized] public Transform muzzle;
            [NonSerialized] public Transform currentParent;
            [NonSerialized] public bool initialized;
        }

        public const string HandSocketName = "Socket_Hand_R";
        public const string HolsterSocketName = "Socket_Holster_R";
        public const string BackSocketName = "Socket_Back";
        public const string MuzzleName = "Muzzle";

        [Tooltip("Rig root to search for sockets. Empty: the first Animator in children.")]
        [SerializeField] private Transform modelRoot;
        [SerializeField] private Mount pistol = new();
        [SerializeField] private Mount axe = new();
        [SerializeField] private Mount medkit = new();
        [SerializeField] private Mount bottle = new();
        [Tooltip("Create missing sockets on Humanoid bones (RightHand, Hips, Chest) at runtime. Not saved to the scene.")]
        [SerializeField] private bool createSocketsOnHumanoidBones = true;

        [Header("Right after an item was used")]
        [Tooltip("Seconds the last medkit stays in the hand after it was used up, so the healing movement ends with it. " +
                 "As long as the Heal clip with its blend.")]
        [SerializeField, Min(0f)] private float usedKitSeconds = 0.9f;
        [Tooltip("Seconds the hand stays empty after a throw, so the flying bottle is not in the hand as well. As long as " +
                 "the Throw clip with its blend, and shorter than the cooldown of the thrower.")]
        [SerializeField, Min(0f)] private float emptyAfterThrow = 0.75f;

        private Inventory inventory;
        private Animator animator;
        private BottleThrower thrower;
        private PlayerCamera view;
        private Combat.Health health;
        // Presentation only: the inventory has already moved on when the last kit or bottle is gone.
        private WeaponSlot shown, kept, keptOver;
        private float keptUntil, bottleGoneUntil;
        private bool wasAiming;

        public bool AxeOwned => inventory && inventory.HasAxe;
        public bool PistolOwned => inventory && inventory.HasWeapon;

        /// <summary>
        /// What the hand shows, as the Animator contract's Armed value: the selected slot, and for a moment longer the used
        /// up kit or bottle whose movement is still running. Rules always ask <see cref="Inventory.Equipped"/>.
        /// </summary>
        public WeaponSlot Equipped => IsKeeping ? kept : inventory ? inventory.Equipped : WeaponSlot.None;

        /// <summary>
        /// True while a used up item still belongs to the hand. It ends by itself, and at once with a new choice, death or
        /// <see cref="ShowCarried"/>.
        /// </summary>
        internal bool IsKeeping => kept != WeaponSlot.None && Time.time < keptUntil && inventory && inventory.Equipped == keptOver &&
            !(health && health.IsDead);

        /// <summary>
        /// The one decision about who draws a weapon in the hand. True: this rig does, and every stand-in steps aside.
        /// False: the stand-in does, and this rig keeps its own visual out of the hand. It depends only on ownership,
        /// selection and the wiring, never on what is switched on at the moment, so both sides agree within one frame
        /// whichever of them runs first.
        /// </summary>
        public bool ShowsInHand(WeaponSlot slot) =>
            isActiveAndEnabled && slot != WeaponSlot.None && Equipped == slot && (Owns(slot) || IsKeeping) && CanShowInHand(MountOf(slot));

        /// <summary>Muzzle of the pistol model in the hand: a child named "Muzzle", +Z along the barrel. Null without
        /// one, and null for a pistol in the holster.</summary>
        public Transform MuzzleInHand => ShowsInHand(WeaponSlot.Pistol) ? pistol.muzzle : null;

        /// <summary>The hand socket in use for a thing, or null without one.</summary>
        public Transform HandSocketOf(WeaponSlot slot) => MountOf(slot)?.handSocket;

        private Mount MountOf(WeaponSlot slot) => slot switch
        {
            WeaponSlot.Pistol => pistol,
            WeaponSlot.Axe => axe,
            WeaponSlot.Medkit => medkit,
            WeaponSlot.Bottle => bottle,
            _ => null
        };

        private bool Owns(WeaponSlot slot) => slot != WeaponSlot.None && inventory && inventory.Owns(slot);

        private static bool CanShowInHand(Mount mount) =>
            mount != null && mount.visual && mount.handSocket && mount.handSocket.gameObject.activeInHierarchy &&
            HasRenderer(mount.visual);

        // An empty or switched-off model must not make the stand-in disappear. The visual's own active state does not
        // count: this rig switches it.
        private static bool HasRenderer(Transform visual)
        {
            foreach (Renderer part in visual.GetComponentsInChildren<Renderer>(true))
            {
                Transform t = part.transform;
                while (t != visual && t.gameObject.activeSelf) t = t.parent;
                if (t == visual && part.enabled) return true;
            }
            return false;
        }

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            thrower = GetComponent<BottleThrower>();
            view = GetComponent<PlayerCamera>();
            health = GetComponent<Combat.Health>();
            animator = modelRoot ? modelRoot.GetComponentInChildren<Animator>(true) : GetComponentInChildren<Animator>(true);
            if (!modelRoot && animator)
                modelRoot = animator.transform;
            if (!modelRoot)
                return; // placeholder player: nothing to attach to

            pistol.handSocket = Resolve(pistol.handSocket, HandSocketName, HumanBodyBones.RightHand);
            pistol.stowSocket = Resolve(pistol.stowSocket, HolsterSocketName, HumanBodyBones.Hips);
            axe.handSocket = Resolve(axe.handSocket, HandSocketName, HumanBodyBones.RightHand);
            axe.stowSocket = Resolve(axe.stowSocket, BackSocketName, HumanBodyBones.Chest);
            medkit.handSocket = Resolve(medkit.handSocket, HandSocketName, HumanBodyBones.RightHand);
            bottle.handSocket = Resolve(bottle.handSocket, HandSocketName, HumanBodyBones.RightHand);
            for (WeaponSlot slot = WeaponSlot.Pistol; slot <= WeaponSlot.Bottle; slot++)
            {
                Mount mount = MountOf(slot);
                for (WeaponSlot other = WeaponSlot.Pistol; other < slot && mount.visual; other++)
                {
                    Transform taken = MountOf(other).visual;
                    if (!taken || !(mount.visual.IsChildOf(taken) || taken.IsChildOf(mount.visual))) continue;
                    Debug.LogWarning($"WeaponSocketRig: {other} and {slot} need two separate visuals. The {slot} visual is ignored.", this);
                    mount.visual = null;
                }
                Prepare(mount);
            }
        }

        // A prefab dragged into the field is as good as an instance under the model.
        private void Prepare(Mount mount)
        {
            if (!mount.visual) return;
            if (!mount.visual.gameObject.scene.IsValid()) mount.visual = Instantiate(mount.visual, modelRoot, false);
            mount.muzzle = FindDeep(mount.visual, MuzzleName);
            mount.visual.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (inventory) inventory.OnKitUsed += HandleKitUsed;
            if (thrower) thrower.OnThrown += HandleThrown;
        }

        private void HandleKitUsed()
        {
            if (shown == WeaponSlot.Medkit) Keep(WeaponSlot.Medkit, usedKitSeconds);
        }

        private void HandleThrown(Combat.ThrownProjectile projectile)
        {
            if (shown != WeaponSlot.Bottle) return; // thrown past the thing in the hand
            bottleGoneUntil = Time.time + emptyAfterThrow;
            Keep(WeaponSlot.Bottle, emptyAfterThrow);
        }

        private void Keep(WeaponSlot slot, float seconds)
        {
            if (Owns(slot) || !CanShowInHand(MountOf(slot))) return; // the next one is there, or a stand-in is drawn
            kept = slot;
            keptOver = inventory.Equipped;
            keptUntil = Time.time + seconds;
        }

        /// <summary>The carried weapon is needed now: it takes the place of a used up item without waiting.</summary>
        internal void ShowCarried()
        {
            if (!IsKeeping) return;
            kept = WeaponSlot.None;
            if (isActiveAndEnabled) Refresh();
        }

        // Nobody moves the visuals while the rig is off, so none may stay behind in the hand next to a stand-in.
        private void OnDisable()
        {
            if (inventory) inventory.OnKitUsed -= HandleKitUsed;
            if (thrower) thrower.OnThrown -= HandleThrown;
            shown = kept = WeaponSlot.None;
            bottleGoneUntil = 0f;
            for (WeaponSlot slot = WeaponSlot.Pistol; slot <= WeaponSlot.Bottle; slot++)
                if (MountOf(slot).visual) MountOf(slot).visual.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            // A new aim asks for the weapon. One that was already held during the throw does not cut the throw short.
            bool aiming = view && view.IsAiming;
            if (aiming && !wasAiming) kept = WeaponSlot.None;
            wasAiming = aiming;
            if (!IsKeeping) kept = WeaponSlot.None;
            Refresh();
        }

        private void Refresh()
        {
            shown = Equipped;
            if (shown != WeaponSlot.Bottle) bottleGoneUntil = 0f;
            for (WeaponSlot slot = WeaponSlot.Pistol; slot <= WeaponSlot.Bottle; slot++)
                Apply(MountOf(slot), Owns(slot) || slot == kept, shown == slot, slot == WeaponSlot.Bottle && Time.time < bottleGoneUntil);
        }

        private static void Apply(Mount mount, bool owned, bool equipped, bool gone)
        {
            if (!mount.visual)
                return;

            Transform target = !owned ? null : !equipped ? mount.stowSocket : CanShowInHand(mount) ? mount.handSocket : null;
            bool visible = owned && !gone && (target || (!equipped && !mount.hideWhenStowSocketMissing));
            if (mount.visual.gameObject.activeSelf != visible)
                mount.visual.gameObject.SetActive(visible);
            if (!target || (mount.initialized && mount.currentParent == target))
                return;

            // The weapon prefab is authored with its grip at the origin (SOCKETS.csv: +Z forward, +Y up), so the
            // socket transform carries any offset and the weapon sits at local zero.
            mount.visual.SetParent(target, false);
            mount.visual.localPosition = Vector3.zero;
            mount.visual.localRotation = Quaternion.identity;
            mount.currentParent = target;
            mount.initialized = true;
        }

        private Transform Resolve(Transform assigned, string socketName, HumanBodyBones bone)
        {
            if (assigned)
                return assigned;
            Transform found = FindDeep(modelRoot, socketName);
            if (found || !createSocketsOnHumanoidBones || !animator || !animator.isHuman)
                return found;

            Transform boneTransform = animator.GetBoneTransform(bone);
            if (!boneTransform)
                return null;
            Transform existing = boneTransform.Find(socketName);
            if (existing)
                return existing;
            var socket = new GameObject(socketName).transform;
            socket.SetParent(boneTransform, false);
            return socket;
        }

        private static Transform FindDeep(Transform root, string childName)
        {
            if (!root)
                return null;
            if (root.name == childName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), childName);
                if (found)
                    return found;
            }
            return null;
        }
    }
}
