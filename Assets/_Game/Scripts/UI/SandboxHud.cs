using System.Collections.Generic;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Gameplay HUD built from code: health with a segmented bar and damage vignette, weapon and ammo, health kits,
    /// bottles and quest items, crosshair with hitmarker, interaction prompt with hold progress, and timed
    /// notifications. Reacts to Health, Inventory and Weapon events; only the prompt and animations are polled.
    /// Hidden on the pause and end screens. (Class name kept from the sandbox HUD so scene references stay valid.)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SandboxHud : MonoBehaviour
    {
        [SerializeField] private Health playerHealth;
        [SerializeField] private Inventory inventory;
        [SerializeField] private Weapon weapon;
        [SerializeField] private Interactor interactor;
        [SerializeField, Min(0.05f)] private float hitmarkerDuration = 0.15f;
        [SerializeField, Min(0.5f)] private float notificationDuration = 2.5f;
        [SerializeField, Min(1)] private int maxNotifications = 5;

        private const int Segments = 10;

        private sealed class Notice
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Born;
        }

        private readonly List<Notice> notices = new();

        private GameSession session;
        private CanvasGroup rootGroup;
        private Image[] healthSegments;
        private Text healthValue;
        private Image damageVignette;
        private Text ammoValue, ammoReserve, weaponLabel;
        private Text kitsValue, bottlesValue, questText;
        private Text promptKey, promptText;
        private RectTransform promptRoot;
        private Image holdFill;
        private RectTransform noticeRoot;
        private Image[] hitmarker;
        private float hitmarkerHideAt;
        private float damageAt = -10f;
        private float lowHealthPhase;
        private InputAction interact;

        private int lastHealth = -1;
        private int lastAmmo = -1;
        private int lastKits = -1;
        private int lastBottles = -1;
        private bool lastHasWeapon;
        private bool initialized;

        public string AmmoDisplay => ammoValue ? ammoValue.text : "";
        public string HealthDisplay => healthValue ? healthValue.text : "";
        public string KitsDisplay => kitsValue ? kitsValue.text : "";
        public string BottlesDisplay => bottlesValue ? bottlesValue.text : "";
        public int HitmarkersShown { get; private set; }
        public int NotificationsShown { get; private set; }
        public bool Visible => rootGroup && rootGroup.alpha > 0.5f;

        private void Awake()
        {
            if (!playerHealth || !inventory || !weapon || !interactor)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                {
                    if (!playerHealth) playerHealth = player.GetComponent<Health>();
                    if (!inventory) inventory = player.GetComponent<Inventory>();
                    if (!weapon) weapon = player.GetComponent<Weapon>();
                    if (!interactor) interactor = player.GetComponent<Interactor>();
                }
            }

            if (!playerHealth || !inventory)
            {
                Debug.LogError("SandboxHud requires the player's Health and Inventory.", this);
                enabled = false;
                return;
            }

            session = FindFirstObjectByType<GameSession>();
            interact = InputSystem.actions?.FindAction("Player/Interact");
            BuildLayout();
            initialized = true;
        }

        private void OnEnable()
        {
            if (!initialized)
                return;
            playerHealth.OnChanged += HandleHealthChanged;
            inventory.OnChanged += HandleInventoryChanged;
            inventory.OnQuestItemAdded += HandleQuestItemAdded;
            if (weapon)
                weapon.OnHit += HandleHit;
            if (session)
                session.StateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            if (!initialized)
                return;
            playerHealth.OnChanged -= HandleHealthChanged;
            inventory.OnChanged -= HandleInventoryChanged;
            inventory.OnQuestItemAdded -= HandleQuestItemAdded;
            if (weapon)
                weapon.OnHit -= HandleHit;
            if (session)
                session.StateChanged -= HandleStateChanged;
        }

        private void Start()
        {
            // Snapshot after every Awake (and the session's carry-over restore) so the starting values are shown.
            lastHealth = playerHealth.Current;
            lastAmmo = inventory.Ammo;
            lastKits = inventory.HealthKits;
            lastBottles = inventory.Bottles;
            lastHasWeapon = inventory.HasWeapon;
            RefreshHealth();
            RefreshCounts();
            SetHitmarkerVisible(false, false);
        }

        private void Update()
        {
            UpdatePrompt();
            if (hitmarkerHideAt > 0f && Time.time >= hitmarkerHideAt)
            {
                hitmarkerHideAt = 0f;
                SetHitmarkerVisible(false, false);
            }
            UpdateVignette();
            UpdateNotices();
        }

        // ---------- Event handlers ----------

        // The pause menu and the end screens take over the screen; the HUD returns with play.
        private void HandleStateChanged(GameState previous, GameState next) =>
            rootGroup.alpha = next == GameState.Playing ? 1f : 0f;

        private void HandleHealthChanged(int current, int maximum)
        {
            int delta = current - lastHealth;
            lastHealth = current;
            if (delta > 0)
                Notify($"+{delta} HEALTH", UiTheme.Safe);
            else if (delta < 0)
                damageAt = Time.time;
            RefreshHealth();
        }

        private void HandleInventoryChanged()
        {
            int ammoDelta = inventory.Ammo - lastAmmo;
            int kitDelta = inventory.HealthKits - lastKits;
            int bottleDelta = inventory.Bottles - lastBottles;
            lastAmmo = inventory.Ammo;
            lastKits = inventory.HealthKits;
            lastBottles = inventory.Bottles;

            if (inventory.HasWeapon && !lastHasWeapon)
                Notify("WEAPON ACQUIRED  ·  LMB to fire", UiTheme.Accent);
            lastHasWeapon = inventory.HasWeapon;
            if (ammoDelta > 0)
                Notify($"+{ammoDelta} AMMO", UiTheme.Text);
            if (kitDelta > 0)
                Notify($"+{kitDelta} HEALTH KIT  ·  H to use", UiTheme.Text);
            else if (kitDelta < 0)
                Notify("HEALTH KIT USED", UiTheme.Safe);
            if (bottleDelta > 0)
                Notify($"+{bottleDelta} BOTTLE  ·  G to throw", UiTheme.Text);
            RefreshCounts();
        }

        private void HandleQuestItemAdded(string id)
        {
            Notify($"{id.ToUpperInvariant()} ACQUIRED", UiTheme.Accent);
            RefreshCounts();
        }

        private void HandleHit(bool lethal)
        {
            HitmarkersShown++;
            SetHitmarkerVisible(true, lethal);
            hitmarkerHideAt = Time.time + hitmarkerDuration * (lethal ? 2f : 1f);
            if (lethal)
                Notify("TARGET DOWN", UiTheme.Danger);
        }

        // ---------- Refresh ----------

        private void RefreshHealth()
        {
            float ratio = playerHealth.Maximum > 0 ? (float)playerHealth.Current / playerHealth.Maximum : 0f;
            Color full = ratio > 0.3f ? UiTheme.Text : UiTheme.Danger;
            for (int i = 0; i < Segments; i++)
            {
                float fill = Mathf.Clamp01(ratio * Segments - i);
                healthSegments[i].color = fill > 0.5f ? full : fill > 0f ? new Color(full.r, full.g, full.b, 0.45f) :
                    new Color(1f, 1f, 1f, 0.1f);
            }
            healthValue.text = playerHealth.Current.ToString();
            healthValue.color = full;
        }

        private void RefreshCounts()
        {
            weaponLabel.text = inventory.HasWeapon ? "SIDEARM" : "UNARMED";
            ammoValue.text = inventory.HasWeapon ? inventory.Ammo.ToString() : "--";
            ammoValue.color = inventory.HasWeapon && inventory.Ammo == 0 ? UiTheme.Danger : UiTheme.Text;
            ammoReserve.text = inventory.HasWeapon ? $"/ {inventory.AmmoCapacity}" : "";
            kitsValue.text = $"{inventory.HealthKits}<color=#8B8F94>/{inventory.KitCapacity}</color>";
            bottlesValue.text = $"{inventory.Bottles}<color=#8B8F94>/{inventory.BottleCapacity}</color>";
            questText.text = inventory.QuestItemCount > 0 ? "ITEMS  " + string.Join("  ·  ", Upper(inventory.QuestItems)) : "";
        }

        private static IEnumerable<string> Upper(IEnumerable<string> items)
        {
            foreach (string item in items)
                yield return item.ToUpperInvariant();
        }

        private void UpdatePrompt()
        {
            IInteractable target = interactor ? interactor.GetTarget() : null;
            bool show = target != null && !string.IsNullOrEmpty(target.Prompt) && (!session || session.IsPlaying);
            if (promptRoot.gameObject.activeSelf != show)
                promptRoot.gameObject.SetActive(show);
            if (!show)
                return;
            promptText.text = target.Prompt;
            float progress = 0f;
            if (interact != null && interact.phase == InputActionPhase.Started)
                progress = interact.GetTimeoutCompletionPercentage();
            HudFactory.SetFill(holdFill, progress);
            promptKey.color = progress > 0f ? UiTheme.Ink : UiTheme.Accent;
            promptKey.transform.parent.GetComponent<Image>().color = progress > 0f ? UiTheme.Accent : new Color(0f, 0f, 0f, 0.55f);
        }

        private void UpdateVignette()
        {
            float hurt = Mathf.Clamp01(1f - (Time.time - damageAt) / 0.6f);
            float ratio = playerHealth.Maximum > 0 ? (float)playerHealth.Current / playerHealth.Maximum : 1f;
            float low = 0f;
            if (ratio <= 0.3f && playerHealth.Current > 0)
            {
                lowHealthPhase += Time.deltaTime * 3f;
                low = 0.25f + 0.15f * Mathf.Sin(lowHealthPhase);
            }
            damageVignette.color = new Color(0.55f, 0.02f, 0.02f, Mathf.Max(hurt * 0.65f, low));
        }

        private void Notify(string message, Color color)
        {
            NotificationsShown++;
            RectTransform row = UiTheme.Rect("Notice", noticeRoot);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            Image back = row.gameObject.AddComponent<Image>();
            back.color = new Color(0f, 0f, 0f, 0.5f);
            back.raycastTarget = false;
            Image bar = UiTheme.Fill("Bar", row, color);
            bar.rectTransform.anchorMin = new Vector2(1f, 0f);
            bar.rectTransform.offsetMin = new Vector2(-4f, 0f);
            Text text = UiTheme.Label("Text", row, message, 22, TextAnchor.MiddleRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Stretch(text.rectTransform, 16f, 18f);
            var notice = new Notice { Rect = row, Group = row.gameObject.AddComponent<CanvasGroup>(), Born = Time.time };
            row.SetAsFirstSibling();
            notices.Add(notice);
            while (notices.Count > maxNotifications)
                Expire(0);
        }

        private void UpdateNotices()
        {
            for (int i = notices.Count - 1; i >= 0; i--)
            {
                float age = Time.time - notices[i].Born;
                notices[i].Group.alpha = Mathf.Clamp01(age / 0.15f) * Mathf.Clamp01((notificationDuration - age) / 0.4f);
                if (age >= notificationDuration)
                    Expire(i);
            }
        }

        private void Expire(int index)
        {
            if (notices[index].Rect)
                Destroy(notices[index].Rect.gameObject);
            notices.RemoveAt(index);
        }

        private void SetHitmarkerVisible(bool visible, bool lethal)
        {
            Color color = lethal ? UiTheme.Danger : Color.white;
            foreach (Image line in hitmarker)
            {
                line.enabled = visible;
                line.color = color;
            }
        }

        // ---------- Layout ----------

        private void BuildLayout()
        {
            UiTheme.SetupCanvas(gameObject, 100);
            Destroy(GetComponent<GraphicRaycaster>());
            rootGroup = gameObject.AddComponent<CanvasGroup>();
            rootGroup.blocksRaycasts = false;
            Transform root = transform;
            Vector2 centre = new(0.5f, 0.5f);

            damageVignette = UiTheme.Fill("DamageVignette", root, Color.clear);
            damageVignette.sprite = VignetteSprite();

            // Crosshair: four short lines with a gap so the centre point stays visible.
            Color crossColor = new(1f, 1f, 1f, 0.85f);
            HudFactory.CreateImage("Cross_Up", root, centre, centre, new Vector2(0f, 10f), new Vector2(2f, 8f), crossColor);
            HudFactory.CreateImage("Cross_Down", root, centre, centre, new Vector2(0f, -10f), new Vector2(2f, 8f), crossColor);
            HudFactory.CreateImage("Cross_Left", root, centre, centre, new Vector2(-10f, 0f), new Vector2(8f, 2f), crossColor);
            HudFactory.CreateImage("Cross_Right", root, centre, centre, new Vector2(10f, 0f), new Vector2(8f, 2f), crossColor);
            HudFactory.CreateImage("Cross_Dot", root, centre, centre, Vector2.zero, new Vector2(2f, 2f), crossColor);

            hitmarker = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float angle = 45f + 90f * i;
                Vector2 dir = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                hitmarker[i] = HudFactory.CreateImage($"Hit_{i}", root, centre, centre, dir * 17f,
                    new Vector2(13f, 3f), Color.white);
                hitmarker[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            // Health, bottom left.
            RectTransform vitals = UiTheme.Rect("Vitals", root);
            UiTheme.Place(vitals, Vector2.zero, Vector2.zero, new Vector2(56f, 52f), new Vector2(420f, 110f));
            Text healthLabel = UiTheme.Label("Label", vitals, "HEALTH", 18, TextAnchor.UpperLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(healthLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(200f, 24f));
            healthValue = UiTheme.Label("Value", vitals, "", 64, TextAnchor.LowerLeft, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(healthValue.rectTransform, Vector2.zero, Vector2.zero, new Vector2(0f, 14f), new Vector2(150f, 74f));
            healthValue.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            healthSegments = new Image[Segments];
            for (int i = 0; i < Segments; i++)
                healthSegments[i] = HudFactory.CreateImage($"Segment_{i}", vitals, Vector2.zero, Vector2.zero,
                    new Vector2(150f + i * 25f, 26f), new Vector2(21f, 12f), Color.white);

            // Weapon and inventory, bottom right.
            RectTransform gear = UiTheme.Rect("Gear", root);
            UiTheme.Place(gear, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-56f, 52f), new Vector2(520f, 170f));
            weaponLabel = UiTheme.Label("Weapon", gear, "", 18, TextAnchor.UpperRight, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(weaponLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -60f), new Vector2(300f, 24f));
            ammoValue = UiTheme.Label("Ammo", gear, "", 64, TextAnchor.LowerRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(ammoValue.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-84f, 46f), new Vector2(200f, 74f));
            ammoValue.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            ammoReserve = UiTheme.Label("Reserve", gear, "", 24, TextAnchor.LowerLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(ammoReserve.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(-80f, 56f), new Vector2(80f, 30f));
            kitsValue = Counter(gear, "Kits", "KITS  [H]", new Vector2(-190f, 0f));
            bottlesValue = Counter(gear, "Bottles", "BOTTLES  [G]", new Vector2(0f, 0f));
            questText = UiTheme.Label("Quest", gear, "", 20, TextAnchor.UpperRight, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(questText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -26f), new Vector2(500f, 26f));

            // Interaction prompt below the crosshair.
            promptRoot = UiTheme.Rect("Prompt", root);
            UiTheme.Place(promptRoot, centre, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(640f, 70f));
            Image keyBack = UiTheme.Rect("Key", promptRoot).gameObject.AddComponent<Image>();
            keyBack.raycastTarget = false;
            UiTheme.Place(keyBack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(40f, 40f));
            promptKey = UiTheme.Label("Glyph", keyBack.transform, "E", 24, TextAnchor.MiddleCenter, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Stretch(promptKey.rectTransform);
            promptText = UiTheme.Label("Text", promptRoot, "", 24, TextAnchor.UpperCenter, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(promptText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(640f, 30f));
            promptText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            HudFactory.CreateBar("Hold", keyBack.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                new Vector2(40f, 3f), new Color(1f, 1f, 1f, 0.15f), UiTheme.Accent, out holdFill);
            promptRoot.gameObject.SetActive(false);

            // Notifications, right side, newest on top.
            noticeRoot = UiTheme.Column("Notifications", root, 6f);
            UiTheme.Place(noticeRoot, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(-56f, 140f), new Vector2(460f, 300f));
            noticeRoot.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperRight;
        }

        private static Text Counter(Transform parent, string name, string label, Vector2 offset)
        {
            RectTransform box = UiTheme.Rect(name, parent);
            UiTheme.Place(box, new Vector2(1f, 0f), new Vector2(1f, 0f), offset, new Vector2(170f, 40f));
            Image back = box.gameObject.AddComponent<Image>();
            back.color = new Color(0f, 0f, 0f, 0.4f);
            back.raycastTarget = false;
            Text caption = UiTheme.Label("Label", box, label, 16, TextAnchor.MiddleLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Stretch(caption.rectTransform, 12f, 60f);
            Text value = UiTheme.Label("Value", box, "", 24, TextAnchor.MiddleRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Stretch(value.rectTransform, 0f, 12f);
            return value;
        }

        private static Sprite vignette;

        // Radial alpha ramp generated once: transparent centre, opaque edges.
        private static Sprite VignetteSprite()
        {
            if (vignette)
                return vignette;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return vignette = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
