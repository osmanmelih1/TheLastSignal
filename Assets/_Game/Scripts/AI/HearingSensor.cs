using TheLastSignal.Audio;
using TheLastSignal.Config;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Hears <see cref="SoundBus"/> events whose radius reaches this NPC. Stores only the sound's
    /// location, never the source's live position.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HearingSensor : MonoBehaviour
    {
        [SerializeField] private NpcConfig config;
        [Tooltip("A louder sound replaces a pending one. A quieter one replaces it only after this many seconds.")]
        [SerializeField, Min(0f)] private float priorityWindow = 1f;

        [Tooltip("For stacked wards, sounds on other levels must reach this floor through the stairwell.")]
        [SerializeField] private bool routeAcrossFloors;
        private NavMeshPath soundPath;

        private SoundEvent pending;
        private bool hasPending;

        public NpcConfig Config
        {
            get => config;
            set => config = value;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Correlate an actual reception with its publisher, independently of subsequent footsteps.
        public SoundEvent LastAlarm { get; private set; }
#endif
        public int HeardCount { get; private set; }

        private void OnEnable() => SoundBus.Subscribe(HandleSound);

        private void OnDisable()
        {
            SoundBus.Unsubscribe(HandleSound);
            hasPending = false;
        }

        public bool CanHear(SoundEvent sound)
        {
            float radius = sound.Radius * (config ? config.HearingMultiplier : 1f);
            Vector3 offset = sound.Position - transform.position;
            if (offset.sqrMagnitude > radius * radius)
                return false;
            if (!routeAcrossFloors || Mathf.Abs(offset.y) < 2f)
                return true;

            // Only sample sounds which pass the existing radius check. Same-floor hearing is unchanged.
            if (!NavMesh.SamplePosition(sound.Position, out NavMeshHit source, 2.5f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(transform.position, out NavMeshHit receiver, 1f, NavMesh.AllAreas))
                return false;
            if (Mathf.Abs(source.position.y - receiver.position.y) < 2f)
                return true;

            soundPath ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(receiver.position, source.position, NavMesh.AllAreas, soundPath) ||
                soundPath.status != NavMeshPathStatus.PathComplete)
                return false;
            Vector3[] corners = soundPath.corners;
            float distance = 0f;
            for (int i = 1; i < corners.Length; i++)
                distance += Vector3.Distance(corners[i - 1], corners[i]);
            return distance <= radius;
        }

        private void HandleSound(SoundEvent sound)
        {
            if (sound.Source && sound.Source.transform.IsChildOf(transform))
                return;
            if (!CanHear(sound))
                return;

            HeardCount++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (sound.Kind == SoundKind.Alarm)
                LastAlarm = sound;
#endif
            if (!hasPending || sound.Radius >= pending.Radius || sound.Time - pending.Time > priorityWindow)
            {
                pending = sound;
                hasPending = true;
            }
        }

        /// <summary>Returns the most relevant sound heard since the last call.</summary>
        public bool TryConsume(out SoundEvent sound)
        {
            sound = pending;
            bool result = hasPending;
            hasPending = false;
            return result;
        }

        public void Clear() => hasPending = false;
    }
}
