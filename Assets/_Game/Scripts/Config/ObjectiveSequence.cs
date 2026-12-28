using System;
using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>An ordered list of objectives for one level.</summary>
    [CreateAssetMenu(menuName = "The Last Signal/Objective Sequence")]
    public sealed class ObjectiveSequence : ScriptableObject
    {
        public enum Kind
        {
            /// <summary>Completes when the player holds the quest item <see cref="Step.Id"/>.</summary>
            CollectItem,
            /// <summary>Completes when a door, switch or zone reports <see cref="Step.Id"/>.</summary>
            Event,
            /// <summary>Completes after <see cref="Step.Duration"/> seconds of play.</summary>
            Survive,
            /// <summary>Last step of a rescue: completes only when the player has been carried away.</summary>
            Evacuate,
            /// <summary>Completes when the signal terminal has received its reply.</summary>
            Transmit
        }

        [Serializable]
        public struct Step
        {
            [Tooltip("Quest item id for CollectItem, event id for Event. Optional for Survive.")]
            public string Id;
            public Kind Kind;
            public string Description;
            [Min(0f)] public float Duration;
        }

        [SerializeField] private Step[] steps = Array.Empty<Step>();

        public int Count => steps.Length;
        public Step this[int index] => steps[index];
    }
}
