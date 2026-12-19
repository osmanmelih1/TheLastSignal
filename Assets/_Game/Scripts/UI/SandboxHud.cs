using System.Collections.Generic;
using System.Text;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Temporary functional test HUD for GameplaySandbox. Builds placeholder uGUI from code and reacts to
    /// Health, Inventory and Weapon events. Only the interaction prompt and hold progress are polled, as
    /// they depend on where the camera is looking. Not the final HUD (see TASK-U01 / HUDPresenter).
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

        private readonly struct Notice
        {
            public readonly string Text;
            public readonly float ExpiresAt;
            public Notice(string text, float expiresAt) { Text = text; ExpiresAt = expiresAt; }
        }

        private readonly List<Notice> notices = new();
        private readonly StringBuilder builder = new();

        private Image healthFill;
        private Text healthText;
        private Text countsText;
        private Text promptText;
        private RectTransform holdBar;
        private Image holdFill;
        private Text noticeText;
        private Image[] hitmarker;
        private float hitmarkerHideAt;
        private InputAction interact;

        private int lastHealth = -1;
        private int lastAmmo = -1;
        private int lastKits = -1;
        private int lastBottles = -1;
        private bool lastHasWeapon;
        private bool initialized;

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
        }

        private void Start()
        {
            // Snapshot after every Awake so Health and Inventory have their starting values.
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

            if (notices.Count > 0 && Time.time >= notices[0].ExpiresAt)
            {
                notices.RemoveAll(n => Time.time >= n.ExpiresAt);
                RefreshNotices();
            }
        }

        // ---------- Event handlers ----------

        private void HandleHealthChanged(int current, int maximum)
        {
            int delta = current - lastHealth;
            lastHealth = current;
            if (delta > 0)
                Notify($"+{delta} HP healed");
            else if (delta < 0)
                Notify(current == 0 ? "You died" : $"{delta} HP damage");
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
                Notify("Weapon acquired [LMB]");
            lastHasWeapon = inventory.HasWeapon;
            if (ammoDelta > 0)
                Notify($"+{ammoDelta} ammo");
            if (kitDelta > 0)
                Notify($"+{kitDelta} health kit");
            else if (kitDelta < 0)
                Notify("Health kit used");
            if (bottleDelta > 0)
                Notify($"+{bottleDelta} bottle");
            else if (bottleDelta < 0)
                Notify("Bottle thrown");
            RefreshCounts();
        }

        private void HandleQuestItemAdded(string id) => Notify($"Quest item acquired: {id}");

        private void HandleHit(bool lethal)
        {
            SetHitmarkerVisible(true, lethal);
            hitmarkerHideAt = Time.time + hitmarkerDuration * (lethal ? 2f : 1f);
            if (lethal)
                Notify("Target destroyed");
        }

        // ---------- Refresh ----------

        private void RefreshHealth()
        {
            float ratio = playerHealth.Maximum > 0 ? (float)playerHealth.Current / playerHealth.Maximum : 0f;
            HudFactory.SetFill(healthFill, ratio);
            healthFill.color = Color.Lerp(new Color(0.85f, 0.15f, 0.15f), new Color(0.2f, 0.8f, 0.3f), ratio);
            healthText.text = $"HP {playerHealth.Current} / {playerHealth.Maximum}";
        }

        private void RefreshCounts()
        {
            string weaponText = inventory.HasWeapon ? string.Empty : "No weapon    ";
            countsText.text = $"{weaponText}Ammo: {inventory.Ammo}    Health kits: {inventory.HealthKits} [H]    " +
                              $"Bottles: {inventory.Bottles}/{inventory.BottleCapacity} [G]    " +
                              $"Quest items: {inventory.QuestItemCount}";
        }

        private void UpdatePrompt()
        {
            IInteractable target = interactor ? interactor.GetTarget() : null;
            bool show = target != null && !string.IsNullOrEmpty(target.Prompt);
            promptText.enabled = show;
            if (show)
                promptText.text = $"Hold [E]  {target.Prompt}";

            float progress = 0f;
            if (show && interact != null && interact.phase == InputActionPhase.Started)
                progress = interact.GetTimeoutCompletionPercentage();
            bool holding = progress > 0f;
            if (holdBar.gameObject.activeSelf != holding)
                holdBar.gameObject.SetActive(holding);
            if (holding)
                HudFactory.SetFill(holdFill, progress);
        }

        private void Notify(string message)
        {
            notices.Add(new Notice(message, Time.time + notificationDuration));
            while (notices.Count > maxNotifications)
                notices.RemoveAt(0);
            RefreshNotices();
        }

        private void RefreshNotices()
        {
            builder.Clear();
            for (int i = notices.Count - 1; i >= 0; i--)
                builder.AppendLine(notices[i].Text);
            noticeText.text = builder.ToString();
        }

        private void SetHitmarkerVisible(bool visible, bool lethal)
        {
            Color color = lethal ? new Color(1f, 0.2f, 0.2f) : Color.white;
            foreach (Image line in hitmarker)
            {
                line.enabled = visible;
                line.color = color;
            }
        }

        // ---------- Layout ----------

        private void BuildLayout()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = transform;
            Vector2 centre = new(0.5f, 0.5f);

            // Crosshair: four short lines with a gap so the centre point stays visible.
            Color crossColor = new(1f, 1f, 1f, 0.9f);
            HudFactory.CreateImage("Cross_Up", root, centre, centre, new Vector2(0f, 9f), new Vector2(2f, 8f), crossColor);
            HudFactory.CreateImage("Cross_Down", root, centre, centre, new Vector2(0f, -9f), new Vector2(2f, 8f), crossColor);
            HudFactory.CreateImage("Cross_Left", root, centre, centre, new Vector2(-9f, 0f), new Vector2(8f, 2f), crossColor);
            HudFactory.CreateImage("Cross_Right", root, centre, centre, new Vector2(9f, 0f), new Vector2(8f, 2f), crossColor);
            HudFactory.CreateImage("Cross_Dot", root, centre, centre, Vector2.zero, new Vector2(2f, 2f), crossColor);

            // Hitmarker: four diagonal lines around the crosshair.
            hitmarker = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float angle = 45f + 90f * i;
                Vector2 dir = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                hitmarker[i] = HudFactory.CreateImage($"Hit_{i}", root, centre, centre, dir * 16f,
                    new Vector2(12f, 3f), Color.white);
                hitmarker[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            // Bottom-left: health bar and counts.
            Vector2 bottomLeft = Vector2.zero;
            HudFactory.CreateBar("HealthBar", root, bottomLeft, bottomLeft, new Vector2(40f, 80f),
                new Vector2(360f, 26f), new Color(0f, 0f, 0f, 0.6f), Color.green, out healthFill);
            healthText = HudFactory.CreateText("HealthText", root, bottomLeft, bottomLeft, new Vector2(48f, 80f),
                new Vector2(360f, 26f), 20, TextAnchor.MiddleLeft);
            countsText = HudFactory.CreateText("CountsText", root, bottomLeft, bottomLeft, new Vector2(40f, 40f),
                new Vector2(1100f, 30f), 22, TextAnchor.MiddleLeft);

            // Below crosshair: interaction prompt and hold progress.
            promptText = HudFactory.CreateText("PromptText", root, centre, new Vector2(0.5f, 1f), new Vector2(0f, -60f),
                new Vector2(600f, 30f), 24, TextAnchor.UpperCenter);
            holdBar = HudFactory.CreateBar("HoldBar", root, centre, new Vector2(0.5f, 1f), new Vector2(0f, -95f),
                new Vector2(220f, 10f), new Color(0f, 0f, 0f, 0.6f), new Color(1f, 0.85f, 0.2f), out holdFill);
            holdBar.gameObject.SetActive(false);

            // Top-right: notifications, newest first.
            Vector2 topRight = Vector2.one;
            noticeText = HudFactory.CreateText("Notifications", root, topRight, topRight, new Vector2(-40f, -40f),
                new Vector2(500f, 200f), 22, TextAnchor.UpperRight);
        }
    }
}
