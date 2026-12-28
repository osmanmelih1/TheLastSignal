using System;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>Slices of the equipment wheel, clockwise from the top.</summary>
    public enum EquipmentSlice
    {
        None = -1,
        Pistol = 0,
        Axe = 1,
        Bottle = 2,
        Medkit = 3,
        Hands = 4
    }

    /// <summary>
    /// Rules of the equipment wheel, without any drawing. While the wheel key is held, time slows down, the view stands
    /// still and the pointer direction picks a slice. Releasing the key takes what the slice stands for into the hand,
    /// medkit and bottle included. A choice never spends an item: the attack button does, or H and G at any time.
    /// Releasing inside the dead zone, or over something the player does not carry, changes nothing. Pause, death, an
    /// end of the game, losing the window focus and a disabled component close the wheel without a choice and restore
    /// time and view.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Inventory), typeof(PlayerCamera), typeof(Health))]
    public sealed class EquipmentSelector : MonoBehaviour
    {
        public const int SliceCount = 5;
        public const float SlicePitch = 360f / SliceCount;
        /// <summary>Radius of the neutral centre, as a part of the full pointer travel.</summary>
        public const float DeadZone = 0.36f;
        public const float SlowPace = 0.2f;
        private const float PointerTravel = 130f; // pixels from the centre to the rim
        private const float SlowSeconds = 0.14f;

        private Inventory inventory;
        private PlayerCamera view;
        private Health health;
        private GameSession session;
        private float pace = 1f;

        public bool IsOpen { get; private set; }
        public EquipmentSlice Hovered { get; private set; } = EquipmentSlice.None;
        /// <summary>Pointer position on the wheel, length 0 to 1.</summary>
        public Vector2 Pointer { get; private set; }
        public event Action Opened;
        /// <summary>The slice that was carried out, or None when the wheel closed without a choice.</summary>
        public event Action<EquipmentSlice> Closed;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            view = GetComponent<PlayerCamera>();
            health = GetComponent<Health>();
            session = FindFirstObjectByType<GameSession>();
        }

        private void OnEnable()
        {
            health.OnDied += Cancel;
            if (session) session.StateChanged += HandleState;
        }

        private void OnDisable()
        {
            if (health) health.OnDied -= Cancel;
            if (session) session.StateChanged -= HandleState;
            Cancel();
            SetPace(1f);
        }

        private void HandleState(GameState previous, GameState next)
        {
            pace = 1f; // the session already returned to normal speed
            Cancel();
        }

        private bool Allowed => isActiveAndEnabled && !health.IsDead && view.HasControl &&
            (!session || session.IsPlaying) && !SceneFlow.IsTransitioning;

        public bool TryOpen()
        {
            if (IsOpen || !Allowed || !view.GameplayInputReady)
                return false;
            IsOpen = true;
            Pointer = Vector2.zero;
            Hovered = EquipmentSlice.None;
            view.SetHold(ViewHold.Captured);
            Opened?.Invoke();
            return true;
        }

        /// <summary>One frame of the open wheel. Not holding the key any more carries out the hovered slice.</summary>
        public void Drive(bool held, Vector2 pointerDelta, Vector2 stick)
        {
            if (!IsOpen)
                return;
            if (!Allowed)
            {
                Cancel();
                return;
            }
            Pointer = stick.sqrMagnitude > 0.16f ? Vector2.ClampMagnitude(stick, 1f)
                : Vector2.ClampMagnitude(Pointer + pointerDelta * (GameSettings.MouseSensitivity / PointerTravel), 1f);
            Hovered = SliceAt(Pointer);
            if (held)
                return;
            EquipmentSlice chosen = Hovered != EquipmentSlice.None && IsAvailable(Hovered) ? Hovered : EquipmentSlice.None;
            Close(chosen);
        }

        /// <summary>Closes the wheel and keeps the current equipment.</summary>
        public void Cancel()
        {
            if (IsOpen) Close(EquipmentSlice.None);
        }

        private void Close(EquipmentSlice chosen)
        {
            IsOpen = false;
            Hovered = EquipmentSlice.None;
            Pointer = Vector2.zero;
            if (view) view.SetHold(ViewHold.None);
            if (chosen != EquipmentSlice.None) inventory.TryEquip(SlotOf(chosen));
            Closed?.Invoke(chosen);
        }

        /// <summary>True when the player carries what the slice stands for. Empty hands are always there.</summary>
        public bool IsAvailable(EquipmentSlice slice) => slice != EquipmentSlice.None && inventory.Owns(SlotOf(slice));

        /// <summary>What a slice puts into the hand.</summary>
        public static WeaponSlot SlotOf(EquipmentSlice slice) => slice switch
        {
            EquipmentSlice.Pistol => WeaponSlot.Pistol,
            EquipmentSlice.Axe => WeaponSlot.Axe,
            EquipmentSlice.Bottle => WeaponSlot.Bottle,
            EquipmentSlice.Medkit => WeaponSlot.Medkit,
            _ => WeaponSlot.None
        };

        /// <summary>The slice of what is in the hand.</summary>
        public static EquipmentSlice SliceOf(WeaponSlot slot) => slot switch
        {
            WeaponSlot.Pistol => EquipmentSlice.Pistol,
            WeaponSlot.Axe => EquipmentSlice.Axe,
            WeaponSlot.Bottle => EquipmentSlice.Bottle,
            WeaponSlot.Medkit => EquipmentSlice.Medkit,
            _ => EquipmentSlice.Hands
        };

        public static EquipmentSlice SliceAt(Vector2 pointer)
        {
            if (pointer.magnitude < DeadZone)
                return EquipmentSlice.None;
            float angle = Mathf.Repeat(Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg + SlicePitch * 0.5f, 360f);
            return (EquipmentSlice)Mathf.Min(SliceCount - 1, (int)(angle / SlicePitch));
        }

        private void Update()
        {
            float target = IsOpen ? SlowPace : 1f;
            if (Mathf.Approximately(pace, target) || (session && !session.IsPlaying))
                return;
            SetPace(Mathf.MoveTowards(pace, target, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / SlowSeconds));
        }

        private void SetPace(float value)
        {
            if (Mathf.Approximately(pace, value)) return;
            pace = value;
            if (session) session.SetPace(value);
        }
    }
}
