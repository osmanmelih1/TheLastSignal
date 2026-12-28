using System;
using System.Collections.Generic;
using TheLastSignal.Cinematics;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>What one climber does. The numbers are the values of the Animator parameter "RescueStage".</summary>
    public enum LadderStage { None = 0, Wait = 1, Mount = 2, Climb = 3, TopOut = 4, Enter = 5, Seated = 6 }

    /// <summary>
    /// The real ladder below the aircraft and the way two people take up it into the cabin, to their seats. The way comes from
    /// the delivered tables (<see cref="RescueRoute"/>); the bodies are moved from here and the clips play in place, so hands
    /// and feet stay on the rungs at any frame rate. The companion climbs first. The player holds the ladder and does not touch
    /// the first rung before she sits in the cabin: the platform has room for one.
    /// Optional: <see cref="RescueShot"/> keeps its short stand-in climb as long as no complete ladder is assigned.
    /// Sockets: Docs/TECHNICAL_DESIGN.md and the animation contract of TLS-OVERNIGHT-PRODUCTION-INTEGRATION-02.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RescueLadder : MonoBehaviour
    {
        public const float ContractSpacing = 0.30f;

        [Serializable]
        internal struct Cut
        {
            public Transform pose;
            [Tooltip("Seconds after the first clip of this climber.")]
            [Min(0f)] public float second;
            [Range(20f, 90f)] public float fov;
            [Tooltip("Off: while the companion climbs. On: while the player climbs.")]
            public bool player;
        }

        /// <summary>How a body has to hang on the rungs for its climbing clip. Measured on the skinned models.</summary>
        [Serializable]
        internal struct Climber
        {
            [Tooltip("From the rungs back to the root of the body.")]
            [Range(0.1f, 0.7f)] public float standOff;
            [Tooltip("Root over the rung at the start of the climbing loop.")]
            [Range(-0.1f, 0.1f)] public float lift;
            [Tooltip("To the right of the middle of the rungs.")]
            [Range(-0.1f, 0.1f)] public float side;
        }

        [Header("Rungs: centre of the lowest and of the highest one")]
        [SerializeField] private Transform lowestRung = null;
        [SerializeField] private Transform highestRung = null;
        [SerializeField, Min(0.1f)] private float rungSpacing = ContractSpacing;
        [Header("Feet poses, forward is where the body looks")]
        [Tooltip("On the roof in front of the ladder, looking at it.")]
        [SerializeField] private Transform foot = null;
        [Tooltip("On the roof beside the ladder, out of the way of the first climber.")]
        [SerializeField] private Transform playerWait = null;
        [Tooltip("On the cabin floor just inside the door, looking in.")]
        [SerializeField] private Transform sill = null;
        [Header("The way, measured from the aircraft")]
        [SerializeField] private Transform aircraft = null;
        [SerializeField] private TextAsset connections = null;
        [SerializeField] private TextAsset roots = null;
        [Header("Body on the ladder")]
        [SerializeField] private Climber playerBody = new() { standOff = 0.42f, lift = 0.019f };
        [SerializeField] private Climber companionBody = new() { standOff = 0.5f, lift = 0.05f, side = -0.05f };
        [Tooltip("The last safe foothold is this many rungs below the highest one.")]
        [SerializeField, Range(2, 7)] private int reach = 6;
        [Header("Seconds")]
        [Tooltip("The companion sits; the player looks up once more, then takes the ladder.")]
        [SerializeField, Min(0f)] private float checkSeconds = 0.3f;
        [Tooltip("From the place beside the ladder to its foot, while she sits down.")]
        [SerializeField, Min(0.1f)] private float stepUpSeconds = 1.15f;
        [Tooltip("Both sit, before the picture goes black for the last talk.")]
        [SerializeField, Min(0f)] private float settleSeconds = 1f;
        [Header("Optional camera cuts, in seconds from boarding")]
        [SerializeField] private Cut[] cuts = Array.Empty<Cut>();

        private Vector3 Axis => (highestRung.position - lowestRung.position).normalized;
        private Vector3 Facing => Vector3.ProjectOnPlane(foot.forward, Vector3.up).normalized;
        internal int Rungs => Mathf.RoundToInt(Vector3.Distance(lowestRung.position, highestRung.position) / rungSpacing) + 1;
        internal int Steps => Rungs - 1 - reach;
        internal RescueRoute Route => route ??= new RescueRoute(connections, roots);
        private RescueRoute route;
        internal float StepUpSeconds => stepUpSeconds;
        /// <summary>The companion sits in the cabin before the player takes the first rung.</summary>
        internal float PlayerDelay(bool companion) => companion ? Route.Seconds(CinematicStage.Morgan) + checkSeconds : 0f;
        internal float Seconds(bool companion) => PlayerDelay(companion) + Route.Seconds(CinematicStage.Tony) + settleSeconds;
        internal Climber PlayerBody => playerBody;
        internal Climber CompanionBody => companionBody;
        // Aboard: the whole rotation of the aircraft, so the bodies lean with it.
        internal Pose PlayerSeat => Aboard(Route.Seat(CinematicStage.Tony));
        internal Pose CompanionSeat => Aboard(Route.Seat(CinematicStage.Morgan));
        internal Pose WaitPose => playerWait ? Flat(playerWait)
            : new Pose(foot.position + foot.right * 0.95f - Facing * 0.25f, Quaternion.LookRotation(Facing));

        internal Pose Aboard(Pose local) => new(aircraft.TransformPoint(local.position), aircraft.rotation * local.rotation);

        private static Pose Flat(Transform t) => new(t.position,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized));

        /// <summary>Feet of a body that stands on the given rung, counted from 0. Fractions lie between two rungs.</summary>
        internal Vector3 Feet(float rung, Climber body) =>
            lowestRung.position + Axis * (rungSpacing * rung) + Vector3.up * body.lift - Facing * body.standOff + Vector3.Cross(Vector3.up, Facing) * body.side;

        /// <summary>How far a root is from the line on which this body climbs.</summary>
        internal float OffLadder(Vector3 point, Climber body) => Vector3.Cross(point - Feet(0f, body), Axis).magnitude;

        /// <summary>Everything that has to fit before anybody climbs. Empty when the ladder can be used.</summary>
        internal List<string> Problems()
        {
            var wrong = new List<string>();
            if (!lowestRung || !highestRung || !foot || !sill || !aircraft || !connections || !roots)
            {
                wrong.Add("a socket or a table is missing");
                return wrong;
            }
            float height = Vector3.Distance(lowestRung.position, highestRung.position), rungs = height / rungSpacing;
            if (Mathf.Abs(rungSpacing - ContractSpacing) > 0.002f) wrong.Add($"rung spacing {rungSpacing:F3} m, the clips need {ContractSpacing:F2} m");
            if (Mathf.Abs(rungs - Mathf.Round(rungs)) * rungSpacing > 0.01f) wrong.Add($"{height:F3} m between the outer rungs is no multiple of {rungSpacing:F2} m");
            if (Steps < 4) wrong.Add($"only {Rungs} rungs");
            if (Vector3.Angle(Axis, Vector3.up) > 12f) wrong.Add("the ladder hangs at an angle");
            if (Vector3.Angle(foot.up, Vector3.up) > 20f || Vector3.ProjectOnPlane(foot.forward, Vector3.up).magnitude < 0.5f) wrong.Add("the foot pose does not look at the ladder");
            else if (Vector3.ProjectOnPlane(foot.position - Feet(0f, playerBody), Vector3.up).magnitude > 1.2f) wrong.Add("the foot pose is too far from the lowest rung");
            // The rungs end 0.3 m below the cabin floor of the D9 aircraft; more than that would be climbing in thin air.
            float step = sill.position.y - Feet(Steps, playerBody).y, open = sill.position.y - highestRung.position.y;
            if (step < 0.2f || step > 2.4f || open > 0.6f) wrong.Add($"the sill is {step:F2} m above the last foothold and {open:F2} m above the highest rung");
            if (!Route.IsComplete) wrong.Add("the tables do not lead both to a seat");
            else
            {
                if (Vector3.Distance(PlayerSeat.position, CompanionSeat.position) < 0.5f) wrong.Add("the seats overlap");
                Vector3 start = Aboard(Route.First(CinematicStage.Tony)).position;
                if (Mathf.Abs(start.y - foot.position.y) > 0.1f) wrong.Add($"the way begins {start.y - foot.position.y:F2} m off the roof");
            }
            return wrong;
        }

        /// <summary>The camera pose of this second. False: no cut yet, the shot keeps its own picture.</summary>
        internal bool View(float second, bool companion, out Pose pose, out float fov)
        {
            pose = default;
            fov = 0f;
            float turn = PlayerDelay(companion);
            bool player = second >= turn;
            if (player) second -= turn;
            foreach (Cut cut in cuts)
                if (cut.pose && cut.player == player && second >= cut.second)
                {
                    pose = new Pose(cut.pose.position, cut.pose.rotation);
                    fov = cut.fov;
                }
            return fov > 0f;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>For the stand-in ladder of the tests: rungs and roof only. It is there to be refused.</summary>
        internal void Fill(Transform low, Transform high, Transform roof, Transform door, RescueLadder real)
        {
            lowestRung = low;
            highestRung = high;
            foot = roof;
            sill = door;
            aircraft = real.aircraft;
            connections = real.connections;
            roots = real.roots;
        }
#endif
    }
}
