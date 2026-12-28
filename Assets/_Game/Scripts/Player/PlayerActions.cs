using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Player
{
    // After camera/session input gates, before weapon timers and presentation listeners.
    [DefaultExecutionOrder(-10), DisallowMultipleComponent]
    [RequireComponent(typeof(Weapon), typeof(Interactor), typeof(PlayerCamera))]
    public sealed class PlayerActions : MonoBehaviour
    {
        private Weapon weapon;
        private AxeMelee axe;
        private Interactor interactor;
        private Inventory inventory;
        private Health health;
        private PlayerCamera playerCamera;
        private BottleThrower thrower;
        private WeaponSocketRig sockets;
        private InputAction attack;
        // "Previous" and "Next" are the project's action names for the keys 1 and 2 (and the left and right d-pad).
        private InputAction axeKey, pistolKey, quickSwitch, wheel;
        private EquipmentSelector selector;
        private InputAction reload;
        private InputAction interact;
        private InputAction throwBottle;
        // After an item was used with the attack button, a quick second click must not fire the weapon that came back.
        private const float ClickGuard = 0.35f;
        private float attackAllowedAt;

        private void Awake()
        {
            weapon = GetComponent<Weapon>();
            // Existing chapter players need no serialized changes. An authored component overrides the defaults.
            if (!TryGetComponent(out axe))
                axe = gameObject.AddComponent<AxeMelee>();
            if (!TryGetComponent(out selector))
                selector = gameObject.AddComponent<EquipmentSelector>();
            interactor = GetComponent<Interactor>();
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
            playerCamera = GetComponent<PlayerCamera>();
            thrower = GetComponent<BottleThrower>();
            sockets = GetComponent<WeaponSocketRig>(); // optional, presentation only
        }

        // Rebind project actions when the Editor reloads scripts during Play Mode.
        private void OnEnable()
        {
            reload = InputSystem.actions?.FindAction("Player/Reload");
            attack = InputSystem.actions?.FindAction("Player/Attack");
            axeKey = InputSystem.actions?.FindAction("Player/Previous");
            pistolKey = InputSystem.actions?.FindAction("Player/Next");
            quickSwitch = InputSystem.actions?.FindAction("Player/QuickSwitch");
            wheel = InputSystem.actions?.FindAction("Player/EquipmentWheel");
            interact = InputSystem.actions?.FindAction("Player/Interact");
            // Optional: bottle throwing only needs this action when a BottleThrower is present.
            throwBottle = InputSystem.actions?.FindAction("Player/Throw");
            if (thrower && throwBottle == null)
                Debug.LogWarning("PlayerActions: Player/Throw action is missing, bottle throwing disabled.", this);
            if (attack == null || interact == null || reload == null)
            {
                Debug.LogError("PlayerActions requires Player/Attack, Player/Reload and Player/Interact.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (selector) selector.Cancel();
        }

        private void Update()
        {
            // The open wheel takes the pointer. Nothing pressed meanwhile reaches a weapon or an item.
            if (selector.IsOpen)
            {
                selector.Drive(wheel != null && wheel.IsPressed(),
                    Mouse.current?.delta.ReadValue() ?? Vector2.zero, Gamepad.current?.rightStick.ReadValue() ?? Vector2.zero);
                return;
            }
            if (!playerCamera.GameplayInputReady || health.IsDead || Time.timeScale <= 0f)
                return;

            // Free look: the crosshair is not where the player faces. PlayerCamera brings the view back on an attack; the
            // next press then counts.
            if (playerCamera.FreeLooking)
            {
                if (inventory.PistolEquipped && Pressed(reload)) Reload();
                return;
            }

            if (Pressed(wheel) && selector.TryOpen())
                return;

            // A switch consumes the combat press. Two weapon keys on the same frame cancel each other out.
            // One frame uses at most one kit and one bottle, however many of their keys are pressed together.
            bool healed = false, thrown = false;
            bool one = Pressed(axeKey);
            bool two = Pressed(pistolKey);
            if (one || two)
            {
                if (one != two) inventory.ToggleWeapon(one ? WeaponSlot.Axe : WeaponSlot.Pistol);
            }
            else if (Pressed(quickSwitch))
                inventory.QuickSwitch();
            else if (inventory.PistolEquipped && Pressed(reload))
                Reload();
            else if (Pressed(attack) && Time.time >= attackAllowedAt)
            {
                // The hand may still show the last kit or bottle, which is used up.
                if (sockets) sockets.ShowCarried();
                if (inventory.PistolEquipped) weapon.TryFire();
                else if (inventory.Equipped == WeaponSlot.Axe && axe) axe.TryAttack();
                else if (inventory.Equipped == WeaponSlot.Medkit) healed = UseItem(inventory.TryUseKit(health));
                else if (inventory.Equipped == WeaponSlot.Bottle && thrower) thrown = UseItem(thrower.TryThrow());
            }
            // Respect the Hold interaction configured on the shared action.
            if (interact.enabled && interact.WasPerformedThisFrame())
            {
                interactor.TryInteract();
                // An interaction can hand control to a cinematic in the middle of this frame.
                if (!isActiveAndEnabled) return;
            }
            if (!thrown && thrower && Pressed(throwBottle))
                thrower.TryThrow();
            if (!healed && Keyboard.current?.hKey.wasPressedThisFrame == true)
                inventory.TryUseKit(health);
        }

        private void Reload()
        {
            if (sockets) sockets.ShowCarried();
            weapon.TryReload();
        }

        private bool UseItem(bool used)
        {
            if (used) attackAllowedAt = Time.time + ClickGuard;
            return used;
        }

        private static bool Pressed(InputAction action) =>
            action != null && action.enabled && action.WasPressedThisFrame();
    }
}
