using System.Collections;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// Sandbox-only shooting target. Flashes when damaged, then on death disables its colliders,
    /// turns dark red and topples over before deactivating.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Health))]
    public sealed class SandboxTarget : MonoBehaviour
    {
        [SerializeField] private Color hitFlashColor = Color.white;
        [SerializeField] private Color deathColor = new(0.45f, 0.05f, 0.05f);
        [SerializeField, Min(0.01f)] private float hitFlashDuration = 0.08f;
        [SerializeField, Min(0.05f)] private float deathDuration = 0.6f;
        [SerializeField, Min(0f)] private float deathLinger = 0.4f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Health health;
        private Renderer[] renderers;
        private MaterialPropertyBlock block;
        private int lastHealth;
        private bool dying;
        private Coroutine flash;

        private void Awake()
        {
            health = GetComponent<Health>();
            renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
        }

        // Health initializes in its own Awake, which may run after this OnEnable.
        private void Start() => lastHealth = health.Current;

        private void OnEnable()
        {
            health.OnChanged += HandleChanged;
            health.OnDied += HandleDied;
        }

        private void OnDisable()
        {
            health.OnChanged -= HandleChanged;
            health.OnDied -= HandleDied;
        }

        private void HandleChanged(int current, int maximum)
        {
            bool damaged = current < lastHealth;
            lastHealth = current;
            if (!damaged || dying || !isActiveAndEnabled)
                return;

            if (flash != null)
                StopCoroutine(flash);
            flash = StartCoroutine(Flash());
        }

        private void HandleDied()
        {
            if (dying || !isActiveAndEnabled)
                return;

            dying = true;
            if (flash != null)
                StopCoroutine(flash);
            StartCoroutine(Die());
        }

        private IEnumerator Flash()
        {
            SetTint(hitFlashColor);
            yield return new WaitForSeconds(hitFlashDuration);
            ClearTint();
            flash = null;
        }

        private IEnumerator Die()
        {
            // Stop blocking shots and interactions immediately.
            foreach (Collider part in GetComponentsInChildren<Collider>())
                part.enabled = false;
            SetTint(deathColor);
            Debug.Log($"{name} destroyed.", this);

            Bounds area = renderers.Length > 0 ? renderers[0].bounds : new Bounds(transform.position, Vector3.one);
            Vector3 pivot = new(area.center.x, area.min.y, area.center.z);
            Vector3 axis = transform.right;
            float turned = 0f;
            while (turned < 90f)
            {
                float step = Mathf.Min(90f - turned, 90f * Time.deltaTime / deathDuration);
                transform.RotateAround(pivot, axis, step);
                turned += step;
                yield return null;
            }

            yield return new WaitForSeconds(deathLinger);
            gameObject.SetActive(false);
        }

        private void SetTint(Color color)
        {
            foreach (Renderer part in renderers)
            {
                if (!part)
                    continue;
                part.GetPropertyBlock(block);
                block.SetColor(BaseColorId, color);
                block.SetColor(ColorId, color);
                part.SetPropertyBlock(block);
            }
        }

        private void ClearTint()
        {
            foreach (Renderer part in renderers)
                if (part)
                    part.SetPropertyBlock(null);
        }
    }
}
