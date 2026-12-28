using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Draws where the bottle in the hand would fly while the right mouse button is held: a dotted arc that ends at the
    /// first contact, and a ring lying on that surface. It decides nothing. Every frame it asks <see cref="BottleThrower"/>
    /// for the throw that the left button would make at this moment, so whatever forbids the throw also hides the view.
    /// Runs after the camera has moved. <see cref="BottleThrower"/> creates it, no prefab needs it.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class BottleAimView : MonoBehaviour
    {
        private const int RingPoints = 32;
        private BottleThrower thrower;
        private PlayerCamera view;
        private LineRenderer path, ring;
        private Material dotted, solid;

        public ThrowPrediction Prediction { get; private set; }
        public bool Visible => path && path.enabled;
        public bool RingVisible => ring && ring.enabled;

        internal static BottleAimView Create(BottleThrower thrower, PlayerCamera view, ThrowableConfig config)
        {
            var made = new GameObject("Bottle aim").AddComponent<BottleAimView>();
            made.transform.SetParent(thrower.transform, false);
            made.thrower = thrower;
            made.view = view;
            made.Prediction = new ThrowPrediction(config.PreviewSeconds);
            Shader shader = Resources.Load<Shader>("AimLine");
            if (!shader)
            {
                Debug.LogError("Missing AimLine shader. Throwing works, the preview stays off.", thrower);
                made.enabled = false;
                return made;
            }
            made.dotted = new Material(shader);
            made.dotted.SetFloat("_Dash", 0.16f);
            made.solid = new Material(shader);
            made.path = made.Line("Path", made.dotted, config.PreviewWidth);
            made.path.textureMode = LineTextureMode.Tile;
            // Thin at the hand, where it is close to the camera, and faded in so it does not cover the character.
            made.path.widthCurve = AnimationCurve.Linear(0f, 0.45f, 1f, 1.6f);
            made.path.colorGradient = Fade(config.PreviewColor);
            made.ring = made.Line("Impact ring", made.solid, config.PreviewWidth);
            made.ring.useWorldSpace = false;
            made.ring.loop = true;
            made.ring.alignment = LineAlignment.TransformZ;
            made.ring.startColor = made.ring.endColor = config.PreviewColor;
            made.ring.positionCount = RingPoints;
            for (int i = 0; i < RingPoints; i++)
            {
                float angle = i * 2f * Mathf.PI / RingPoints;
                made.ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f));
            }
            made.Hide();
            return made;
        }

        private static Gradient Fade(Color color)
        {
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(color.a, 0.12f), new GradientAlphaKey(color.a, 1f) });
            return fade;
        }

        private LineRenderer Line(string label, Material material, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            line.positionCount = 0;
            return line;
        }

        private void LateUpdate()
        {
            if (!view.BottleAim || SceneFlow.IsTransitioning || !thrower.TryPredict(Prediction))
            {
                Hide();
                return;
            }
            path.positionCount = Prediction.Count;
            path.SetPositions(Prediction.Points);
            path.enabled = true;
            ring.enabled = Prediction.HasImpact;
            if (!Prediction.HasImpact) return;
            Vector3 normal = Prediction.ImpactNormal;
            Transform place = ring.transform;
            place.SetPositionAndRotation(Prediction.ImpactPoint + normal * 0.03f,
                Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up));
            // Grows with the distance, so it stays readable at the end of a long throw.
            float radius = Mathf.Clamp(Vector3.Distance(place.position, thrower.transform.position) * 0.03f, 0.2f, 0.55f);
            place.localScale = Vector3.one * radius;
            ring.widthMultiplier = radius * 0.35f; // broad, because a floor is mostly seen at a flat angle
        }

        private void Hide()
        {
            if (path) path.enabled = false;
            if (ring) ring.enabled = false;
            Prediction?.Clear();
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (dotted) Destroy(dotted);
            if (solid) Destroy(solid);
        }
    }
}
