using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>Hearing radii in meters for player-made noise. Provisional values from GAME_DESIGN.md.</summary>
    [CreateAssetMenu(menuName = "The Last Signal/Noise")]
    public sealed class NoiseConfig : ScriptableObject
    {
        [SerializeField, Min(0f)] private float crouchRadius = 1.5f;
        [SerializeField, Min(0.05f)] private float crouchStepInterval = 0.7f;
        [SerializeField, Min(0f)] private float walkRadius = 4f;
        [SerializeField, Min(0f)] private float runRadius = 10f;
        [SerializeField, Min(0f)] private float gunshotRadius = 25f;
        [SerializeField, Min(0.05f)] private float walkStepInterval = 0.5f;
        [SerializeField, Min(0.05f)] private float runStepInterval = 0.33f;
        [Tooltip("Planar speed below which the player makes no footstep noise.")]
        [SerializeField, Min(0f)] private float minimumMoveSpeed = 0.5f;

        public float CrouchRadius => crouchRadius;
        public float CrouchStepInterval => crouchStepInterval;
        public float WalkRadius => walkRadius;
        public float RunRadius => runRadius;
        public float GunshotRadius => gunshotRadius;
        public float WalkStepInterval => walkStepInterval;
        public float RunStepInterval => runStepInterval;
        public float MinimumMoveSpeed => minimumMoveSpeed;
    }
}
