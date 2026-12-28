using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>Gameplay sound categories. Hearing uses these events, not AudioSource playback.</summary>
    public enum SoundKind
    {
        Walk,
        Run,
        Gunshot,
        BottleImpact,
        Alarm,
        Melee
    }

    /// <summary>A noise at a world position that listeners within <see cref="Radius"/> can hear.</summary>
    public readonly struct SoundEvent
    {
        public readonly Vector3 Position;
        public readonly float Radius;
        public readonly SoundKind Kind;
        public readonly GameObject Source;
        public readonly float Time;

        public SoundEvent(Vector3 position, float radius, SoundKind kind, GameObject source)
        {
            Position = position;
            Radius = radius;
            Kind = kind;
            Source = source;
            Time = UnityEngine.Time.time;
        }
    }

    /// <summary>
    /// Event hub for gameplay noise. Emitters publish, hearing sensors subscribe in OnEnable and
    /// unsubscribe in OnDisable. Listeners may unsubscribe while an event is being delivered.
    /// </summary>
    public static class SoundBus
    {
        private static readonly List<Action<SoundEvent>> listeners = new();
        private static readonly List<Action<SoundEvent>> delivery = new();

        public static int ListenerCount => listeners.Count;

        /// <summary>
        /// Raised after every delivered noise, for presentation only (audio playback). Observers are not hearing
        /// listeners: they are not counted in <see cref="ListenerCount"/> and cannot change what NPCs hear.
        /// </summary>
        public static event Action<SoundEvent> Published;

        public static void Subscribe(Action<SoundEvent> listener)
        {
            if (listener != null && !listeners.Contains(listener))
                listeners.Add(listener);
        }

        public static void Unsubscribe(Action<SoundEvent> listener) => listeners.Remove(listener);

        public static void Publish(SoundEvent sound)
        {
            if (sound.Radius <= 0f)
                return;

            delivery.Clear();
            delivery.AddRange(listeners);
            foreach (Action<SoundEvent> listener in delivery)
            {
                // A listener removed by an earlier one in this delivery must not receive the event.
                if (!listeners.Contains(listener))
                    continue;
                try
                {
                    listener(sound);
                }
                catch (Exception exception)
                {
                    // One faulty listener must not hide the sound from the others. The error is still reported.
                    Debug.LogException(exception);
                }
            }
            // The static delivery snapshot must not retain unsubscribed scene or E2E listeners.
            delivery.Clear();
            try
            {
                Published?.Invoke(sound);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        public static void Publish(Vector3 position, float radius, SoundKind kind, GameObject source) =>
            Publish(new SoundEvent(position, radius, kind, source));

        // Static state survives Play Mode when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetListeners()
        {
            listeners.Clear();
            delivery.Clear();
            Published = null;
        }
    }
}
