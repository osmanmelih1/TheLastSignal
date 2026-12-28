using System;
using TheLastSignal.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Shared look of the menus and HUD: colours, fonts and code-built uGUI widgets. Fonts come from the operating
    /// system (Bahnschrift, then Segoe UI) and fall back to Unity's built-in font, so no font file is shipped.
    /// All canvases scale with a 1920x1080 reference, matched halfway between width and height.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color Ink = new(0.027f, 0.035f, 0.047f, 1f);
        public static readonly Color Panel = new(0.03f, 0.037f, 0.05f, 0.94f);
        public static readonly Color Text = new(0.9f, 0.886f, 0.855f, 1f);
        public static readonly Color Muted = new(0.55f, 0.57f, 0.6f, 1f);
        /// <summary>A menu row that is not selected: quiet, but readable over a picture.</summary>
        public static readonly Color Idle = new(0.72f, 0.73f, 0.74f, 1f);
        public static readonly Color Accent = new(0.91f, 0.64f, 0.24f, 1f);
        public static readonly Color Danger = new(0.78f, 0.2f, 0.17f, 1f);
        public static readonly Color Safe = new(0.36f, 0.78f, 0.62f, 1f);
        public static readonly Vector2 Reference = new(1920f, 1080f);

        private static Font font;

        public static Font Font
        {
            get
            {
                if (font)
                    return font;
                try
                {
                    font = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI", "Arial" }, 32);
                }
                catch (Exception)
                {
                    font = null;
                }
                return font ? font : font = HudFactory.DefaultFont;
            }
        }

        /// <summary>Adds an overlay canvas with the shared scaler and a raycaster.</summary>
        public static Canvas SetupCanvas(GameObject host, int sortingOrder)
        {
            var canvas = host.GetComponent<Canvas>() ? host.GetComponent<Canvas>() : host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = host.GetComponent<CanvasScaler>() ? host.GetComponent<CanvasScaler>() : host.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Reference;
            scaler.matchWidthOrHeight = 0.5f;
            if (!host.GetComponent<GraphicRaycaster>())
                host.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        /// <summary>Creates an EventSystem with the Input System UI module when the scene has none.</summary>
        public static EventSystem EnsureEventSystem()
        {
            EventSystem existing = EventSystem.current ? EventSystem.current : UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (existing)
                return existing;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            return go.GetComponent<EventSystem>();
        }

        public static RectTransform Stretch(RectTransform rect, float left = 0f, float right = 0f, float bottom = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        public static RectTransform Rect(string name, Transform parent) =>
            HudFactory.CreateRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        public static Image Fill(string name, Transform parent, Color color)
        {
            Image image = Rect(name, parent).gameObject.AddComponent<Image>();
            Stretch(image.rectTransform);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(string name, Transform parent, string value, int size, TextAnchor alignment,
            Color color, FontStyle style = FontStyle.Normal)
        {
            Text text = Rect(name, parent).gameObject.AddComponent<Text>();
            text.font = Font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            return text;
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        /// <summary>
        /// Capitals that stand apart, for the title of the game. uGUI text has no letter spacing, so every letter is its own
        /// label. The same title closes the last cinematic.
        /// </summary>
        public static RectTransform Spaced(string name, Transform parent, string value, int size, float spacing, TextAnchor alignment,
            Color color, FontStyle style = FontStyle.Normal, bool shadow = true)
        {
            RectTransform row = Rect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = alignment;
            layout.spacing = size * spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            foreach (char letter in value)
            {
                bool gap = letter == ' ';
                Text text = Label(gap ? "Gap" : letter.ToString(), row, gap ? "" : letter.ToString(), size, TextAnchor.MiddleCenter, color, style);
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (gap) text.gameObject.AddComponent<LayoutElement>().preferredWidth = size * 0.2f;
                else if (shadow) text.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            }
            return row;
        }

        /// <summary>The dark plate, heading and accent rule every page of a menu starts with.</summary>
        public static void PanelFrame(Transform page, string heading)
        {
            Image plate = page.gameObject.AddComponent<Image>();
            plate.color = Panel;
            Text title = Label("Title", page, heading, 40, TextAnchor.UpperLeft, Text, FontStyle.Bold);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -32f), new Vector2(600f, 50f));
            Image rule = Fill("Rule", page, Accent);
            Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -90f), new Vector2(64f, 3f));
        }

        /// <summary>Lets a page come in softly each time it is opened. It answers to keys from its first frame.</summary>
        public static void FadeOnOpen(RectTransform page)
        {
            if (!page.GetComponent<PageFade>()) page.gameObject.AddComponent<PageFade>();
        }

        /// <summary>Vertical stack whose children keep their preferred height.</summary>
        public static RectTransform Column(string name, Transform parent, float spacing)
        {
            RectTransform rect = Rect(name, parent);
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        /// <summary>Text button with a selection bar. Mouse hover selects it, so mouse and keyboard share one focus.</summary>
        public static Button Button(string name, Transform parent, string label, Action onClick, int fontSize = 34,
            float height = 64f)
        {
            RectTransform rect = Rect(name, parent);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            Image background = rect.gameObject.AddComponent<Image>();
            background.color = Color.white;
            background.sprite = HorizontalFade;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            Text text = Label("Label", rect, label, fontSize, TextAnchor.MiddleLeft, Text);
            Stretch(text.rectTransform, 34f);
            Image bar = Fill("Bar", rect, Accent);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.sizeDelta = new Vector2(5f, 0f);
            bar.rectTransform.offsetMin = new Vector2(0f, 10f);
            bar.rectTransform.offsetMax = new Vector2(5f, -10f);
            var visual = rect.gameObject.AddComponent<MenuItemVisual>();
            visual.Bind(background, text, bar);
            if (onClick != null)
                button.onClick.AddListener(() =>
                {
                    UiSounds.Submit();
                    onClick();
                });
            return button;
        }

        /// <summary>Labelled slider with a value readout; left and right arrows change it by 10 percent (uGUI default).</summary>
        public static Slider Slider(string name, Transform parent, string label, float min, float max, float value,
            Func<float, string> format, Action<float> onChanged)
        {
            RectTransform rect = Rect(name, parent);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;
            Image background = rect.gameObject.AddComponent<Image>();
            background.color = Color.white;
            background.sprite = HorizontalFade;
            Text caption = Label("Label", rect, label, 28, TextAnchor.MiddleLeft, Text);
            Stretch(caption.rectTransform, 34f, 520f);
            Text readout = Label("Value", rect, "", 28, TextAnchor.MiddleRight, Accent);
            Stretch(readout.rectTransform, 0f, 24f);
            readout.rectTransform.anchorMin = new Vector2(1f, 0f);
            readout.rectTransform.offsetMin = new Vector2(-110f, 0f);

            RectTransform track = Rect("Track", rect);
            track.anchorMin = new Vector2(1f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.pivot = new Vector2(1f, 0.5f);
            track.anchoredPosition = new Vector2(-150f, 0f);
            track.sizeDelta = new Vector2(340f, 6f);
            track.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);
            RectTransform fillArea = Rect("FillArea", track);
            Stretch(fillArea);
            Image fill = Fill("Fill", fillArea, Accent);
            RectTransform handleArea = Rect("HandleArea", track);
            Stretch(handleArea);
            Image handle = Rect("Handle", handleArea).gameObject.AddComponent<Image>();
            handle.color = Text;
            handle.rectTransform.sizeDelta = new Vector2(14f, 26f);

            var slider = rect.gameObject.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.targetGraphic = handle;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            readout.text = format(value);
            slider.onValueChanged.AddListener(v =>
            {
                readout.text = format(v);
                onChanged?.Invoke(v);
            });
            var visual = rect.gameObject.AddComponent<MenuItemVisual>();
            visual.Bind(background, caption, null);
            return slider;
        }

        private static Sprite horizontalFade, verticalFade;
        private static Sprite HorizontalFade => horizontalFade ? horizontalFade : horizontalFade = FadeSprite(true);

        /// <summary>Full-rect image whose alpha fades from opaque at one edge to clear at the other.</summary>
        public static Image Gradient(string name, Transform parent, Color color, bool horizontal)
        {
            Image image = Fill(name, parent, color);
            image.sprite = horizontal ? horizontalFade ? horizontalFade : horizontalFade = FadeSprite(true)
                : verticalFade ? verticalFade : verticalFade = FadeSprite(false);
            return image;
        }

        // Smooth alpha ramp texture: 1 at x (or y) = 0, 0 at the far edge.
        private static Sprite FadeSprite(bool horizontal)
        {
            const int size = 256;
            var texture = new Texture2D(horizontal ? size : 4, horizontal ? 4 : size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * 4];
            for (int i = 0; i < size; i++)
            {
                float t = i / (size - 1f);
                byte alpha = (byte)(255f * (1f - t * t * (3f - 2f * t)));
                for (int j = 0; j < 4; j++)
                    pixels[horizontal ? j * size + i : i * 4 + j] = new Color32(255, 255, 255, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Sets explicit up/down navigation through the given items, wrapping at the ends.</summary>
        public static void LinkVertical(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = items[(i - 1 + items.Length) % items.Length],
                    selectOnDown = items[(i + 1) % items.Length]
                };
                items[i].navigation = nav;
            }
        }

        public static void Select(Selectable item)
        {
            EventSystem system = EnsureEventSystem();
            if (!item || !system)
                return;
            system.SetSelectedGameObject(null);
            system.SetSelectedGameObject(item.gameObject);
        }
    }

    /// <summary>A page of a menu fades in within a fifth of a second, on the real clock, so it also works while paused.</summary>
    [DisallowMultipleComponent]
    public sealed class PageFade : MonoBehaviour
    {
        private const float Seconds = 0.2f;
        private CanvasGroup group;
        private float opened;

        private void OnEnable()
        {
            if (!group && !TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
            opened = Time.unscaledTime;
            group.alpha = 0f;
        }

        private void Update()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - opened) / Seconds);
            group.alpha = t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// Highlight for a menu row: background tint, accent bar and text colour follow the selection. A row that cannot be used
    /// is dimmed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuItemVisual : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        private Image background;
        private Text label;
        private Image bar;
        private bool selected;
        private float glow, indent;
        private int shownAt = -1;
        private Selectable item;

        private const float GlowSeconds = 0.12f, Indent = 8f;

        public bool IsSelected => selected;

        public void Bind(Image backgroundImage, Text labelText, Image barImage)
        {
            background = backgroundImage;
            label = labelText;
            bar = barImage;
            item = GetComponent<Selectable>();
            indent = labelText.rectTransform.offsetMin.x;
            glow = 0f;
            Refresh();
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!selected && Time.frameCount != shownAt) // a page that opens chooses its first row without a sound
                UiSounds.Move();
            selected = true;
            Refresh();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            // Only a moving mouse takes focus: a page opening under a resting cursor must keep the keyboard selection.
            if (eventData.delta.sqrMagnitude < 0.01f)
                return;
            if (EventSystem.current && GetComponent<Selectable>() is { interactable: true })
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        private void OnEnable()
        {
            shownAt = Time.frameCount;
            glow = selected ? 1f : 0f;
            Refresh();
        }

        // A row that vanishes with its page is never told that it lost the selection, and would come back lit beside the new one.
        private void OnDisable() => selected = false;

        private void Update()
        {
            float wanted = selected ? 1f : 0f;
            if (glow == wanted && !item) return;
            glow = Mathf.MoveTowards(glow, wanted, Time.unscaledDeltaTime / GlowSeconds);
            Refresh();
        }

        private void Refresh()
        {
            if (background)
                background.color = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.16f * glow);
            if (label)
            {
                Color color = Color.Lerp(UiTheme.Idle, Color.white, glow);
                if (item && !item.IsInteractable()) color.a = 0.35f;
                label.color = color;
                label.rectTransform.offsetMin = new Vector2(indent + Indent * glow, label.rectTransform.offsetMin.y);
            }
            if (bar)
            {
                bar.enabled = glow > 0f;
                bar.color = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, glow);
            }
        }
    }
}
