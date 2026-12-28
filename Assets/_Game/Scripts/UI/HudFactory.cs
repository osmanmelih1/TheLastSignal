using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>Small helpers that build placeholder uGUI elements from code for test HUDs.</summary>
    public static class HudFactory
    {
        private static Font font;

        public static Font DefaultFont => font ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform CreateRect(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static Image CreateImage(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, Color color)
        {
            Image image = CreateRect(name, parent, anchor, pivot, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text CreateText(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
        {
            Text text = CreateRect(name, parent, anchor, pivot, position, size).gameObject.AddComponent<Text>();
            text.font = DefaultFont;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        /// <summary>Creates a background and a left-anchored fill image. Set the fill with <see cref="SetFill"/>.</summary>
        public static RectTransform CreateBar(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, Color background, Color fill, out Image fillImage)
        {
            Image back = CreateImage(name, parent, anchor, pivot, position, size, background);
            fillImage = CreateImage("Fill", back.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, fill);
            var fillRect = fillImage.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            return back.rectTransform;
        }

        public static void SetFill(Image fillImage, float normalized)
        {
            if (fillImage)
                fillImage.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(normalized), 1f);
        }
    }
}
