using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// One procedural mesh, like the tube of an old oscilloscope: a phase-independent grid, a solid reference and the dashed
    /// antenna, both with a faint glow around them. Before the channel is found the antenna shows noise, which calms down close
    /// to it. The noise never touches the reference and is gone while the two waves are being laid over each other.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SignalScope : MaskableGraphic
    {
        private int degrees;
        private bool online, aligned;
        private float noise, sweep;
        private int seed;

        /// <summary>0 a clean channel, 1 nothing but static.</summary>
        internal void SetNoise(float amount)
        {
            noise = Mathf.Clamp01(amount);
        }

        private void Update()
        {
            if (!Application.isPlaying || (sweep += Time.deltaTime) < 0.05f) return;
            sweep = 0f;
            seed++;
            if (!online) SetVerticesDirty();
        }

        internal void SetTrace(int offset, bool connected, bool locked)
        {
            if (degrees == offset && online == connected && aligned == locked) return;
            degrees = offset;
            online = connected;
            aligned = locked;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect area = rectTransform.rect;
            Color grid = new(0.12f, 0.215f, 0.2f);
            for (int i = 0; i <= 24; i++)
            {
                float x = area.xMin + area.width * i / 24f;
                Line(mesh, new(x, area.yMin), new(x, area.yMax), grid, i % 6 == 0 ? 2 : 1);
            }
            for (int i = 0; i <= 8; i++)
            {
                float y = area.yMin + area.height * i / 8f;
                Line(mesh, new(area.xMin, y), new(area.xMax, y), grid, i == 4 ? 3 : 1);
            }
            var mint = new Color(0.38f, 0.95f, 0.81f);
            Trace(mesh, area, 0, new Color(mint.r, mint.g, mint.b, 0.1f), false, 13f);
            Trace(mesh, area, 0, mint, false, 3f);
            if (!online)
            {
                Static(mesh, area);
                return;
            }
            Color tone = aligned ? Color.white : UiTheme.Accent;
            Trace(mesh, area, degrees, new Color(tone.r, tone.g, tone.b, 0.1f), true, 15f);
            Trace(mesh, area, degrees, tone, true, 5f);
        }

        // What the antenna picks up away from the channel. Low enough to keep clear of the crests of the reference.
        private void Static(VertexHelper mesh, Rect area)
        {
            var random = new System.Random(seed);
            Vector2 previous = default;
            for (int i = 0; i <= 150; i++)
            {
                float t = i / 150f;
                float hiss = ((float)random.NextDouble() - 0.5f) * noise, hum = Mathf.Sin((t * 1080f + seed * 23f) * Mathf.Deg2Rad) * (1f - noise);
                Vector2 next = new(area.xMin + t * area.width, area.center.y + area.height * (0.3f * hiss + 0.16f * hum));
                if (i > 0) Line(mesh, previous, next, UiTheme.Accent, 2f);
                previous = next;
            }
        }

        private static void Trace(VertexHelper mesh, Rect area, int phase, Color tone, bool dashed, float width)
        {
            Vector2 previous = default;
            const int segments = 240;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float wave = Mathf.Sin((t * 1080f + phase) * Mathf.Deg2Rad);
                Vector2 next = new(area.xMin + t * area.width, area.center.y + area.height * 0.36f * wave);
                if (i > 0 && (!dashed || i % 6 < 4))
                    Line(mesh, previous, next, tone, width);
                previous = next;
            }
        }

        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, Color tone, float width)
        {
            Vector2 normal = Vector2.Perpendicular(b - a).normalized * (width * 0.5f);
            int first = mesh.currentVertCount;
            mesh.AddVert(a + normal, tone, Vector2.zero);
            mesh.AddVert(b + normal, tone, Vector2.zero);
            mesh.AddVert(b - normal, tone, Vector2.zero);
            mesh.AddVert(a - normal, tone, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
