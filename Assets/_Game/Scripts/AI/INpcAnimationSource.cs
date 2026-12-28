using System;

namespace TheLastSignal.AI
{
    /// <summary>What an NPC brain exposes to its animation layer.</summary>
    public interface INpcAnimationSource
    {
        event Action AttackStarted;
        bool IsDead { get; }
        /// <summary>True while the brain is in its Listen state (a Listener stopped to listen to a faint sound).</summary>
        bool IsListening { get; }
        /// <summary>Speed in m/s that maps to a normalized locomotion value of 1.</summary>
        float ReferenceSpeed { get; }
    }
}
