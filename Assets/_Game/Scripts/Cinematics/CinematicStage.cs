using System.Collections.Generic;
using TheLastSignal.Companion;
using TheLastSignal.Story;
using UnityEngine;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Plays a reel with the two people of the running game: one clock moves bodies, faces, lips, camera, light, sound and
    /// text, so nothing can run apart. It knows no gameplay. <see cref="OpeningCinematic"/> and the evacuation own it.
    /// </summary>
    internal sealed class CinematicStage
    {
        internal const string Tony = "Tony", Morgan = "Morgan";
        // The notebook hangs on this node. Only the clips of the cinematics move it, so it goes back to its place afterwards.
        internal static readonly Vector3 GripPlace = new(-0.047324f, 0.118481f, 0.000095f);
        internal static readonly Quaternion GripTurn = new(-0.638822f, -0.638823f, 0.303161f, 0.303160f);

        private readonly CinematicReel reel;
        private readonly Transform aircraft;
        private readonly CameraTrack track;
        private readonly RootWays ways;
        private readonly List<(string shot, float start)> shots;
        private readonly CinematicTable closing;
        private readonly CinematicLook look;
        private readonly CinematicScore score;
        private StagedClips tony, morgan;
        private CompanionController companion;
        private Transform tonyHead, morganHead;
        private int faceLayer, lipLayer;

        internal CinematicScore Score => score;
        internal CinematicLook Look => look;
        internal string Shot { get; private set; }

        internal CinematicStage(CinematicReel reel, Transform aircraft, Transform interfaceRoot, float stops, VoicePriority priority)
        {
            this.reel = reel;
            this.aircraft = aircraft;
            track = new CameraTrack(reel.CameraTable);
            ways = new RootWays(reel.Movement);
            shots = track.Shots();
            closing = reel.Closing ? new CinematicTable(reel.Closing) : null;
            look = new CinematicLook(reel, aircraft, stops);
            score = CinematicScore.Create(reel, interfaceRoot, priority);
        }

        internal void Cast(StagedClips player, CompanionController companion)
        {
            tony = player;
            this.companion = companion;
            morgan = companion ? companion.Perform(true) : null;
            tonyHead = tony?.Model.GetBoneTransform(HumanBodyBones.Head);
            morganHead = morgan?.Model.GetBoneTransform(HumanBodyBones.Head);
            faceLayer = morgan?.Layer("Face") ?? -1;
            lipLayer = morgan?.Layer("Lips") ?? -1;
        }

        internal bool Begin() => score.Begin();

        private (string shot, float start) ShotAt(float second)
        {
            int i = shots.Count - 1;
            while (i > 0 && second < shots[i].start - 0.0002f) i--;
            return shots[i];
        }

        /// <summary>Where a body stands, in the space of the aircraft when the reel plays aboard.</summary>
        internal Pose Root(string who, float second)
        {
            (string shot, float start) = ShotAt(second);
            ways.TryShot(shot, who, second - start, out Pose pose);
            return aircraft ? new Pose(aircraft.TransformPoint(pose.position), aircraft.rotation * pose.rotation) : pose;
        }

        /// <summary>Bodies, face, lips, sound, text and light of this second. Call it before the Animators are evaluated.</summary>
        internal void Act(float second)
        {
            (string shot, float start) = ShotAt(second);
            Shot = shot;
            tony?.Show(0, reel.PlayerStates + shot, second - start);
            if (morgan != null)
            {
                morgan.Show(0, reel.CompanionStates + shot, second - start);
                morgan.Show(faceLayer, reel.FaceState, second);
                if (score.Lips(second, out string mouth, out float since)) morgan.Show(lipLayer, mouth, since);
                else morgan.Show(lipLayer, "Lip_Silent", 0f, false, 0.05f);
            }
            score.Tick(second);
            look.Show(second, track.Sample(second), true);
        }

        /// <summary>The camera of this second. After the aircraft and the bodies have moved.</summary>
        internal void Film(Camera view, float second)
        {
            CameraFrame frame = track.Sample(second);
            Vector3 at = frame.Position;
            Quaternion turn = frame.Rotation;
            if (frame.Aboard && aircraft)
            {
                at = aircraft.TransformPoint(at);
                turn = aircraft.rotation * turn;
            }
            else if (closing != null && aircraft && second >= closing.Number(0, "t")) Closing(second, ref at, ref turn, ref frame.Fov);
            view.transform.SetPositionAndRotation(at, turn);
            view.fieldOfView = frame.Fov;
            look.Sharpen(frame.Shot, view.transform, who => who == Tony ? tonyHead : morganHead);
        }

        private void Closing(float second, ref Vector3 at, ref Quaternion turn, ref float fov)
        {
            int i = 0;
            while (i + 2 < closing.Count && closing.Number(i + 1, "t") <= second) i++;
            float t = Mathf.InverseLerp(closing.Number(i, "t"), closing.Number(i + 1, "t"), second);
            Vector3 Offset(int row) => closing.Vector(row, "helikoptere_gore_x", "y", "z");
            at = aircraft.position + Vector3.Lerp(Offset(i), Offset(i + 1), t);
            turn = Quaternion.Euler(closing.Number(i, "pitch"), closing.Number(i, "yaw"), closing.Number(i, "roll"));
            fov = closing.Number(i, "fov", fov);
        }

        /// <summary>Gives her back: neutral face, closed mouth, nothing in the hands.</summary>
        internal void Dismiss(float blend)
        {
            if (companion) companion.Perform(false, blend);
            morgan = null;
            tony = null;
        }

        internal void Dispose()
        {
            Dismiss(0f);
            look.Dispose();
            if (score) Object.Destroy(score.gameObject);
        }
    }
}
