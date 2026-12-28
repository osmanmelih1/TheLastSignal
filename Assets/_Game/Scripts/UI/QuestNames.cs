namespace TheLastSignal.UI
{
    /// <summary>
    /// What the player reads for the ids in the inventory. The ids themselves belong to objectives, doors and saves and
    /// never change. Some of them are not things but remembered progress, such as a panel that is switched on: those are
    /// announced once and never listed as carried.
    /// </summary>
    internal static class QuestNames
    {
        /// <summary>True for something the player really carries. Remembered progress has a chapter prefix (fh_, aw_).</summary>
        public static bool IsCarried(string id) => !id.Contains("_");

        /// <summary>The line shown at the moment an id is added.</summary>
        public static string Announce(string id) => id switch
        {
            "fh_panel_online" => "POWER ON   ·   B1 UNLOCKED",
            _ => IsCarried(id) ? $"{NameOf(id)} ACQUIRED" : NameOf(id)
        };

        /// <summary>Plain words, also for an id nobody has named yet: no underscores and no chapter prefix.</summary>
        public static string NameOf(string id)
        {
            string words = id.Trim();
            int prefix = words.IndexOf('_');
            if (prefix is 2) words = words.Substring(prefix + 1);
            return words.Replace('_', ' ').ToUpperInvariant();
        }
    }
}
