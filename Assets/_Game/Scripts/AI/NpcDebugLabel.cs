using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.AI
{
    /// <summary>Sandbox-only world-space label that shows an NPC's current state for testing.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(NpcBrain))]
    public sealed class NpcDebugLabel : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float height = 2.6f;

        private const float PixelsPerMeter = 100f;
        private NpcBrain brain;
        private GameObject labelRoot;
        private Text label;

        private void Awake()
        {
            brain = GetComponent<NpcBrain>();
            // A prefab can still carry an enabled debug label into a production encounter.
            if (gameObject.scene.name != "GameplaySandbox")
            {
                enabled = false;
                return;
            }
            labelRoot = new GameObject($"StateLabel_{name}", typeof(RectTransform));
            var canvas = labelRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)labelRoot.transform;
            rect.sizeDelta = new Vector2(200f, 30f);
            rect.localScale = Vector3.one / PixelsPerMeter;
            Vector2 centre = new(0.5f, 0.5f);
            label = HudFactory.CreateText("State", labelRoot.transform, centre, centre, Vector2.zero,
                new Vector2(200f, 30f), 20, TextAnchor.MiddleCenter);
        }

        private void OnEnable()
        {
            brain.StateChanged += HandleStateChanged;
            if (labelRoot)
                labelRoot.SetActive(true);
        }

        private void OnDisable()
        {
            brain.StateChanged -= HandleStateChanged;
            if (labelRoot)
                labelRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (labelRoot)
                Destroy(labelRoot);
        }

        private void HandleStateChanged(NpcState previous, NpcState next)
        {
            if (label)
                label.text = next.ToString().ToUpperInvariant();
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (!labelRoot || !view)
                return;
            labelRoot.transform.position = transform.position + Vector3.up * height;
            labelRoot.transform.rotation = view.transform.rotation;
        }
    }
}
