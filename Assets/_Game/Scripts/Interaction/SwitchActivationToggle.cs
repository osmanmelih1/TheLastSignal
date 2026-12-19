using UnityEngine;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// Turns scene objects on or off once an <see cref="ObjectiveSwitch"/> activates, for example the main lights
    /// when the generator restores power. Restart reloads the scene, which returns the objects to their saved state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SwitchActivationToggle : MonoBehaviour
    {
        [SerializeField] private ObjectiveSwitch source;
        [SerializeField] private GameObject[] enableOnActivate = System.Array.Empty<GameObject>();
        [SerializeField] private GameObject[] disableOnActivate = System.Array.Empty<GameObject>();

        private void OnEnable()
        {
            if (!source)
            {
                Debug.LogError("SwitchActivationToggle requires an ObjectiveSwitch.", this);
                enabled = false;
                return;
            }
            source.Activated += Apply;
            if (source.IsActivated)
                Apply();
        }

        private void OnDisable()
        {
            if (source)
                source.Activated -= Apply;
        }

        private void Apply()
        {
            foreach (GameObject target in enableOnActivate)
                if (target)
                    target.SetActive(true);
            foreach (GameObject target in disableOnActivate)
                if (target)
                    target.SetActive(false);
        }
    }
}
