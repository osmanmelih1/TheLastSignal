using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    // Only numbers survive the preview scene. Both projections use the same metres-to-pixels ratio.
    internal sealed class AlignmentPreview
    {
        readonly Vector3 center, left, right, hips, head, forward;
        readonly float height, radius, marker;
        readonly Bounds skin;
        readonly bool player;

        public AlignmentPreview(Vector3 center, float height, float radius, float marker, Bounds skin,
            Vector3 left, Vector3 right, Vector3 hips, Vector3 head, Vector3 forward, bool player)
        {
            this.center = center;
            this.height = height;
            this.radius = radius;
            this.marker = marker;
            this.skin = skin;
            this.left = left;
            this.right = right;
            this.hips = hips;
            this.head = head;
            this.forward = forward;
            this.player = player;
        }

        public void Draw()
        {
            var area = GUILayoutUtility.GetRect(100, 198, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(area, new Color(0.09f, 0.11f, 0.14f));
            GUI.BeginGroup(area);
            Handles.BeginGUI();
            var old = Handles.color;
            try
            {
                var label = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white } };
                float top = Mathf.Max(center.y + height / 2, skin.max.y, head.y, marker);
                float bottom = Mathf.Min(center.y - height / 2, skin.min.y, left.y, right.y);
                float width = Mathf.Max(Mathf.Abs(skin.min.x), Mathf.Abs(skin.max.x), Mathf.Abs(skin.min.z),
                    Mathf.Abs(skin.max.z), radius);
                float unit = Mathf.Min(142 / (top - bottom), area.width * 0.21f / width);
                for (int axis = 0; axis <= 2; axis += 2)
                {
                    float x = area.width * (axis == 0 ? 0.25f : 0.75f);
                    Vector3 P(Vector3 p) => new(x + unit * p[axis], 26 + unit * (top - p.y), 0);
                    GUI.Label(new Rect(x - 60, 2, 130, 20), axis == 0 ? "Önden   X / Y" : "Yandan   Z / Y", label);
                    Handles.color = new Color(0.35f, 0.44f, 0.54f);
                    var min = P(skin.min);
                    var max = P(skin.max);
                    Handles.DrawPolyLine(min, new Vector3(min.x, max.y), max, new Vector3(max.x, min.y), min);
                    Handles.color = new Color(0.32f, 0.85f, 1f);
                    var ends = Vector3.up * (height / 2 - radius);
                    var a = P(center + ends);
                    var b = P(center - ends);
                    var side = Vector3.right * unit * radius;
                    Handles.DrawWireArc(a, Vector3.forward, Vector3.left, 180, unit * radius);
                    Handles.DrawWireArc(b, Vector3.forward, Vector3.right, 180, unit * radius);
                    Handles.DrawLine(a - side, b - side);
                    Handles.DrawLine(a + side, b + side);
                    Handles.color = Color.white;
                    Handles.DrawPolyLine(P(left), P(hips), P(right));
                    Handles.DrawLine(P(hips), P(head));
                    Handles.DrawSolidDisc(P(head), Vector3.forward, 4);
                    Handles.color = Color.green;
                    Handles.DrawLine(P(hips), P(hips + forward * 0.45f));
                    Handles.color = Color.yellow;
                    var aim = P(Vector3.up * marker);
                    Handles.DrawLine(aim - side, aim + side);
                }
                GUI.Label(new Rect(8, 175, area.width - 12, 20),
                    $"Mavi kapsül   •   Gri mesh sınırı   •   Yeşil yön   •   Sarı {(player ? "kamera hedefi" : "saldırı")} yüksekliği", label);
            }
            finally
            {
                Handles.color = old;
                Handles.EndGUI();
                GUI.EndGroup();
            }
        }
    }
}
