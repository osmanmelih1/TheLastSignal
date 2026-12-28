using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>NPC settings plus the hearing rules of the Listener.</summary>
    [CreateAssetMenu(menuName = "The Last Signal/Listener")]
    public sealed class ListenerConfig : NpcConfig
    {
        [Header("Listener")]
        [Tooltip("How long the Listener stops to listen after a faint sound or at a waypoint.")]
        [SerializeField, Min(0.1f)] private float listenDuration = 1.5f;
        [Tooltip("A sound this close (meters) is treated as confirmed contact and starts a chase.")]
        [SerializeField, Min(0f)] private float confirmRadius = 4f;
        [Tooltip("Sounds with at least this radius (gunshot, bottle, alarm) send it to investigate without listening first.")]
        [SerializeField, Min(0f)] private float loudSoundRadius = 12f;

        public float ListenDuration => listenDuration;
        public float ConfirmRadius => confirmRadius;
        public float LoudSoundRadius => loudSoundRadius;
    }
}
