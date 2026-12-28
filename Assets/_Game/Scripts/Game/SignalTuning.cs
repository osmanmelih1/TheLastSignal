using System;
using UnityEngine;

namespace TheLastSignal.Game
{
    [Serializable]
    internal sealed class SignalSettings
    {
        [Header("Dial in tenths of MHz (1215 = 121.5 MHz)")]
        [Min(1)] public int minimum = 1190;
        [Min(1)] public int maximum = 1230;
        [Min(1)] public int initial = 1200;
        [Min(1)] public int emergency = 1215;
        [Header("Antenna phase in degrees")]
        [Range(-180, 180)] public int phaseOffset = 100;
        [Range(0, 45)] public int tolerance = 6;
        [Header("Scaled seconds")]
        [Tooltip("Time for one attempt. It starts with the first turn of the dial, not with the opening of the panel.")]
        [Min(1)] public float taskSeconds = 60f;
        [Min(0.1f)] public float lockSeconds = 1.5f;
        [Min(0.1f)] public float replySeconds = 3.5f;

        /// <summary>The channel as the player reads it, on the sign, in the objective and on the panel.</summary>
        internal string EmergencyLabel => Label(emergency);
        internal static string Label(int tenths) => $"{tenths / 10}.{tenths % 10} MHz";

        internal bool Valid => minimum > 0 && maximum > minimum && maximum < int.MaxValue &&
            initial >= minimum && initial <= maximum && emergency >= minimum && emergency <= maximum &&
            phaseOffset >= -180 && phaseOffset <= 180 && tolerance >= 0 && tolerance <= 45 &&
            taskSeconds > lockSeconds && lockSeconds > 0 && replySeconds > 0 &&
            !float.IsInfinity(taskSeconds) && !float.IsInfinity(replySeconds);
    }

    internal enum SignalPhase { Frequency, Align, Confirm, Reply, Complete, Expired }

    /// <summary>One attempt. The caller supplies playing time only. No device or scene state.</summary>
    internal sealed class SignalTuning
    {
        private readonly SignalSettings settings;
        private float stable;
        public SignalPhase Phase { get; private set; } = SignalPhase.Frequency;
        public int Frequency { get; private set; }
        public int Offset { get; private set; }
        public bool WrongChannel { get; private set; }
        /// <summary>Which way the emergency channel lies from the dialled one. Only meant for the answer to a wrong try.</summary>
        public bool TooLow => Frequency < settings.emergency;
        /// <summary>False until the player first uses the dial. Reading the panel or the sign costs no time.</summary>
        public bool Running { get; private set; }
        public float Remaining { get; private set; }
        public float LockProgress => Math.Min(1f, stable / settings.lockSeconds);
        public bool Aligned => Math.Abs(Offset) <= settings.tolerance;

        public SignalTuning(SignalSettings settings)
        {
            this.settings = settings;
            Frequency = settings.initial;
            Offset = settings.phaseOffset;
            Remaining = settings.taskSeconds;
        }

        public void Adjust(int direction)
        {
            int step = Math.Sign(direction);
            if (step != 0) Running = true;
            if (Phase == SignalPhase.Frequency)
            {
                Frequency = Math.Max(settings.minimum, Math.Min(settings.maximum, Frequency + step));
                WrongChannel = false;
            }
            else if (Phase == SignalPhase.Align)
            {
                // Snap across zero so even an odd starting offset and zero tolerance are solvable.
                int next = Offset + 5 * step;
                if (next * Offset < 0) next = 0;
                Offset = Math.Max(-180, Math.Min(180, next));
                if (!Aligned) stable = 0;
            }
        }

        public void Confirm()
        {
            Running = true;
            if (Phase == SignalPhase.Frequency)
            {
                WrongChannel = Frequency != settings.emergency;
                if (!WrongChannel) Phase = SignalPhase.Align;
            }
            else if (Phase == SignalPhase.Confirm)
            {
                Phase = SignalPhase.Reply;
                Remaining = settings.replySeconds;
            }
        }

        public void Tick(float seconds)
        {
            if (!Running || !(seconds > 0f) || Phase is SignalPhase.Complete or SignalPhase.Expired) return;
            Remaining = Math.Max(0f, Remaining - seconds);
            if (Remaining == 0f)
            {
                Phase = Phase == SignalPhase.Reply ? SignalPhase.Complete : SignalPhase.Expired;
                return;
            }
            if (Phase != SignalPhase.Align || !Aligned) return;
            stable += seconds;
            if (stable >= settings.lockSeconds) Phase = SignalPhase.Confirm;
        }
    }
}
