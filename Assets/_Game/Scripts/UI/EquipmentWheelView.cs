using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Draws the equipment wheel over the gameplay HUD: five slices, live amounts, and in the centre the name of the
    /// hovered item and what releasing the key will do. All rules live in <see cref="EquipmentSelector"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EquipmentWheelView : MonoBehaviour
    {
        public const float OuterRadius = 292f, InnerRadius = 150f;
        private const float Gap = 1.6f;

        private sealed class Slice
        {
            public RingSlice Back, Rim;
            public RectTransform Content;
            public Image Icon;
            public Text Amount;
            public float Lift;
        }

        private readonly Slice[] slices = new Slice[EquipmentSelector.SliceCount];
        private EquipmentSelector selector;
        private Inventory inventory;
        private GameObject root;
        private CanvasGroup group;
        private RectTransform wheel, pointer;
        private Text title, amount, usage;
        private float shown;

        public bool Visible => root && root.activeSelf;
        public string TitleText => title ? title.text : "";
        public string UsageText => usage ? usage.text : "";
        public RectTransform Wheel => wheel;
        public string AmountOf(EquipmentSlice slice) => slices[(int)slice].Amount.text;

        public static EquipmentWheelView Create(Transform hud, GameObject player)
        {
            var host = UiTheme.Rect("EquipmentWheel", hud);
            UiTheme.Stretch(host);
            var view = host.gameObject.AddComponent<EquipmentWheelView>();
            view.inventory = player.GetComponent<Inventory>();
            view.selector = player.GetComponent<EquipmentSelector>();
            view.Build();
            return view;
        }

        private void Build()
        {
            RectTransform layer = UiTheme.Rect("Layer", transform);
            UiTheme.Stretch(layer);
            root = layer.gameObject;
            // Above the item marker and the objective panel of the session HUD, below its pause and end screens,
            // which hide this HUD anyway.
            var canvas = root.AddComponent<Canvas>();
            group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            UiTheme.Fill("Dim", layer, new Color(0.01f, 0.014f, 0.02f, 0.5f));

            var centre = new Vector2(0.5f, 0.5f);
            wheel = UiTheme.Rect("Wheel", layer);
            UiTheme.Place(wheel, centre, centre, Vector2.zero, Vector2.one * (OuterRadius * 2f));
            Ring("Hub", wheel, new Color(0.02f, 0.026f, 0.036f, 0.93f)).Shape(0f, InnerRadius - 10f, 0f, 360f);
            Ring("HubEdge", wheel, new Color(1f, 1f, 1f, 0.14f)).Shape(InnerRadius - 10f, InnerRadius - 8.5f, 0f, 360f);
            for (int i = 0; i < slices.Length; i++)
                slices[i] = BuildSlice((EquipmentSlice)i);

            title = UiTheme.Label("Title", wheel, "", 27, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(title.rectTransform, centre, centre, new Vector2(0f, 42f), new Vector2(230f, 34f));
            amount = UiTheme.Label("Amount", wheel, "", 23, TextAnchor.MiddleCenter, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(amount.rectTransform, centre, centre, new Vector2(0f, 12f), new Vector2(230f, 28f));
            usage = UiTheme.Label("Usage", wheel, "", 18, TextAnchor.UpperCenter, UiTheme.Muted);
            UiTheme.Place(usage.rectTransform, centre, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(214f, 72f));

            pointer = UiTheme.Rect("Pointer", wheel);
            pointer.sizeDelta = Vector2.one * 12f;
            Image dot = pointer.gameObject.AddComponent<Image>();
            dot.sprite = EquipmentIcons.Disc;
            dot.color = UiTheme.Accent;
            dot.raycastTarget = false;

            // Unity ignores overrideSorting on a canvas that is switched off.
            canvas.overrideSorting = true;
            canvas.sortingOrder = 210;
            root.SetActive(false);
        }

        private static RingSlice Ring(string name, Transform parent, Color color)
        {
            var slice = UiTheme.Rect(name, parent).gameObject.AddComponent<RingSlice>();
            slice.color = color;
            slice.raycastTarget = false;
            return slice;
        }

        private Slice BuildSlice(EquipmentSlice kind)
        {
            float middle = (int)kind * EquipmentSelector.SlicePitch, half = EquipmentSelector.SlicePitch * 0.5f - Gap;
            var slice = new Slice { Back = Ring(kind.ToString(), wheel, Color.black), Rim = Ring(kind + "Rim", wheel, UiTheme.Accent) };
            slice.Back.Shape(InnerRadius, OuterRadius, middle - half, middle + half);
            slice.Rim.Shape(OuterRadius + 5f, OuterRadius + 10f, middle - half, middle + half);
            var centre = new Vector2(0.5f, 0.5f);
            float angle = middle * Mathf.Deg2Rad;
            slice.Content = UiTheme.Rect("Content", slice.Back.transform);
            UiTheme.Place(slice.Content, centre, centre,
                new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * ((InnerRadius + OuterRadius) * 0.5f), new Vector2(140f, 120f));
            Sprite icon = kind switch
            {
                EquipmentSlice.Pistol => EquipmentIcons.Pistol,
                EquipmentSlice.Axe => EquipmentIcons.Axe,
                EquipmentSlice.Bottle => EquipmentIcons.Bottle,
                EquipmentSlice.Medkit => EquipmentIcons.Medkit,
                _ => EquipmentIcons.Hand
            };
            slice.Icon = HudFactory.CreateImage("Icon", slice.Content, centre, centre, new Vector2(0f, 14f), Vector2.one * 68f, Color.white);
            slice.Icon.sprite = icon;
            slice.Amount = UiTheme.Label("Amount", slice.Content, "", 21, TextAnchor.MiddleCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(slice.Amount.rectTransform, centre, centre, new Vector2(0f, -35f), new Vector2(130f, 26f));
            return slice;
        }

        private void LateUpdate()
        {
            bool open = selector && selector.IsOpen;
            shown = Mathf.MoveTowards(shown, open ? 1f : 0f, Time.unscaledDeltaTime / (open ? 0.1f : 0.08f));
            if (root.activeSelf != shown > 0f)
                root.SetActive(shown > 0f);
            if (shown <= 0f)
                return;
            group.alpha = shown;
            wheel.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, Mathf.SmoothStep(0f, 1f, shown));
            // Amounts stay live: a round, kit or bottle can change while the wheel is open.
            for (int i = 0; i < slices.Length; i++)
                Refresh((EquipmentSlice)i, slices[i]);
            if (!open)
                return;
            pointer.anchoredPosition = selector.Pointer * (InnerRadius - 22f);
            Describe(selector.Hovered);
        }

        private void Refresh(EquipmentSlice kind, Slice slice)
        {
            bool available = selector.IsAvailable(kind), hovered = selector.Hovered == kind;
            slice.Lift = Mathf.MoveTowards(slice.Lift, hovered ? 1f : 0f, Time.unscaledDeltaTime / 0.08f);
            Color idle = new(0.035f, 0.043f, 0.057f, 0.9f), active = available
                ? new Color(0.36f, 0.25f, 0.09f, 0.95f) : new Color(0.13f, 0.06f, 0.055f, 0.95f);
            slice.Back.color = Color.Lerp(idle, active, slice.Lift);
            bool current = IsCurrent(kind);
            slice.Rim.enabled = current || hovered;
            slice.Rim.color = hovered && !available ? UiTheme.Danger : current ? UiTheme.Accent : new Color(1f, 1f, 1f, 0.5f);
            slice.Icon.color = !available ? new Color(1f, 1f, 1f, 0.17f) : hovered ? Color.white : UiTheme.Text;
            slice.Icon.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.14f, slice.Lift);
            slice.Amount.text = Amount(kind);
            slice.Amount.color = available ? UiTheme.Text : new Color(0.55f, 0.57f, 0.6f, 0.55f);
        }

        private bool IsCurrent(EquipmentSlice kind) => EquipmentSelector.SliceOf(inventory.Equipped) == kind;

        private string Amount(EquipmentSlice kind) => kind switch
        {
            EquipmentSlice.Pistol => inventory.HasWeapon ? $"{inventory.Loaded} / {inventory.Reserve}" : "—",
            EquipmentSlice.Axe => inventory.HasAxe ? "" : "—",
            EquipmentSlice.Bottle => $"{inventory.Bottles} / {inventory.BottleCapacity}",
            EquipmentSlice.Medkit => $"{inventory.HealthKits} / {inventory.KitCapacity}",
            _ => ""
        };

        public static string NameOf(EquipmentSlice kind) => kind switch
        {
            EquipmentSlice.Pistol => "SIDEARM",
            EquipmentSlice.Axe => "AXE",
            EquipmentSlice.Bottle => "BOTTLE",
            EquipmentSlice.Medkit => "MEDKIT",
            EquipmentSlice.Hands => "EMPTY HANDS",
            _ => ""
        };

        private void Describe(EquipmentSlice hovered)
        {
            if (hovered == EquipmentSlice.None)
            {
                title.text = NameOf(EquipmentSelector.SliceOf(inventory.Equipped));
                amount.text = "IN HAND";
                usage.text = "Move the mouse to choose.\nRelease TAB to keep.";
                return;
            }
            title.text = NameOf(hovered);
            bool available = selector.IsAvailable(hovered);
            amount.text = available ? Amount(hovered) : "NOT CARRIED";
            amount.color = available ? UiTheme.Accent : UiTheme.Danger;
            usage.text = !available ? "Release TAB to keep\nwhat you hold." : hovered switch
            {
                EquipmentSlice.Pistol => "Release TAB to draw.\nLMB fire, RMB aim, R reload",
                EquipmentSlice.Axe => "Release TAB to take out.\nLMB swing",
                EquipmentSlice.Bottle => "Release TAB to take out.\nLMB throw, RMB aim",
                EquipmentSlice.Medkit => "Release TAB to take out.\nLMB or H heal",
                _ => "Release TAB to put\neverything away."
            };
        }
    }
}
