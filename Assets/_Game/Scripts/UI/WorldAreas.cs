using UnityEngine;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Names of the places in the shared world. The boxes follow the measured rooms and streets of the delivered world
    /// layout; the first match counts, so the smaller place stands before the larger one around it.
    /// Players never see them: they serve the developer panel and the automated tests.
    /// </summary>
    public static class WorldAreas
    {
        private readonly struct Area
        {
            public readonly string Chapter, Name;
            private readonly float left, right, back, front, floor, ceiling;

            public Area(string chapter, string name, float left, float right, float back, float front,
                float floor = -100f, float ceiling = 200f)
            {
                (Chapter, Name) = (chapter, name);
                (this.left, this.right, this.back, this.front) = (left, right, back, front);
                (this.floor, this.ceiling) = (floor, ceiling);
            }

            public bool Holds(Vector3 p) =>
                p.x >= left && p.x <= right && p.z >= back && p.z <= front && p.y >= floor && p.y < ceiling;
        }

        private static readonly Area[] All =
        {
            new("ForgottenCity", "FREIGHT DEPOT", -48f, -14f, -186f, -94f),
            new("ForgottenCity", "SHIPPING YARD", -21f, 26f, -187f, -89f),
            new("ForgottenCity", "WOODLAND ROAD", -200f, 100f, -400f, -176f),
            new("ForgottenCity", "MARKET", -31f, -14f, -77f, -30f),
            new("ForgottenCity", "HOSPITAL SQUARE", -23f, 31f, -34f, 12f),
            new("ForgottenCity", "BOULEVARD", -14f, 22f, -88f, -34f),
            new("ForgottenCity", "MOTOR POOL", 22f, 32f, -89f, -26f),
            new("ForgottenCity", "PARKING LOT", 32f, 98f, -91f, -18f),
            new("ForgottenCity", "RESIDENTIAL STREETS", -106f, -29f, -78f, 14f),
            new("SilentHospital", "HOSPITAL  ·  BASEMENT", -200f, 200f, -200f, 200f, -100f, 3f),
            new("SilentHospital", "HOSPITAL  ·  GROUND FLOOR", -200f, 200f, -200f, 200f, 3f, 7.2f),
            new("SilentHospital", "HOSPITAL  ·  UPPER FLOOR", -200f, 200f, -200f, 200f, 7.2f),
            new("Awakening", "EAST STAIRWELL", 9f, 23f, 41f, 59f, 2.5f),
            new("Awakening", "EAST STAIRWELL", 9f, 14f, 41f, 59f),
            new("Awakening", "GENERATOR ROOM", -47f, -34f, 2f, 11f),
            new("Awakening", "TECHNICAL WING", -48f, -18f, 2f, 34f),
            new("Awakening", "MAINTENANCE", -18f, -7f, 14f, 35f),
            new("Awakening", "TURBINE HALL", -7f, 13f, 14f, 35f),
            new("Awakening", "POWER DISTRIBUTION", 13f, 24f, 14f, 35f),
            new("Awakening", "PUMP ROOM", -4f, 21f, 2f, 14f),
            new("Awakening", "SERVICE ACCESS", 13f, 26f, 35f, 46f),
            new("LastSignal", "EAST STAIRWELL", 15f, 23f, 41f, 59f),
            new("LastSignal", "HOSPITAL ROOF", -200f, 200f, -200f, 200f)
        };

        /// <summary>Name of the place, or null between named places.</summary>
        public static string At(string chapter, Vector3 position)
        {
            foreach (Area area in All)
                if (area.Chapter == chapter && area.Holds(position))
                    return area.Name;
            return null;
        }
    }
}
