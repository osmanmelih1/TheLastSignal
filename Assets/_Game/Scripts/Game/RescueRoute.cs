using System.Collections.Generic;
using TheLastSignal.Cinematics;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>
    /// The delivered way of both people from the roof to their seats, measured from the aircraft: which clip, how often, from
    /// where to where. The clips play in place; these tables move the bodies.
    /// </summary>
    internal sealed class RescueRoute
    {
        internal struct Moment
        {
            public Pose Local;
            public string Clip;
            public float Second, Blend;
            public bool Loops;
            /// <summary>Rounds of the clip so far. On the rungs one round is a fixed height.</summary>
            public float Rounds;
            public LadderStage Stage;
        }

        internal struct Leg
        {
            public string Clip;
            public float Start, Clock, Length, Blend;
            public Pose From, To;
            public bool Loops;
            public LadderStage Stage;
            public float End => Start + Length;
        }

        private readonly Dictionary<string, List<Leg>> legs = new();
        private readonly RootWays ways;

        internal RescueRoute(TextAsset connections, TextAsset roots)
        {
            ways = new RootWays(roots);
            var table = new CinematicTable(connections);
            for (int i = 0; i < table.Count; i++)
            {
                string who = table.Text(i, "karakter"), clip = table.Text(i, "klip");
                if (!legs.TryGetValue(who, out List<Leg> list)) legs[who] = list = new List<Leg>();
                float clock = table.Number(i, "klip_sn"), times = table.Number(i, "tekrar"); // the seat says "loop": no number
                list.Add(new Leg
                {
                    Clip = clip, Clock = clock, Length = clock * Mathf.Max(1f, times), Loops = times != 1f, Blend = table.Number(i, "gecis_sn"),
                    Start = list.Count > 0 ? list[^1].End : 0f, Stage = StageOf(clip),
                    From = new Pose(table.Vector(i, "bas_yerel_x", "bas_yerel_y", "bas_yerel_z"), Quaternion.Euler(0f, table.Number(i, "bas_yerel_yon"), 0f)),
                    To = new Pose(table.Vector(i, "son_yerel_x", "son_yerel_y", "son_yerel_z"), Quaternion.Euler(0f, table.Number(i, "son_yerel_yon"), 0f))
                });
            }
        }

        private static LadderStage StageOf(string clip) =>
            clip.EndsWith("_Approach") ? LadderStage.Wait
            : clip.EndsWith("_Grab") || clip.EndsWith("_Mount") ? LadderStage.Mount
            : clip.EndsWith("Climb") ? LadderStage.Climb
            : clip.EndsWith("_TopOut") ? LadderStage.TopOut
            : clip.EndsWith("_Enter") || clip.EndsWith("_Move") ? LadderStage.Enter
            : LadderStage.Seated;

        internal bool IsComplete => Of(CinematicStage.Morgan).Count > 5 && Of(CinematicStage.Tony).Count > 5;
        internal List<Leg> Of(string who) => legs.TryGetValue(who, out List<Leg> list) ? list : legs[who] = new List<Leg>();
        /// <summary>From the first clip until the seat is taken.</summary>
        internal float Seconds(string who) => Of(who)[^1].Start;
        internal float StartOf(string who, LadderStage stage) => Of(who).Find(leg => leg.Stage == stage).Start;
        internal Pose First(string who) => Of(who)[0].From;
        internal Pose Seat(string who) => Of(who)[^1].To;

        internal Moment Sample(string who, float second)
        {
            List<Leg> list = Of(who);
            int i = 0;
            while (i + 1 < list.Count && second >= list[i].End) i++;
            Leg leg = list[i];
            float into = Mathf.Max(0f, second - leg.Start), t = Mathf.Clamp01(into / leg.Length);
            var now = new Moment { Clip = leg.Clip, Second = into, Blend = leg.Blend, Loops = leg.Loops, Rounds = into / leg.Clock, Stage = leg.Stage };
            if (ways.Has(leg.Clip, who)) now.Local = ways.Move(leg.Clip, who, leg.From, into);
            else if (leg.Stage == LadderStage.Wait) now.Local = new Pose(Vector3.Lerp(leg.From.position, leg.To.position, Arrive(t, leg)), leg.To.rotation);
            else if (leg.Stage == LadderStage.Mount) now.Local = Mount(leg, t);
            else now.Local = new Pose(Vector3.Lerp(leg.From.position, leg.To.position, t), Quaternion.Slerp(leg.From.rotation, leg.To.rotation, t));
            return now;
        }

        // Comes in at walking pace and stands at the end.
        private static float Arrive(float t, Leg leg)
        {
            float way = Vector3.Distance(leg.From.position, leg.To.position), pace = way > 0.01f ? 1.2f * leg.Length / way : 1f;
            return (3f * t * t - 2f * t * t * t) + pace * (t * t * t - 2f * t * t + t);
        }

        // To the ladder first, then up to the lowest rung.
        private static Pose Mount(Leg leg, float t)
        {
            float near = Mathf.SmoothStep(0f, 1f, t * 1.6f), up = Mathf.SmoothStep(0f, 1f, t * 2f - 1f);
            Vector3 at = Vector3.Lerp(leg.From.position, leg.To.position, near);
            at.y = Mathf.Lerp(leg.From.position.y, leg.To.position.y, up);
            return new Pose(at, Quaternion.Slerp(leg.From.rotation, leg.To.rotation, near));
        }
    }
}
