using UnityEngine;

namespace TheLastSignal.Player
{
    /// <summary>
    /// One set of exploration framing values for <see cref="PlayerCamera"/>. Shoulder aim is not part of it: distance,
    /// lens and shoulder of the aimed view stay the same with every profile.
    /// </summary>
    [CreateAssetMenu(menuName = "The Last Signal/Camera Profile")]
    public sealed class CameraProfile : ScriptableObject
    {
        [SerializeField, Min(1f)] private float distance = 3.5f;
        [SerializeField, Range(30f, 90f)] private float fieldOfView = 55f;
        [SerializeField, Range(0f, 1.2f), Tooltip("Metres to the right of the player's middle line.")]
        private float shoulder = 0.5f;
        [SerializeField, Range(-0.5f, 0.5f), Tooltip("Metres added to the height of the scene's camera arm. Negative is lower.")]
        private float height;

        public float Distance => distance;
        public float FieldOfView => fieldOfView;
        public float Shoulder => shoulder;
        public float Height => height;
    }
}
