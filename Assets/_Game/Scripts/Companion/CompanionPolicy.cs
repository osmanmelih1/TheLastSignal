using System;

namespace TheLastSignal.Companion
{
    public enum CompanionState
    {
        Idle, Follow, CatchUp, CrouchFollow, Hide, Wait, Cinematic, Transition, Recovery
    }

    internal enum ChapterAction { Hold, ChangeScene, Place, Tick, Cross }

    [Serializable]
    internal sealed class FollowDistances
    {
        public float clearance = 1.1f;
        public float stop = 2.15f;
        public float start = 3.1f;
        public float endRun = 4.3f;
        public float startRun = 6.4f;

        internal void Validate()
        {
            clearance = Math.Max(0.85f, clearance);
            stop = Math.Max(clearance + 0.6f, stop);
            start = Math.Max(stop + 0.4f, start);
            endRun = Math.Max(start, endRun);
            startRun = Math.Max(endRun + 0.5f, startRun);
        }
    }

    // No Unity dependencies. Mode changes take priority over distance decisions.
    internal sealed class CompanionPolicy
    {
        private bool following, running;
        private float stalled;
        public bool Waiting { get; private set; }
        public bool Cinematic { get; private set; }
        public bool Talking { get; private set; }
        public bool Crouched { get; private set; }
        public bool Recovering { get; private set; }
        public int Retries { get; private set; }

        public static bool CanSpawn(bool singleLoad, bool chapter, bool occupied) =>
            singleLoad && chapter && !occupied;

        public static ChapterAction RouteChapter(bool ready, bool sameScene, bool streaming, bool placed)
        {
            if (!ready) return ChapterAction.Hold;
            // An open doorway is no reason to stop: she walks through it behind the player.
            if (streaming && placed) return ChapterAction.Cross;
            if (!sameScene) return ChapterAction.ChangeScene;
            if (streaming) return ChapterAction.Hold;
            return placed ? ChapterAction.Tick : ChapterAction.Place;
        }

        public static bool CanRecover(int retries, float gap, float threshold, bool oldVisible, bool newVisible) =>
            retries >= 3 && gap > threshold && !oldVisible && !newVisible;

        public void Wait(bool talking)
        {
            Waiting = true;
            Talking = talking;
            ResetTravel();
        }

        public void Suspend(bool value)
        {
            Cinematic = value;
            ResetTravel();
        }

        public void Resume()
        {
            Waiting = Talking = Cinematic = false;
            ResetTravel();
        }

        public void ResetTravel()
        {
            following = running = false;
            ClearStall();
        }

        public void ClearStall()
        {
            stalled = 0f;
            Retries = 0;
            Recovering = false;
        }

        // Preserve elapsed time across replans. A successful path query is not progress.
        public bool Observe(float dt, bool wantsMotion, bool progressed, float timeout)
        {
            if (!wantsMotion || progressed)
            {
                ClearStall();
                return false;
            }
            stalled += Math.Max(0f, dt);
            if (stalled < timeout) return false;
            stalled = 0f;
            Retries++;
            Recovering = true;
            return true;
        }

        /// <summary>Beside a player who walks. She counts as following all the way, so she never stops and starts again.</summary>
        /// <param name="late">Metres she is away from her place.</param>
        public CompanionState Escort(float late, bool crouched, bool sprinting)
        {
            Crouched = crouched;
            following = true;
            running = !crouched && (sprinting || late > (running ? 0.6f : 3.4f));
            return crouched ? CompanionState.CrouchFollow : running ? CompanionState.CatchUp : CompanionState.Follow;
        }

        public CompanionState Decide(float distance, bool crouched, bool yieldSpace, bool separated,
            bool cover, FollowDistances limits)
        {
            Crouched = crouched;
            if (Cinematic) return CompanionState.Cinematic;
            if (Waiting) return CompanionState.Wait;
            if (cover && crouched && !yieldSpace) return CompanionState.Hide;
            following = separated || yieldSpace || distance > (following ? limits.stop : limits.start);
            running = following && !crouched && distance > (running ? limits.endRun : limits.startRun);
            if (!following) return CompanionState.Idle;
            if (Recovering) return CompanionState.Recovery;
            if (crouched) return CompanionState.CrouchFollow;
            return running ? CompanionState.CatchUp : CompanionState.Follow;
        }
    }
}
