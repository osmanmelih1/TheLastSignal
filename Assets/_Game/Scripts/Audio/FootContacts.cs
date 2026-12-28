using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Tells when a foot of a humanoid model comes down, read from the bones after the Animator has run. It fits every clip,
    /// direction, blend and playback speed without a table of times, and it is silent as soon as the feet stand still.
    /// Presentation only: what enemies hear is published by <see cref="Player.PlayerNoise"/> on its own clock.
    /// </summary>
    internal sealed class FootContacts
    {
        // Metres over the height the foot has while standing. In between, a foot keeps the state it had.
        // A foot that stops falling just over the ground stands as well: some clips never bring the toe quite down.
        private const float Lifted = 0.045f, Planted = 0.015f, Near = 0.025f, FallSpeed = 0.2f;
        // A toe that brushes the ground on its way forward is not a second step of the same foot.
        private const float SameFoot = 0.3f;

        private struct Foot
        {
            public Transform Ankle, Toe;
            public bool Up;
            public float Last, Height;
        }

        private readonly Animator model;
        private readonly float ankleRest, toeRest;
        private Foot left, right;

        /// <param name="ankleRest">Height of the ankle bone over the root of the model while it stands.</param>
        /// <param name="toeRest">The same for the toe bone.</param>
        public FootContacts(Animator model, float ankleRest, float toeRest)
        {
            this.model = model;
            this.ankleRest = ankleRest;
            this.toeRest = toeRest;
            if (!model || !model.isHuman) return;
            left = Bones(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            right = Bones(HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
        }

        private Foot Bones(HumanBodyBones ankle, HumanBodyBones toe) => new()
        {
            Ankle = model.GetBoneTransform(ankle), Toe = model.GetBoneTransform(toe), Last = float.NegativeInfinity
        };

        /// <summary>False without a rigged model: then the caller has to keep a clock of its own.</summary>
        public bool Tracks => model && model.isActiveAndEnabled && model.runtimeAnimatorController && left.Ankle && right.Ankle;

        /// <summary>Once per frame, in LateUpdate. True in the frame in which a foot reaches the ground.</summary>
        public bool Step()
        {
            bool l = ComesDown(ref left), r = ComesDown(ref right);
            return l || r;
        }

        /// <summary>The feet hit the ground together after a jump. That is the landing and not a step.</summary>
        public void Landed()
        {
            left.Up = right.Up = false;
            left.Last = right.Last = Time.time;
        }

        private bool ComesDown(ref Foot foot)
        {
            float root = model.transform.position.y, height = foot.Ankle.position.y - root - ankleRest;
            if (foot.Toe) height = Mathf.Min(height, foot.Toe.position.y - root - toeRest);
            float falling = (foot.Height - height) / Time.deltaTime;
            foot.Height = height;
            if (height > Lifted) foot.Up = true;
            if (!foot.Up || height > Near || height > Planted && falling > FallSpeed || Time.time - foot.Last < SameFoot) return false;
            foot.Up = false;
            foot.Last = Time.time;
            return true;
        }
    }
}
