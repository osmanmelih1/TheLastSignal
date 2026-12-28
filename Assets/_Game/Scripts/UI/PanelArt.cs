using System;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Surfaces of the two machines the player works on by hand, the generator board and the roof radio: worn paint, bolts,
    /// domes, glow and the glass of an old screen. All drawn once by the game itself, so no picture is shipped. They only lie
    /// under or around what has to be read, never over it.
    /// </summary>
    internal static class PanelArt
    {
        private const int Tile = 256;
        private static Texture2D worn, lines;
        private static Sprite dome, glow, edge, bolt;

        // ---------- pieces ----------

        /// <summary>Painted sheet metal with scratches and stains, tinted. The pattern keeps its size on every plate.</summary>
        public static RawImage Metal(string name, Transform parent, Vector2 at, Vector2 size, Color paint, float shift = 0f)
        {
            RectTransform rect = UiTheme.Rect(name, parent);
            UiTheme.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), at, size);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Worn;
            image.uvRect = new Rect(shift, shift * 0.7f, size.x / 420f, size.y / 420f);
            image.color = paint;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Dirt that has settled along the edges of a plate.</summary>
        public static Image Grime(Transform parent, Vector2 at, Vector2 size, float strength)
        {
            Image image = Spot("Grime", parent, at, size, new Color(0.02f, 0.016f, 0.012f, strength), Edge);
            return image;
        }

        public static Image Spot(string name, Transform parent, Vector2 at, Vector2 size, Color color, Sprite shape)
        {
            var centre = new Vector2(0.5f, 0.5f);
            Image image = HudFactory.CreateImage(name, parent, centre, centre, at, size, color);
            image.sprite = shape;
            return image;
        }

        /// <summary>A frame with a lit and a shaded side. Raised it stands out of the plate, otherwise it is pressed into it.</summary>
        public static Bevel Frame(string name, Transform parent, Vector2 at, Vector2 size, float width, Color color, bool raised)
        {
            RectTransform rect = UiTheme.Rect(name, parent);
            UiTheme.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), at, size);
            var bevel = rect.gameObject.AddComponent<Bevel>();
            bevel.raycastTarget = false;
            bevel.color = color;
            bevel.Shape(width, raised);
            return bevel;
        }

        public static void Bolt(Transform parent, Vector2 at, float size, float turn, Color metal)
        {
            Spot("Bolt shadow", parent, at + new Vector2(2f, -3f), Vector2.one * size * 1.5f, new Color(0f, 0f, 0f, 0.55f), Glow);
            Spot("Bolt", parent, at, Vector2.one * size, metal, BoltHead).rectTransform.localEulerAngles = new Vector3(0f, 0f, turn);
        }

        /// <summary>Old glass over a screen: fine lines, darker corners, one pale reflection. Faint enough to read through.</summary>
        public static void Glass(Transform parent, Vector2 at, Vector2 size)
        {
            RectTransform rect = UiTheme.Rect("Scan lines", parent);
            UiTheme.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), at, size);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Lines;
            image.uvRect = new Rect(0f, 0f, 1f, size.y / 4f);
            image.color = new Color(0f, 0f, 0f, 0.2f);
            image.raycastTarget = false;
            Spot("Corners", parent, at, size, new Color(0f, 0f, 0f, 0.5f), Edge);
            Spot("Reflection", parent, at + new Vector2(-size.x * 0.3f, size.y * 0.3f), new Vector2(size.x * 0.5f, size.y * 0.55f), new Color(0.75f, 0.9f, 0.95f, 0.045f), Glow);
        }

        // ---------- drawn once ----------

        /// <summary>A half ball lit from above on the left. White, to be tinted.</summary>
        public static Sprite Dome => dome ? dome : dome = Paint("Dome", 64, p =>
        {
            float r = p.magnitude;
            var normal = new Vector3(p.x, p.y, Mathf.Sqrt(Mathf.Max(0f, 1f - r * r)));
            float light = 0.34f + 0.66f * Mathf.Max(0f, Vector3.Dot(normal, new Vector3(-0.42f, 0.62f, 0.66f)));
            float shine = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(normal, new Vector3(-0.34f, 0.46f, 0.82f))), 26f) * 0.45f;
            return Grey(Mathf.Min(1f, light + shine), Mathf.Clamp01((0.96f - r) * 32f));
        });

        /// <summary>A soft round light or shadow.</summary>
        public static Sprite Glow => glow ? glow : glow = Paint("Glow", 64, p => Grey(1f, Mathf.Pow(Mathf.Clamp01(1f - p.magnitude), 1.9f)));

        private static Sprite BoltHead => bolt ? bolt : bolt = Paint("Bolt", 64, p =>
        {
            float r = p.magnitude;
            float light = 0.62f + 0.3f * Vector2.Dot(p, new Vector2(-0.55f, 0.8f));
            if (r > 0.78f) light = 0.55f + 0.5f * Vector2.Dot(p.normalized, new Vector2(-0.55f, 0.8f));
            if (Mathf.Abs(p.y) < 0.13f && r < 0.74f) light = p.y > 0f ? 0.08f : 0.2f;
            light += (Noise(p.x * 9f, p.y * 9f, 71) - 0.5f) * 0.22f;
            return Grey(Mathf.Clamp01(light), Mathf.Clamp01((0.96f - r) * 32f));
        });

        private static Sprite Edge => edge ? edge : edge = Paint("Edge", 128, p =>
        {
            float border = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), corner = Mathf.Abs(p.x * p.y);
            float ragged = (Noise(p.x * 5f, p.y * 5f, 5) - 0.5f) * 0.18f;
            return Grey(1f, Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01((border + ragged - 0.62f) / 0.4f), 2f) * 0.75f + corner * corner * 0.35f));
        });

        private static Texture2D Lines
        {
            get
            {
                if (lines) return lines;
                lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "Scan lines", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                lines.SetPixels32(new[] { Grey(1f, 1f), Grey(1f, 0.45f), Grey(1f, 0f), Grey(1f, 0.45f) });
                lines.Apply(false, true);
                return lines;
            }
        }

        // Repeats without a seam: the noise wraps around, and scratches run on over the border.
        private static Texture2D Worn
        {
            get
            {
                if (worn) return worn;
                var tone = new float[Tile * Tile];
                for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                {
                    float u = x / (float)Tile, v = y / (float)Tile;
                    float cloud = Noise(u * 4f, v * 4f, 1, 4) * 0.55f + Noise(u * 11f, v * 11f, 2, 11) * 0.3f + Noise(u * 31f, v * 31f, 3, 31) * 0.15f;
                    float grain = Noise(u * 128f, v * 128f, 4, 128);
                    float run = Noise(u * 23f, v * 2f, 6, 23, 2); // water ran down here
                    float value = 0.8f + (cloud - 0.5f) * 0.3f + (grain - 0.5f) * 0.09f - Mathf.Clamp01(run - 0.66f) * 0.5f;
                    float chip = Noise(u * 17f, v * 17f, 9, 17) * 0.65f + Noise(u * 47f, v * 47f, 10, 47) * 0.35f;
                    if (chip > 0.76f) value *= 0.58f; // paint has come off
                    else if (chip > 0.74f) value *= 1.16f; // and its bright rim
                    tone[y * Tile + x] = value;
                }
                var random = new System.Random(4);
                for (int i = 0; i < 46; i++)
                {
                    float x = random.Next(Tile), y = random.Next(Tile), angle = (float)(random.NextDouble() * 0.9 - 0.45) + (random.Next(5) == 0 ? 1.4f : 0f);
                    int length = random.Next(12, 90);
                    float depth = random.Next(3) == 0 ? -0.16f : 0.13f;
                    for (int s = 0; s < length; s++)
                    {
                        int px = ((int)(x + Mathf.Cos(angle) * s) % Tile + Tile) % Tile, py = ((int)(y + Mathf.Sin(angle) * s) % Tile + Tile) % Tile;
                        tone[py * Tile + px] += depth * Mathf.Sin(Mathf.PI * s / length);
                    }
                }
                var pixels = new Color32[Tile * Tile];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Grey(Mathf.Clamp01(tone[i]), 1f);
                worn = new Texture2D(Tile, Tile, TextureFormat.RGBA32, true) { name = "Worn metal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
                worn.SetPixels32(pixels);
                worn.Apply(true, true);
                return worn;
            }
        }

        private static Color32 Grey(float value, float alpha)
        {
            byte g = (byte)(255f * value);
            return new Color32(g, g, g, (byte)(255f * alpha));
        }

        private static Sprite Paint(string name, int size, Func<Vector2, Color32> pixel)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = pixel(new Vector2((x + 0.5f) * 2f / size - 1f, (y + 0.5f) * 2f / size - 1f));
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static float Noise(float x, float y, int seed, int wrapX = 4096, int wrapY = 0)
        {
            if (wrapY == 0) wrapY = wrapX;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float At(int cx, int cy)
            {
                unchecked
                {
                    uint h = (uint)((cx % wrapX + wrapX) % wrapX) * 374761393u + (uint)((cy % wrapY + wrapY) % wrapY) * 668265263u + (uint)seed * 2246822519u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
                }
            }
            return Mathf.Lerp(Mathf.Lerp(At(ix, iy), At(ix + 1, iy), fx), Mathf.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), fx), fy);
        }
    }

    /// <summary>Four slanted sides of a frame. Light falls from above on the left.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class Bevel : MaskableGraphic
    {
        private float width = 6f;
        private bool raised = true;

        public void Shape(float thickness, bool standsOut)
        {
            width = thickness;
            raised = standsOut;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect o = rectTransform.rect;
            var i = new Rect(o.x + width, o.y + width, o.width - 2f * width, o.height - 2f * width);
            Vector2[] outer = { new(o.xMin, o.yMin), new(o.xMin, o.yMax), new(o.xMax, o.yMax), new(o.xMax, o.yMin) };
            Vector2[] inner = { new(i.xMin, i.yMin), new(i.xMin, i.yMax), new(i.xMax, i.yMax), new(i.xMax, i.yMin) };
            float[] light = { 1.25f, 1.6f, 0.62f, 0.42f }; // left, top, right, below
            for (int side = 0; side < 4; side++)
            {
                int next = (side + 1) % 4;
                Color near = color * (raised ? light[side] : light[(side + 2) % 4]), far = near * 0.78f;
                near.a = far.a = color.a;
                int first = mesh.currentVertCount;
                mesh.AddVert(outer[side], near, Vector2.zero);
                mesh.AddVert(outer[next], near, Vector2.zero);
                mesh.AddVert(inner[next], far, Vector2.zero);
                mesh.AddVert(inner[side], far, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first + 2, first + 3, first);
            }
        }
    }
}
