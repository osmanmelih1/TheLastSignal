namespace TheLastSignal.Story
{
    // One instance per chapter load. Only an explicit request may replay a completed/skipped opening.
    internal sealed class OpeningPlayback
    {
        private enum State { Fresh, Playing, Replayable, Closed }
        private State state;
        private readonly StoryLine[] lines;
        private double remaining;

        internal OpeningPlayback(bool shortVersion) =>
            lines = shortVersion ? StoryLine.ShortOpening : StoryLine.Opening;

        internal int Index { get; private set; }
        internal bool Running => state == State.Playing;
        internal bool Fresh => state == State.Fresh;
        internal bool Closed => state == State.Closed;
        internal StoryLine Current => Running ? lines[Index] : default;

        /// <summary>The quiet way out of the forest. A quick player is several steps on before the last line.</summary>
        internal static bool InWindow(string step) => step is "fc_tut_move" or "axe" or "fc_tut_run" or "fc_tut_jump" or
            "fc_tut_crouch" or "fc_tut_look" or "fc_supplies";

        internal bool Start(string step, bool replay)
        {
            if (replay ? state != State.Replayable || !InWindow(step) : !Fresh || step != "fc_tut_move")
                return false;
            state = State.Playing;
            Index = 0;
            remaining = Current.Seconds;
            return true;
        }

        // A real clip starts on this frame. Do not subtract lateness from its audible duration.
        internal void UseClip(float length)
        {
            if (Running && DialoguePolicy.CanPlay(length))
                remaining = DialoguePolicy.Duration(Current.Seconds, length);
        }

        internal void Tick(float seconds, bool paused)
        {
            if (!Running || paused || !(seconds > 0f) || float.IsInfinity(seconds)) return;
            remaining -= seconds;
            while (remaining <= 0)
            {
                if (++Index == lines.Length)
                {
                    state = State.Replayable;
                    return;
                }
                remaining += Current.Seconds;
            }
        }

        internal void Skip()
        {
            if (Running) state = State.Replayable;
        }

        internal void Close() => state = State.Closed;
    }
}
