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
    /// Gameplay HUD built from code: a thin health line in the upper right with damage vignette, weapon and ammo, health
    /// kits, bottles and quest items, crosshair with hitmarker, interaction prompt with hold progress, and timed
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

        // The health line steps back while the player is unhurt and nothing has happened to their health for a while.
        private const float LowHealth = 0.3f, CalmAlpha = 0.8f, CalmAfter = 5f;

        private sealed class Notice
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Born;
        }

        private readonly List<Notice> notices = new();

        private GameSession session;
        private CanvasGroup rootGroup;
        private RectTransform vitalsRoot, breathRoot;
        private CanvasGroup vitalsGroup, breathGroup;
        private Image breathFill, breathMark;
        private PlayerStamina stamina;
        private float breathUsedAt = float.NegativeInfinity, breathBefore = 1f;
        private Image healthFill, healthLoss;
        private Image[] healthCross;
        private Text healthValue;
        private float healthShown = 1f, healthChangedAt = -10f;
        private Image damageVignette;
        private Text ammoValue, ammoReserve, weaponLabel;
        private Text kitsValue, bottlesValue, questText;
        private Image weaponIcon;
        private Image[] rounds = System.Array.Empty<Image>();
        private Chip pistolChip, axeChip, kitChip, bottleChip;
        private EquipmentSelector selector;
        private RectTransform gearRoot;

        /// <summary>One box in the equipment strip: key, icon and an optional amount.</summary>
        private sealed class Chip
        {
            public Image Back, Icon, Mark;
            public Text Key, Value;
        }
        private Text promptKey, promptText;
        private RectTransform promptRoot;
        private Image holdFill;
        private RectTransform noticeRoot;
        private PlayerCamera playerCamera;
        private AxeMelee axe;
        // Unity restores private fields on script reload but skips readonly arrays.
        private Image[] crosshair = new Image[4];
        private RectTransform reloadBar;
        private Image reloadFill;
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
        private bool lastHasAxe;
        private bool initialized;

        public string AmmoDisplay => ammoValue ? ammoValue.text : "";
        public string ReserveDisplay => ammoReserve ? ammoReserve.text : "";
        public string HealthDisplay => healthValue ? healthValue.text : "";
        public string KitsDisplay => kitsValue ? kitsValue.text : "";
        public string BottlesDisplay => bottlesValue ? bottlesValue.text : "";
        public int HitmarkersShown { get; private set; }
        public int NotificationsShown { get; private set; }
        public string ItemsDisplay => questText ? questText.text : "";
        /// <summary>The newest notice, for checks of what the player reads.</summary>
        public string LastNotice { get; private set; } = "";
        public string WeaponDisplay => weaponLabel ? weaponLabel.text : "";
        public EquipmentWheelView Wheel { get; private set; }
        public RectTransform Gear => gearRoot;
        public RectTransform Vitals => vitalsRoot;
        /// <summary>The thin line of breath below the health. Not in the picture while it is full.</summary>
        public RectTransform Breath => breathRoot;
        public float BreathShown => breathGroup ? breathGroup.alpha : 0f;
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

            playerCamera = inventory.GetComponent<PlayerCamera>();
            axe = inventory.GetComponent<AxeMelee>();
            // PlayerActions adds the selector in its Awake, which runs before every HUD.
            selector = inventory.GetComponent<EquipmentSelector>();
            session = FindFirstObjectByType<GameSession>();
            interact = InputSystem.actions?.FindAction("Player/Interact");
            BuildLayout();
            if (selector) Wheel = EquipmentWheelView.Create(transform, inventory.gameObject);
            initialized = true;
        }

        private void OnEnable()
        {
            if (!initialized)
                return;
            playerHealth.OnChanged += HandleHealthChanged;
            inventory.OnChanged += HandleInventoryChanged;
            inventory.OnQuestItemAdded += HandleQuestItemAdded;
            inventory.OnKitRefused += HandleKitRefused;
            if (axe) axe.Impact += HandleMeleeImpact;
            if (selector) selector.Closed += HandleWheelClosed;
            if (weapon)
            {
                weapon.OnHit += HandleHit;
                weapon.ReloadChanged += HandleReload;
            }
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
            inventory.OnKitRefused -= HandleKitRefused;
            if (axe) axe.Impact -= HandleMeleeImpact;
            if (selector) selector.Closed -= HandleWheelClosed;
            if (weapon)
            {
                weapon.OnHit -= HandleHit;
                weapon.ReloadChanged -= HandleReload;
            }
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
            lastHasAxe = inventory.HasAxe;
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
            UpdateVitals();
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
            healthChangedAt = Time.time;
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
                Notify("PISTOL   ·   RMB  AIM   ·   LMB  FIRE   ·   R  RELOAD", UiTheme.Accent);
            lastHasWeapon = inventory.HasWeapon;
            if (inventory.HasAxe && !lastHasAxe)
                Notify("AXE   ·   1  DRAW   ·   LMB  SWING", UiTheme.Accent);
            lastHasAxe = inventory.HasAxe;
            if (ammoDelta > 0)
                Notify(inventory.HasWeapon ? $"+{ammoDelta} PISTOL ROUNDS" : $"+{ammoDelta} PISTOL ROUNDS  ·  pistol still missing", UiTheme.Text);
            if (kitDelta > 0)
                Notify($"+{kitDelta} HEALTH KIT  ·  H to use", UiTheme.Text);
            else if (kitDelta < 0)
                Notify("HEALTH KIT USED", UiTheme.Safe);
            if (bottleDelta > 0)
                Notify($"+{bottleDelta} BOTTLE  ·  G to throw", UiTheme.Text);
            RefreshCounts();
        }

        // Taking an item out does not use it. Say what does.
        private void HandleWheelClosed(EquipmentSlice chosen)
        {
            if (chosen == EquipmentSlice.Medkit) Notify("MEDKIT   ·   LMB  TO USE", UiTheme.Safe);
            else if (chosen == EquipmentSlice.Bottle) Notify("BOTTLE   ·   RMB  AIM   ·   LMB  THROW", UiTheme.Safe);
        }

        private void HandleKitRefused() => Notify("HEALTH IS FULL", UiTheme.Text);

        private void HandleQuestItemAdded(string id)
        {
            Notify(QuestNames.Announce(id), UiTheme.Accent);
            RefreshCounts();
        }

        private void HandleReload(bool active) => RefreshCounts();

        private void LateUpdate()
        {
            bool reloading = weapon && weapon.IsReloading;
            if (reloadBar.gameObject.activeSelf != reloading)
                reloadBar.gameObject.SetActive(reloading);
            if (reloading) HudFactory.SetFill(reloadFill, weapon.ReloadProgress);

            float gap = playerCamera ? Mathf.Lerp(12f, 7f, playerCamera.AimWeight) + playerCamera.Recoil * 5f : 12f;
            for (int i = 0; i < crosshair.Length; i++)
            {
                crosshair[i].enabled = inventory.PistolEquipped && !reloading && !(playerCamera && playerCamera.FreeLooking);
                crosshair[i].rectTransform.anchoredPosition = (i switch
                {
                    0 => Vector2.up, 1 => Vector2.down, 2 => Vector2.left, _ => Vector2.right
                }) * gap;
            }
        }

        private void HandleMeleeImpact(RaycastHit hit, bool lethal) => HandleHit(lethal);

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
            Color color = HealthRatio > LowHealth ? UiTheme.Text : LowColor;
            HudFactory.SetFill(healthFill, HealthRatio);
            healthFill.color = healthValue.color = color;
            foreach (Image line in healthCross) line.color = color;
            healthValue.text = playerHealth.Current.ToString();
        }

        private static readonly Color LowColor = new(0.93f, 0.27f, 0.22f, 1f);
        private float HealthRatio => playerHealth.Maximum > 0 ? (float)playerHealth.Current / playerHealth.Maximum : 0f;

        // What was just lost stays visible for a moment and then drains. Low health beats like the red edge of the screen.
        private void UpdateVitals()
        {
            float ratio = HealthRatio, since = Time.time - healthChangedAt;
            if (ratio >= healthShown) healthShown = ratio;
            else if (since > 0.35f) healthShown = Mathf.MoveTowards(healthShown, ratio, Time.deltaTime * 0.6f);
            HudFactory.SetFill(healthLoss, healthShown);
            float alpha = ratio >= 1f && since > CalmAfter ? CalmAlpha : 1f;
            if (ratio <= LowHealth && playerHealth.Current > 0) alpha = 0.8f + 0.2f * Mathf.Sin(lowHealthPhase);
            vitalsGroup.alpha = Mathf.MoveTowards(vitalsGroup.alpha, alpha, Time.deltaTime * 4f);
            UpdateBreath();
        }

        // Comes with the first step of a run and goes when the breath is back. Low breath is told by length, colour and a
        // slow beat; the small mark is where running becomes possible again after running out.
        private void UpdateBreath()
        {
            if (!stamina) return;
            float ratio = stamina.Ratio;
            if (ratio < breathBefore) breathUsedAt = Time.time;
            breathBefore = ratio;
            bool shown = playerHealth.Current > 0 && (ratio < 0.999f || Time.time - breathUsedAt < 0.6f);
            breathGroup.alpha = Mathf.MoveTowards(breathGroup.alpha, shown ? 1f : 0f, Time.deltaTime * (shown ? 8f : 2f));
            if (breathGroup.alpha <= 0f) return;
            HudFactory.SetFill(breathFill, ratio);
            bool low = stamina.IsExhausted || ratio <= stamina.SecondWind;
            Color tone = low ? LowBreath : FullBreath;
            if (stamina.IsExhausted) tone.a = 0.65f + 0.35f * Mathf.Sin(Time.time * 7f);
            breathFill.color = tone;
            breathMark.enabled = stamina.IsExhausted;
        }

        private static readonly Color FullBreath = new(0.66f, 0.8f, 0.86f, 0.95f), LowBreath = new(0.98f, 0.62f, 0.2f, 1f);

        private void RefreshCounts()
        {
            bool empty = inventory.Loaded == 0;
            bool pistol = inventory.PistolEquipped;
            WeaponSlot held = inventory.Equipped;
            bool item = held is WeaponSlot.Medkit or WeaponSlot.Bottle;
            if (held == WeaponSlot.Axe || item) weaponLabel.text = EquipmentWheelView.NameOf(EquipmentSelector.SliceOf(held));
            else if (!pistol) weaponLabel.text = "UNARMED";
            else if (weapon && weapon.IsReloading) weaponLabel.text = "RELOADING";
            else if (empty) weaponLabel.text = inventory.CanReload ? "[R]  RELOAD" : "OUT OF AMMO";
            else weaponLabel.text = "SIDEARM";
            ammoValue.text = held switch
            {
                WeaponSlot.Pistol => inventory.Loaded.ToString(),
                WeaponSlot.Medkit => inventory.HealthKits.ToString(),
                WeaponSlot.Bottle => inventory.Bottles.ToString(),
                _ => "--"
            };
            ammoValue.color = pistol && empty ? UiTheme.Danger : UiTheme.Text;
            ammoReserve.text = held switch
            {
                WeaponSlot.Pistol => $"/ {inventory.Reserve}",
                WeaponSlot.Medkit => $"/ {inventory.KitCapacity}",
                WeaponSlot.Bottle => $"/ {inventory.BottleCapacity}",
                _ => ""
            };
            kitsValue.text = $"{inventory.HealthKits}<color=#8B8F94>/{inventory.KitCapacity}</color>";
            bottlesValue.text = $"{inventory.Bottles}<color=#8B8F94>/{inventory.BottleCapacity}</color>";
            weaponIcon.sprite = held switch
            {
                WeaponSlot.Pistol => EquipmentIcons.Pistol,
                WeaponSlot.Axe => EquipmentIcons.Axe,
                WeaponSlot.Medkit => EquipmentIcons.Medkit,
                WeaponSlot.Bottle => EquipmentIcons.Bottle,
                _ => EquipmentIcons.Hand
            };
            for (int i = 0; i < rounds.Length; i++)
            {
                rounds[i].enabled = pistol;
                rounds[i].color = i < inventory.Loaded ? UiTheme.Text : new Color(1f, 1f, 1f, 0.15f);
            }
            Refresh(axeChip, inventory.HasAxe, held == WeaponSlot.Axe);
            Refresh(pistolChip, inventory.HasWeapon, pistol);
            Refresh(kitChip, inventory.HealthKits > 0, held == WeaponSlot.Medkit);
            Refresh(bottleChip, inventory.Bottles > 0, held == WeaponSlot.Bottle);
            questText.text = CarriedItems();
        }

        private static void Refresh(Chip chip, bool carried, bool marked)
        {
            chip.Icon.color = !carried ? new Color(1f, 1f, 1f, 0.18f) : marked ? UiTheme.Accent : UiTheme.Text;
            chip.Key.color = marked ? UiTheme.Accent : UiTheme.Muted;
            chip.Mark.enabled = marked;
            chip.Back.color = new Color(0f, 0f, 0f, carried ? 0.34f : 0.2f);
        }

        private string CarriedItems()
        {
            string line = "";
            foreach (string id in inventory.QuestItems)
                if (QuestNames.IsCarried(id))
                    line += (line.Length == 0 ? "ITEMS  " : "  ·  ") + QuestNames.NameOf(id);
            return line;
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
            float low = 0f;
            if (HealthRatio <= LowHealth && playerHealth.Current > 0)
            {
                lowHealthPhase += Time.deltaTime * 3f;
                low = 0.25f + 0.15f * Mathf.Sin(lowHealthPhase);
            }
            damageVignette.color = new Color(0.55f, 0.02f, 0.02f, Mathf.Max(hurt * 0.65f, low));
        }

        private void Notify(string message, Color color)
        {
            NotificationsShown++;
            LastNotice = message;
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
            crosshair[0] = HudFactory.CreateImage("Cross_Up", root, centre, centre, new Vector2(0f, 10f), new Vector2(3f, 8f), crossColor);
            crosshair[1] = HudFactory.CreateImage("Cross_Down", root, centre, centre, new Vector2(0f, -10f), new Vector2(3f, 8f), crossColor);
            crosshair[2] = HudFactory.CreateImage("Cross_Left", root, centre, centre, new Vector2(-10f, 0f), new Vector2(8f, 3f), crossColor);
            crosshair[3] = HudFactory.CreateImage("Cross_Right", root, centre, centre, new Vector2(10f, 0f), new Vector2(8f, 3f), crossColor);
            Image dot = HudFactory.CreateImage("Cross_Dot", root, centre, centre, Vector2.zero, new Vector2(4f, 4f), Color.white);
            dot.gameObject.AddComponent<Outline>().effectDistance = Vector2.one;
            foreach (Image line in crosshair)
                line.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);

            reloadBar = HudFactory.CreateBar("Reload", root, centre, centre, new Vector2(0f, -30f),
                new Vector2(68f, 4f), new Color(0f, 0f, 0f, 0.6f), UiTheme.Accent, out reloadFill);
            reloadBar.gameObject.SetActive(false);

            hitmarker = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float angle = 45f + 90f * i;
                Vector2 dir = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                hitmarker[i] = HudFactory.CreateImage($"Hit_{i}", root, centre, centre, dir * 17f,
                    new Vector2(13f, 3f), Color.white);
                hitmarker[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            // Health, upper right: a small cross, a thin line and the number. No plate; shadows keep it readable on the sky.
            Vector2 rightMiddle = new(1f, 0.5f);
            RectTransform vitals = vitalsRoot = UiTheme.Rect("Vitals", root);
            UiTheme.Place(vitals, Vector2.one, Vector2.one, new Vector2(-48f, -44f), new Vector2(236f, 28f));
            vitalsGroup = vitals.gameObject.AddComponent<CanvasGroup>();
            healthValue = UiTheme.Label("Value", vitals, "", 23, TextAnchor.MiddleRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(healthValue.rectTransform, rightMiddle, rightMiddle, Vector2.zero, new Vector2(46f, 28f));
            healthValue.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            Image track = HudFactory.CreateImage("Track", vitals, rightMiddle, rightMiddle, new Vector2(-54f, 0f),
                new Vector2(158f, 8f), new Color(0f, 0f, 0f, 0.6f));
            healthLoss = Line("Loss", new Color(0.8f, 0.3f, 0.24f, 0.75f));
            healthFill = Line("Fill", UiTheme.Text);
            healthCross = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                healthCross[i] = HudFactory.CreateImage($"Cross_{i}", vitals, rightMiddle, centre, new Vector2(-226f, 0f),
                    i == 0 ? new Vector2(14f, 4f) : new Vector2(4f, 14f), UiTheme.Text);
                healthCross[i].gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            }

            // Breath: the same line, thinner, right below. It fades by itself and never moves anything else.
            stamina = playerHealth.GetComponent<PlayerStamina>();
            breathRoot = UiTheme.Rect("Breath", root);
            UiTheme.Place(breathRoot, Vector2.one, Vector2.one, new Vector2(-102f, -75f), new Vector2(158f, 6f));
            breathGroup = breathRoot.gameObject.AddComponent<CanvasGroup>();
            breathGroup.alpha = 0f;
            UiTheme.Fill("Track", breathRoot, new Color(0f, 0f, 0f, 0.6f));
            breathFill = UiTheme.Fill("Bar", UiTheme.Stretch(UiTheme.Rect("Fill", breathRoot), 1f, 1f, 1f, 1f), FullBreath);
            float markAt = stamina ? stamina.SecondWind : 0.25f;
            breathMark = HudFactory.CreateImage("Again", breathRoot, new Vector2(markAt, 0.5f), centre, Vector2.zero, new Vector2(2f, 12f), UiTheme.Text);
            breathMark.enabled = false;

            // Fills hang from a frame one unit inside the dark track, so the line keeps an outline of its own.
            Image Line(string name, Color color)
            {
                RectTransform frame = UiTheme.Stretch(UiTheme.Rect(name, track.transform), 1f, 1f, 1f, 1f);
                return UiTheme.Fill("Bar", frame, color);
            }

            // Weapon and inventory, bottom right.
            Vector2 low = new(1f, 0f), left = Vector2.zero;
            RectTransform gear = gearRoot = UiTheme.Rect("Gear", root);
            UiTheme.Place(gear, low, low, new Vector2(-48f, 44f), new Vector2(GearWidth, 164f));
            questText = UiTheme.Label("Quest", gear, "", 19, TextAnchor.LowerRight, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(questText.rectTransform, low, low, new Vector2(-2f, 138f), new Vector2(GearWidth, 26f));
            questText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);

            // What is in the hands: icon, name, magazine and reserve, one mark per loaded round.
            Image plate = HudFactory.CreateImage("InHand", gear, low, low, new Vector2(0f, 56f), new Vector2(GearWidth, 76f),
                new Color(0.015f, 0.02f, 0.028f, 0.42f));
            weaponIcon = HudFactory.CreateImage("Icon", plate.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(12f, 0f), new Vector2(62f, 62f), UiTheme.Text);
            weaponLabel = UiTheme.Label("Weapon", plate.transform, "", 18, TextAnchor.UpperLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(weaponLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(88f, -11f), new Vector2(150f, 24f));
            ammoValue = UiTheme.Label("Ammo", plate.transform, "", 44, TextAnchor.LowerRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Place(ammoValue.rectTransform, low, low, new Vector2(-72f, 11f), new Vector2(80f, 52f));
            ammoReserve = UiTheme.Label("Reserve", plate.transform, "", 24, TextAnchor.LowerLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(ammoReserve.rectTransform, low, left, new Vector2(-65f, 16f), new Vector2(60f, 32f));
            rounds = new Image[Mathf.Clamp(inventory.MagazineCapacity, 0, 12)];
            for (int i = 0; i < rounds.Length; i++)
            {
                rounds[i] = HudFactory.CreateImage($"Round_{i}", plate.transform, left, left,
                    new Vector2(86f + i * 11.5f, 12f), new Vector2(14f, 21f), Color.white);
                rounds[i].sprite = EquipmentIcons.Round;
            }

            // What is carried, with the key that takes out or uses it.
            axeChip = CreateChip(gear, "Axe", "1", EquipmentIcons.Axe, 0, false);
            pistolChip = CreateChip(gear, "Pistol", "2", EquipmentIcons.Pistol, 1, false);
            kitChip = CreateChip(gear, "Kits", "H", EquipmentIcons.Medkit, 2, true);
            bottleChip = CreateChip(gear, "Bottles", "G", EquipmentIcons.Bottle, 3, true);
            kitsValue = kitChip.Value;
            bottlesValue = bottleChip.Value;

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

        private const float GearWidth = 348f, ChipGap = 6f;

        // The two weapon boxes are narrow, the two item boxes also hold an amount. Together they fill the row.
        private static Chip CreateChip(Transform parent, string name, string key, Sprite icon, int index, bool counted)
        {
            const float narrow = 68f, wide = (GearWidth - 2f * narrow - 3f * ChipGap) * 0.5f;
            float x = index < 2 ? index * (narrow + ChipGap) : 2f * (narrow + ChipGap) + (index - 2) * (wide + ChipGap);
            var chip = new Chip
            {
                Back = HudFactory.CreateImage(name, parent, Vector2.zero, Vector2.zero, new Vector2(x, 0f),
                    new Vector2(counted ? wide : narrow, 50f), Color.black)
            };
            Transform box = chip.Back.transform;
            chip.Mark = HudFactory.CreateImage("Mark", box, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(counted ? wide : narrow, 2f), UiTheme.Accent);
            chip.Icon = HudFactory.CreateImage("Icon", box, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(counted ? 21f : 24f, 0f), counted ? new Vector2(32f, 32f) : new Vector2(37f, 37f), Color.white);
            chip.Icon.sprite = icon;
            chip.Key = UiTheme.Label("Key", box, key, 17, TextAnchor.UpperLeft, UiTheme.Muted, FontStyle.Bold);
            UiTheme.Place(chip.Key.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(7f, -4f), new Vector2(24f, 22f));
            if (!counted) return chip;
            chip.Value = UiTheme.Label("Value", box, "", 21, TextAnchor.MiddleRight, UiTheme.Text, FontStyle.Bold);
            UiTheme.Stretch(chip.Value.rectTransform, 0f, 8f);
            return chip;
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
