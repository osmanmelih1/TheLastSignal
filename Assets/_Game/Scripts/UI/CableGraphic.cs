using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>A hanging cable drawn as one shaded strip between two points of the parent rectangle, with its shadow on the plate behind.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CableGraphic : MaskableGraphic
    {
        private const int Steps = 36;
        private static readonly float[] Across = { -1.1f, -1f, -0.72f, -0.42f, -0.2f, 0.3f, 0.75f, 1f, 1.1f };
        private static readonly float[] Shade = { 0.2f, 0.34f, 0.85f, 1.42f, 1.12f, 0.88f, 0.5f, 0.24f, 0.18f };
        private static readonly float[] ShadowAcross = { -1.9f, -0.7f, 0.7f, 1.9f };
        private static readonly float[] ShadowDark = { 0f, 0.5f, 0.5f, 0f };

        private Vector2 from, to;
        private float radius = 9f, sag;

        /// <summary>The cable leaves both ends sideways, so it always looks plugged in.</summary>
        public void Shape(Vector2 start, Vector2 end, float thickness, float slack)
        {
            if (from == start && to == end && Mathf.Approximately(sag, slack)) return;
            from = start;
            to = end;
            radius = thickness * 0.5f;
            sag = slack;
            SetVerticesDirty();
        }

        private Vector2 Point(float t)
        {
            float pull = Mathf.Clamp(Mathf.Abs(to.x - from.x) * 0.5f, 30f, 230f);
            Vector2 a = from + new Vector2(pull, -sag), b = to + new Vector2(-pull, -sag);
            float u = 1f - t;
            return u * u * u * from + 3f * u * u * t * a + 3f * u * t * t * b + t * t * t * to;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Strip(mesh, ShadowAcross, true);
            Strip(mesh, Across, false);
        }

        // The slack hangs clear of the plate, so the shadow falls further away from the cable there than at the ends.
        private void Strip(VertexHelper mesh, float[] across, bool shadow)
        {
            int columns = across.Length, first = mesh.currentVertCount;
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps;
                Vector2 middle = Point(t), along = Point(Mathf.Min(1f, t + 0.01f)) - Point(Mathf.Max(0f, t - 0.01f));
                Vector2 side = new Vector2(along.y, -along.x).normalized;
                if (shadow) middle += new Vector2(5f, -8f) * (0.35f + Mathf.Sin(Mathf.PI * t));
                for (int k = 0; k < columns; k++)
                {
                    Color tone = shadow ? new Color(0f, 0f, 0f, ShadowDark[k]) : color * Shade[k];
                    if (!shadow) tone.a = k == 0 || k == columns - 1 ? 0f : color.a;
                    mesh.AddVert(middle + side * (across[k] * radius), tone, Vector2.zero);
                }
                if (i == 0) continue;
                int b = first + i * columns, a = b - columns;
                for (int k = 0; k < columns - 1; k++)
                {
                    mesh.AddTriangle(a + k, a + k + 1, b + k + 1);
                    mesh.AddTriangle(a + k, b + k + 1, b + k);
                }
            }
        }
    }
}
