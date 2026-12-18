using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Weapon), typeof(Interactor), typeof(PlayerCamera))]
    public sealed class PlayerActions : MonoBehaviour
    {
        private Weapon weapon;
        private Interactor interactor;
        private Inventory inventory;
        private Health health;
        private PlayerCamera playerCamera;
        private InputAction attack;
        private InputAction interact;

        private void Awake()
        {
            weapon = GetComponent<Weapon>();
            interactor = GetComponent<Interactor>();
            inventory = GetComponent<Inventory>();
            health = GetComponent<Health>();
            playerCamera = GetComponent<PlayerCamera>();
            attack = InputSystem.actions?.FindAction("Player/Attack");
            interact = InputSystem.actions?.FindAction("Player/Interact");
            if (attack == null || interact == null)
            {
                Debug.LogError("PlayerActions requires Player/Attack and Player/Interact.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (!playerCamera.GameplayInputReady || health.IsDead || Time.timeScale <= 0f)
                return;

            if (attack.enabled && attack.WasPressedThisFrame())
                weapon.TryFire();
            // Respect the Hold interaction configured on the shared action.
            if (interact.enabled && interact.WasPerformedThisFrame())
                interactor.TryInteract();
            if (Keyboard.current?.hKey.wasPressedThisFrame == true)
                inventory.TryUseKit(health);
        }
    }
}
