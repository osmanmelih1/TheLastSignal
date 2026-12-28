using TheLastSignal.AI;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>Keep the courtyard quiet during the weapon tutorial, including sprint noise.</summary>
    public sealed class WeaponEncounter : MonoBehaviour
    {
        [SerializeField] private Inventory inventory;
        [SerializeField] private RunnerBrain runner;

        private void Awake()
        {
            // The player of a chapter entered on foot is the one that walked in, not the scene's own.
            if (!inventory)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player) inventory = player.GetComponent<Inventory>();
            }
            if (!inventory || !runner || transform.IsChildOf(runner.transform))
            {
                Debug.LogError("WeaponEncounter needs the player inventory and a separate Runner.", this);
                enabled = false;
                return;
            }

            runner.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (inventory)
                inventory.OnChanged += CheckWeapon;
        }


        private void Start() => CheckWeapon();

        private void OnDisable()
        {
            if (inventory)
                inventory.OnChanged -= CheckWeapon;
        }

        private void CheckWeapon()
        {
            if (!inventory.HasWeapon || !runner)
                return;

            runner.gameObject.SetActive(true);
            enabled = false;
        }
    }
}
