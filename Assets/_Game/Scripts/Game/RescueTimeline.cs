using System;

namespace TheLastSignal.Game
{
    public enum RescuePhase
    {
        Waiting, Approach, Deploying, Ready, Climbing, Pullback, Complete, Cancelled
    }

    /// <summary>Only boarding can leave Ready for Climbing. A terminal cancellation cannot be retried.</summary>
    internal sealed class RescueTimeline
    {
        public RescuePhase Phase { get; private set; }
        public float Progress { get; private set; }

        public bool Begin() => Advance(RescuePhase.Waiting, RescuePhase.Approach);
        public bool Board() => Advance(RescuePhase.Ready, RescuePhase.Climbing);

        public bool ReturnToLadder() =>
            Advance(RescuePhase.Climbing, RescuePhase.Ready) || Advance(RescuePhase.Pullback, RescuePhase.Ready);

        // A sampled final frame is provisional until ObjectiveSystem accepts the evacuation.
        public void Interrupt()
        {
            if (Phase == RescuePhase.Cancelled) return;
            Phase = RescuePhase.Waiting;
            Progress = 0f;
        }

        public void Tick(float delta, float duration)
        {
            if (!(delta > 0f) || float.IsNaN(duration) || Phase is not (RescuePhase.Approach or RescuePhase.Deploying or
                RescuePhase.Climbing or RescuePhase.Pullback)) return;

            Progress = Math.Min(1f, Progress + delta / Math.Max(0.05f, duration));
            if (Progress < 1f) return;
            Advance(Phase, Phase switch
            {
                RescuePhase.Approach => RescuePhase.Deploying,
                RescuePhase.Deploying => RescuePhase.Ready,
                RescuePhase.Climbing => RescuePhase.Pullback,
                _ => RescuePhase.Complete
            });
        }

        /// <summary>The rest of the way off is left out.</summary>
        public bool Conclude() => Advance(RescuePhase.Pullback, RescuePhase.Complete);

        public void Cancel()
        {
            Phase = RescuePhase.Cancelled;
            Progress = 0f;
        }

        private bool Advance(RescuePhase expected, RescuePhase next)
        {
            if (Phase != expected) return false;
            Phase = next;
            Progress = 0f;
            return true;
        }
    }
}
