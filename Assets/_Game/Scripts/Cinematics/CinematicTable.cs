using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TheLastSignal.Cinematics
{
    /// <summary>A delivered table: one header line, columns parted by semicolons, numbers with a point.</summary>
    internal sealed class CinematicTable
    {
        private readonly Dictionary<string, int> columns = new();
        private readonly List<string[]> rows = new();

        internal int Count => rows.Count;

        internal CinematicTable(TextAsset file)
        {
            if (!file) return;
            string[] lines = file.text.TrimStart('\uFEFF').Split('\n');
            string[] head = lines[0].TrimEnd('\r').Split(';');
            for (int i = 0; i < head.Length; i++) columns[head[i].Trim()] = i;
            for (int i = 1; i < lines.Length; i++)
                if (!string.IsNullOrWhiteSpace(lines[i])) rows.Add(lines[i].TrimEnd('\r').Split(';'));
        }

        internal bool Has(string column) => columns.ContainsKey(column);

        internal string Text(int row, string column) =>
            columns.TryGetValue(column, out int i) && i < rows[row].Length ? rows[row][i].Trim() : "";

        internal float Number(int row, string column, float otherwise = 0f) =>
            float.TryParse(Text(row, column), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : otherwise;

        internal Vector3 Vector(int row, string x, string y, string z) => new(Number(row, x), Number(row, y), Number(row, z));
    }

    /// <summary>One picture of the delivered camera.</summary>
    internal struct CameraFrame
    {
        public float Time, Fov, FocalLength, Focus, Aperture, ShadowLift, Exposure;
        public string Shot;
        /// <summary>The pose is measured from the aircraft, not from the world.</summary>
        public bool Aboard;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>The camera at 30 pictures a second. Between two pictures of one shot it moves on a line, never across a cut.</summary>
    internal sealed class CameraTrack
    {
        private readonly CameraFrame[] frames;

        internal CameraTrack(TextAsset file)
        {
            var table = new CinematicTable(file);
            frames = new CameraFrame[table.Count];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = new CameraFrame
                {
                    Time = table.Number(i, "t"), Shot = table.Text(i, "shot"), Aboard = table.Text(i, "uzay") == "Aircraft",
                    Position = table.Vector(i, "x", "y", "z"),
                    Rotation = Quaternion.Euler(table.Number(i, "pitch"), table.Number(i, "yaw"), table.Number(i, "roll")),
                    Fov = table.Number(i, "fov"), FocalLength = table.Number(i, "odak_uzunlugu_mm"), Focus = table.Number(i, "odak_m"),
                    Aperture = table.Number(i, "diyafram"), ShadowLift = table.Number(i, "golge_acma"), Exposure = table.Number(i, "pozlama_ek")
                };
        }

        internal bool IsEmpty => frames.Length == 0;
        internal float Length => IsEmpty ? 0f : frames[^1].Time;

        internal CameraFrame Sample(float second)
        {
            int low = 0, high = frames.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                // The tables round to a tenth of a millisecond.
                if (frames[middle].Time <= second + 0.0002f) low = middle;
                else high = middle - 1;
            }
            CameraFrame a = frames[low];
            // The last picture of a shot lasts until the cut: the movement goes on, or it would stop just before every cut.
            bool last = low + 1 >= frames.Length || frames[low + 1].Shot != a.Shot;
            if (last && (low == 0 || frames[low - 1].Shot != a.Shot || low + 1 >= frames.Length)) return a;
            CameraFrame b = last ? a : frames[low + 1];
            if (last) a = frames[low - 1];
            if (b.Time <= a.Time) return a;
            float t = Mathf.Clamp((second - a.Time) / (b.Time - a.Time), 0f, 2f);
            a.Position = Vector3.LerpUnclamped(a.Position, b.Position, t);
            a.Rotation = Quaternion.SlerpUnclamped(a.Rotation, b.Rotation, t);
            a.Fov = Mathf.LerpUnclamped(a.Fov, b.Fov, t);
            a.FocalLength = Mathf.Lerp(a.FocalLength, b.FocalLength, t);
            a.ShadowLift = Mathf.Lerp(a.ShadowLift, b.ShadowLift, t);
            a.Exposure = Mathf.Lerp(a.Exposure, b.Exposure, t);
            return a;
        }

        /// <summary>The shots in their order, each with its first second.</summary>
        internal List<(string shot, float start)> Shots()
        {
            var shots = new List<(string, float)>();
            foreach (CameraFrame frame in frames)
                if (shots.Count == 0 || shots[^1].Item1 != frame.Shot) shots.Add((frame.Shot, frame.Time));
            return shots;
        }
    }

    /// <summary>
    /// How far a body has moved in a clip: ahead, to the right and up in the heading the clip starts with, and the turn.
    /// The clips play in place, so these ways and nothing else move the body.
    /// </summary>
    internal sealed class RootWays
    {
        private struct Step
        {
            public float Second, Turn;
            public Vector3 Way;
        }

        private sealed class Track
        {
            public readonly List<Step> Steps = new();
            public Pose Start;
        }

        private readonly Dictionary<(string, string), Track> tracks = new();

        internal RootWays(TextAsset file)
        {
            var table = new CinematicTable(file);
            string name = table.Has("klip") ? "klip" : "cekim";
            for (int i = 0; i < table.Count; i++)
            {
                var key = (table.Text(i, name), table.Text(i, "karakter"));
                if (!tracks.TryGetValue(key, out Track track))
                {
                    tracks[key] = track = new Track();
                    if (table.Has("baslangic_x"))
                        track.Start = new Pose(table.Vector(i, "baslangic_x", "baslangic_y", "baslangic_z"),
                            Quaternion.Euler(0f, table.Number(i, "baslangic_yaw"), 0f));
                }
                track.Steps.Add(new Step
                {
                    Second = table.Number(i, "sn"), Turn = table.Number(i, "donus_derece"),
                    Way = table.Vector(i, "saga_m", "yukari_m", "ileri_m")
                });
            }
        }

        internal bool Has(string clip, string who) => tracks.ContainsKey((clip, who));

        /// <summary>The pose in a shot, from the start the table gives.</summary>
        internal bool TryShot(string shot, string who, float second, out Pose pose)
        {
            pose = default;
            if (!tracks.TryGetValue((shot, who), out Track track)) return false;
            pose = Along(track, track.Start, second);
            return true;
        }

        internal Pose Move(string clip, string who, Pose start, float second) =>
            tracks.TryGetValue((clip, who), out Track track) ? Along(track, start, second) : start;

        private static Pose Along(Track track, Pose start, float second)
        {
            List<Step> steps = track.Steps;
            int i = 0;
            while (i + 1 < steps.Count && steps[i + 1].Second <= second) i++;
            Step a = steps[i], b = steps[Mathf.Min(i + 1, steps.Count - 1)];
            float t = b.Second > a.Second ? Mathf.Clamp01((second - a.Second) / (b.Second - a.Second)) : 0f;
            return new Pose(start.position + start.rotation * Vector3.Lerp(a.Way, b.Way, t),
                start.rotation * Quaternion.Euler(0f, Mathf.Lerp(a.Turn, b.Turn, t), 0f));
        }
    }
}
