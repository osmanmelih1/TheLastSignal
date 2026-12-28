using System;
using UnityEngine;

namespace TheLastSignal.UI
{
    /// <summary>
    /// The project's own equipment pictograms, drawn once from simple distance shapes at runtime. White on transparent,
    /// so an Image tints them. No picture file is shipped and nothing is taken from another game.
    /// </summary>
    public static class EquipmentIcons
    {
        private const int Size = 128;
        private static Sprite pistol, axe, bottle, medkit, hand, round, disc;

        public static Sprite Pistol => pistol ? pistol : pistol = Draw("Icon_Pistol", PistolShape);
        public static Sprite Axe => axe ? axe : axe = Draw("Icon_Axe", AxeShape);
        public static Sprite Bottle => bottle ? bottle : bottle = Draw("Icon_Bottle", BottleShape);
        public static Sprite Medkit => medkit ? medkit : medkit = Draw("Icon_Medkit", MedkitShape);
        public static Sprite Hand => hand ? hand : hand = Draw("Icon_Hand", HandShape);
        public static Sprite Round => round ? round : round = Draw("Icon_Round", RoundShape);
        public static Sprite Disc => disc ? disc : disc = Draw("Icon_Disc", p => p.magnitude - 0.94f);

        // Shapes are signed distances in a square from -1 to 1, y up; negative is inside.
        private static float PistolShape(Vector2 p)
        {
            float slide = Box(p, new Vector2(-0.05f, 0.33f), new Vector2(0.77f, 0.15f), 0.03f);
            float serrations = float.PositiveInfinity;
            for (int i = 0; i < 4; i++)
                serrations = Mathf.Min(serrations, Box(Turn(p - new Vector2(0.4f + i * 0.085f, 0.33f), 12f), Vector2.zero, new Vector2(0.018f, 0.1f), 0f));
            slide = Mathf.Max(slide, -serrations);
            float frame = Box(p, new Vector2(0.02f, 0.11f), new Vector2(0.64f, 0.055f), 0.02f);
            float grip = Box(Turn(p - new Vector2(0.47f, -0.33f), -14f), Vector2.zero, new Vector2(0.17f, 0.44f), 0.06f);
            Vector2 g = p - new Vector2(0.12f, -0.05f);
            float guard = Mathf.Abs(Box(g, Vector2.zero, new Vector2(0.17f, 0.14f), 0.1f)) - 0.035f;
            float trigger = Box(Turn(p - new Vector2(0.16f, -0.02f), 14f), Vector2.zero, new Vector2(0.025f, 0.1f), 0.02f);
            float sights = Mathf.Min(Box(p, new Vector2(-0.72f, 0.51f), new Vector2(0.03f, 0.04f), 0f),
                Box(p, new Vector2(0.63f, 0.51f), new Vector2(0.05f, 0.04f), 0f));
            return Mathf.Min(Mathf.Min(slide, frame), Mathf.Min(Mathf.Min(grip, guard), Mathf.Min(trigger, sights)));
        }

        private static readonly Vector2[] AxeHead =
        {
            new(-0.05f, 0.72f), new(-0.22f, 0.74f), new(-0.4f, 0.83f), new(-0.5f, 0.92f), new(-0.585f, 0.72f),
            new(-0.61f, 0.5f), new(-0.585f, 0.26f), new(-0.5f, 0.02f), new(-0.4f, 0.16f), new(-0.24f, 0.31f), new(-0.05f, 0.36f)
        };

        private static float AxeShape(Vector2 p)
        {
            p = Turn(p * 1.1f + new Vector2(-0.07f, 0.02f), 34f);
            float handle = Mathf.Min(Capsule(p, new Vector2(0.05f, -0.86f), new Vector2(0f, -0.3f), 0.072f),
                Capsule(p, new Vector2(0f, -0.3f), new Vector2(0f, 0.84f), 0.062f));
            float head = Polygon(p, AxeHead) - 0.02f;
            float poll = Box(p, new Vector2(0.15f, 0.56f), new Vector2(0.1f, 0.13f), 0.02f);
            float bevel = Mathf.Abs(Vector2.Distance(p, new Vector2(0.25f, 0.48f)) - 0.74f) - 0.014f;
            return Mathf.Min(handle, Mathf.Min(Mathf.Max(head, -bevel), poll));
        }

        private static readonly Vector2[] Shoulder = { new(-0.31f, 0.02f), new(-0.11f, 0.38f), new(0.11f, 0.38f), new(0.31f, 0.02f) };

        private static float BottleShape(Vector2 p)
        {
            p = Turn(p, -16f);
            float body = Box(p, new Vector2(0f, -0.42f), new Vector2(0.31f, 0.47f), 0.07f);
            float neck = Box(p, new Vector2(0f, 0.55f), new Vector2(0.105f, 0.24f), 0.02f);
            float lip = Box(p, new Vector2(0f, 0.83f), new Vector2(0.145f, 0.05f), 0.02f);
            float glass = Mathf.Min(Mathf.Min(body, neck), Mathf.Min(lip, Polygon(p, Shoulder)));
            float label = Mathf.Abs(Box(p, new Vector2(0f, -0.4f), new Vector2(0.4f, 0.2f), 0f)) - 0.022f;
            return Mathf.Max(glass, -label);
        }

        private static float MedkitShape(Vector2 p)
        {
            float box = Box(p, new Vector2(0f, -0.14f), new Vector2(0.8f, 0.55f), 0.11f);
            float handle = Mathf.Abs(Box(p, new Vector2(0f, 0.46f), new Vector2(0.27f, 0.2f), 0.07f)) - 0.045f;
            handle = Mathf.Max(handle, 0.4f - p.y);
            float cross = Mathf.Min(Box(p, new Vector2(0f, -0.14f), new Vector2(0.3f, 0.1f), 0.01f),
                Box(p, new Vector2(0f, -0.14f), new Vector2(0.1f, 0.3f), 0.01f));
            float straps = Mathf.Min(Box(p, new Vector2(-0.56f, -0.14f), new Vector2(0.018f, 0.7f), 0f),
                Box(p, new Vector2(0.56f, -0.14f), new Vector2(0.018f, 0.7f), 0f));
            return Mathf.Min(Mathf.Max(box, -Mathf.Min(cross, straps)), handle);
        }

        private static float HandShape(Vector2 p)
        {
            float palm = Box(p, new Vector2(0.02f, -0.36f), new Vector2(0.36f, 0.36f), 0.16f);
            float fingers = Capsule(p, new Vector2(-0.24f, -0.2f), new Vector2(-0.33f, 0.46f), 0.088f);
            fingers = Mathf.Min(fingers, Capsule(p, new Vector2(-0.05f, -0.1f), new Vector2(-0.08f, 0.68f), 0.088f));
            fingers = Mathf.Min(fingers, Capsule(p, new Vector2(0.14f, -0.1f), new Vector2(0.17f, 0.6f), 0.088f));
            fingers = Mathf.Min(fingers, Capsule(p, new Vector2(0.3f, -0.2f), new Vector2(0.4f, 0.34f), 0.08f));
            float thumb = Capsule(p, new Vector2(-0.22f, -0.5f), new Vector2(-0.62f, -0.06f), 0.095f);
            return Mathf.Min(palm, Mathf.Min(fingers, thumb));
        }

        private static float RoundShape(Vector2 p)
        {
            float shell = Box(p, new Vector2(0f, -0.32f), new Vector2(0.34f, 0.5f), 0.04f);
            float tip = Mathf.Max(new Vector2(p.x / 0.34f, (p.y - 0.24f) / 0.62f).magnitude * 0.34f - 0.34f, 0.24f - p.y);
            float rim = Box(p, new Vector2(0f, -0.88f), new Vector2(0.4f, 0.06f), 0.02f);
            return Mathf.Min(shell, Mathf.Min(tip, rim));
        }

        internal static Vector2 Turn(Vector2 p, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(c * p.x + s * p.y, -s * p.x + c * p.y);
        }

        internal static float Box(Vector2 p, Vector2 centre, Vector2 half, float corner)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - centre.x), Mathf.Abs(p.y - centre.y)) - half + Vector2.one * corner;
            return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(0f, Mathf.Max(d.x, d.y)) - corner;
        }

        private static float Capsule(Vector2 p, Vector2 a, Vector2 b, float radius)
        {
            Vector2 along = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, along) / along.sqrMagnitude);
            return (p - a - along * t).magnitude - radius;
        }

        internal static float Polygon(Vector2 p, Vector2[] corners)
        {
            float distance = float.PositiveInfinity;
            bool inside = false;
            for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i++)
            {
                Vector2 a = corners[i], b = corners[j];
                distance = Mathf.Min(distance, Capsule(p, a, b, 0f));
                if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside ? -distance : distance;
        }

        internal static Sprite Draw(string name, Func<Vector2, float> shape)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[Size * Size];
            const float pixel = 2f / Size;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float d = shape(new Vector2((x + 0.5f) * pixel - 1f, (y + 0.5f) * pixel - 1f));
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(0.5f - d / pixel)));
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
