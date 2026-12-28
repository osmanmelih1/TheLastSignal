using TheLastSignal.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// World-space health bar for the GameplaySandbox test scene. In the chapters enemies show no bar: their health is
    /// read from hits, stagger and death. The prefabs keep this component, so the rule holds for every enemy, also for
    /// those a wave spawns. The bar lives in its own root object so the target's non-uniform scale does not distort it.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Health))]
    public sealed class WorldHealthBar : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float heightOffset = 0.35f;
        [SerializeField, Min(0.1f)] private float width = 1.2f;
        [SerializeField] private Color fillColor = new(0.85f, 0.15f, 0.15f);

        private const float PixelsPerMeter = 100f;

        private Health health;
        private Collider bounds;
        private GameObject barRoot;
        private Image fill;
        private Text label;

        private void Awake()
        {
            health = GetComponent<Health>();
            if (gameObject.scene.name != "GameplaySandbox")
            {
                enabled = false;
                return;
            }
            bounds = GetComponentInChildren<Collider>();
            BuildBar();
        }

        private void OnEnable()
        {
            health.OnChanged += Refresh;
            if (barRoot)
                barRoot.SetActive(true);
        }

        // Health initializes in its own Awake, which may run after this OnEnable. Read the snapshot here.
        private void Start() => Refresh(health.Current, health.Maximum);

        private void OnDisable()
        {
            health.OnChanged -= Refresh;
            if (barRoot)
                barRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (barRoot)
                Destroy(barRoot);
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (!barRoot || !view)
                return;

            float top = bounds && bounds.enabled ? bounds.bounds.max.y : transform.position.y + 1f;
            Vector3 position = transform.position;
            barRoot.transform.position = new Vector3(position.x, top + heightOffset, position.z);
            // Billboard: face the same way as the camera so the bar never mirrors.
            barRoot.transform.rotation = view.transform.rotation;
        }

        private void BuildBar()
        {
            barRoot = new GameObject($"HealthBar_{name}", typeof(RectTransform));
            var canvas = barRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)barRoot.transform;
            rect.sizeDelta = new Vector2(width * PixelsPerMeter, 30f);
            rect.localScale = Vector3.one / PixelsPerMeter;

            Vector2 centre = new(0.5f, 0.5f);
            HudFactory.CreateBar("Bar", barRoot.transform, centre, centre, Vector2.zero,
                new Vector2(width * PixelsPerMeter, 14f), new Color(0f, 0f, 0f, 0.7f), fillColor, out fill);
            label = HudFactory.CreateText("Label", barRoot.transform, centre, new Vector2(0.5f, 0f),
                new Vector2(0f, 9f), new Vector2(width * PixelsPerMeter, 20f), 16, TextAnchor.LowerCenter);
        }

        private void Refresh(int current, int maximum)
        {
            HudFactory.SetFill(fill, maximum > 0 ? (float)current / maximum : 0f);
            if (label)
                label.text = current > 0 ? $"{current}/{maximum}" : "DESTROYED";
        }
    }
}
