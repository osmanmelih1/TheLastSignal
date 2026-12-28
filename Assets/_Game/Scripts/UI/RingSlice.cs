using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>A flat piece of a ring for the equipment wheel, drawn as a mesh so its edge stays sharp at any size.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RingSlice : MaskableGraphic
    {
        private float inner, outer, from, to;

        /// <summary>Angles in degrees, clockwise from the top. Radii in canvas units.</summary>
        public void Shape(float innerRadius, float outerRadius, float fromDegrees, float toDegrees)
        {
            inner = innerRadius;
            outer = outerRadius;
            from = fromDegrees;
            to = toDegrees;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(to - from) / 3f));
            const float feather = 1.5f;
            Color clear = color;
            clear.a = 0f;
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                mesh.AddVert(direction * (inner - feather), clear, Vector2.zero);
                mesh.AddVert(direction * inner, color, Vector2.zero);
                mesh.AddVert(direction * outer, color, Vector2.zero);
                mesh.AddVert(direction * (outer + feather), clear, Vector2.zero);
                if (i == 0) continue;
                int b = i * 4, a = b - 4;
                for (int k = 0; k < 3; k++)
                {
                    mesh.AddTriangle(a + k, a + k + 1, b + k + 1);
                    mesh.AddTriangle(a + k, b + k + 1, b + k);
                }
            }
        }
    }
}
