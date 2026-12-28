using System;
using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// Breath for running. <see cref="PlayerMotor"/> asks it once per moving frame whether the player may run, so keys,
    /// gamepad and the automated test player obey the same rule. Only running costs breath; walking, crouching, fighting and
    /// using things never do. Once empty, running needs a part of it back first, so a held key cannot flicker between
    /// walking and running. A new chapter load, a restart and a checkpoint start with full breath: it is not saved.
    /// Pause and death stop it, because the motor does not move then.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerStamina : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maximum = 100f;
        [Tooltip("Per second of running. 7.5 of 100 lasts a little over 13 seconds.")]
        [SerializeField, Min(0f)] private float runCost = 7.5f;
        [Tooltip("Seconds without running before breath returns.")]
        [SerializeField, Min(0f)] private float recoveryDelay = 1f;
        [Tooltip("Per second while walking or crouching along.")]
        [SerializeField, Min(0f)] private float walkingRecovery = 12f;
        [Tooltip("Per second while standing.")]
        [SerializeField, Min(0f)] private float standingRecovery = 18f;
        [Tooltip("After running out completely, running is possible again from this share.")]
        [SerializeField, Range(0f, 1f)] private float secondWind = 0.25f;

        private float rested;

        public float Maximum => maximum;
        public float Current { get; private set; }
        public float Ratio => Current / maximum;
        /// <summary>Ran out completely and has not yet recovered enough to run again.</summary>
        public bool IsExhausted { get; private set; }
        public float SecondWind => secondWind;
        public float RunCost => runCost;
        public float RecoveryDelay => recoveryDelay;
        public float WalkingRecovery => walkingRecovery;
        public float StandingRecovery => standingRecovery;

        public event Action Exhausted;

        private void Awake() => Refill();

        /// <summary>Full breath, for a new start.</summary>
        public void Refill()
        {
            Current = maximum;
            IsExhausted = false;
            rested = recoveryDelay;
        }

        /// <summary>Spends or returns breath for this frame. True: the player runs now.</summary>
        internal bool Step(bool wantsToRun, bool moving, float dt)
        {
            if (wantsToRun && !IsExhausted && Current > 0f)
            {
                rested = 0f;
                Current = Mathf.Max(0f, Current - runCost * dt);
                if (Current <= 0f)
                {
                    IsExhausted = true;
                    Exhausted?.Invoke();
                }
                return true;
            }
            rested += dt;
            if (rested >= recoveryDelay)
                Current = Mathf.Min(maximum, Current + (moving ? walkingRecovery : standingRecovery) * dt);
            if (IsExhausted && Current >= maximum * secondWind)
                IsExhausted = false;
            return false;
        }
    }
}
