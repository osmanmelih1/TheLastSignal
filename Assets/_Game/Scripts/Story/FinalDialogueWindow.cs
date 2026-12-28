using TheLastSignal.Game;

namespace TheLastSignal.Story
{
    /// <summary>
    /// Which of the last words belongs to this moment of the approach. It only reads the flight. While enemies are near nobody
    /// speaks; the talk can still begin with one of Morgan's lines, and a fight that breaks into it ends it.
    /// </summary>
    internal sealed class FinalDialogueWindow
    {
        private readonly StoryLine[] lines;
        private const float LatestStart = 0.4f;
        private bool started, closed;

        internal FinalDialogueWindow(bool shortVersion) =>
            lines = shortVersion ? StoryLine.ShortFinale : StoryLine.Finale;

        internal void Skip() => closed = true;

        // Nominal 6 + 2 second shot. Bind only if those timings were verified on the target scene.
        internal StoryLine? Sample(RescuePhase phase, float progress, bool safe, bool paused)
        {
            if (closed) return null;
            if (!started && (phase == RescuePhase.Waiting || (phase == RescuePhase.Approach && !safe))) return null;
            if ((!started && phase != RescuePhase.Approach) ||
                phase is not (RescuePhase.Approach or RescuePhase.Deploying) ||
                !(progress >= 0f && progress <= 1f) || !safe)
            {
                closed = true;
                return null;
            }
            if (paused) return null;
            float time = phase == RescuePhase.Approach ? 6f * progress : 6f + 2f * progress;
            foreach (StoryLine line in lines)
                if (time >= line.Start && time < line.End)
                {
                    if (!started && (line.Speaker != "Morgan" || time - line.Start > LatestStart)) return null;
                    started = true;
                    return line;
                }
            return null;
        }
    }
}
