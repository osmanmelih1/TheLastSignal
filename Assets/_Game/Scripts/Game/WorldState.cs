using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Remembers taken pickups, opened storage parts and doors, activated switches and fallen enemies per chapter, so a
    /// chapter that is loaded again keeps them.
    /// Changes made while playing a chapter are pending; leaving the chapter through its exit commits them.
    /// A restart, death reload or any other full (single) scene load drops the pending changes, matching the
    /// player state that <see cref="ChapterCarryOver"/> restores at chapter entry, so loot is never lost or
    /// duplicated. A new game clears everything. Lives only for one play session.
    /// </summary>
    public static class WorldState
    {
        private static readonly HashSet<string> committed = new();
        private static readonly HashSet<string> pending = new();
        private static readonly HashSet<string> pendingClosed = new();

        public static int CommittedCount => committed.Count;
        public static int PendingCount => pending.Count + pendingClosed.Count;

        /// <summary>Stable id of a scene object: scene name and sibling-index path.</summary>
        public static string KeyOf(Component component)
        {
            Transform t = component.transform;
            var sb = new StringBuilder();
            while (t)
            {
                sb.Insert(0, "/" + t.GetSiblingIndex() + ":" + t.name);
                t = t.parent;
            }
            return component.gameObject.scene.name + sb + "#" + component.GetType().Name;
        }

        /// <summary>
        /// Key of a machine that reports an objective event, such as the generator. It does not depend on where the object
        /// stands, so another chapter can ask for it while the machine's own scene is asleep or not loaded.
        /// </summary>
        public static string KeyOfEvent(string sceneName, string eventId) => sceneName + "/event:" + eventId;

        public static bool IsSet(string key) =>
            key != null && !pendingClosed.Contains(key) && (pending.Contains(key) || committed.Contains(key));

        public static void Set(string key, bool value)
        {
            if (key == null)
                return;
            if (value)
            {
                pendingClosed.Remove(key);
                pending.Add(key);
            }
            else
            {
                pending.Remove(key);
                if (committed.Contains(key))
                    pendingClosed.Add(key);
            }
        }

        /// <summary>Keeps this chapter's pending changes for good. Called when the player leaves through the exit.</summary>
        public static void Commit(string sceneName)
        {
            string prefix = sceneName + "/";
            pending.RemoveWhere(k =>
            {
                if (!k.StartsWith(prefix)) return false;
                committed.Add(k);
                return true;
            });
            pendingClosed.RemoveWhere(k =>
            {
                if (!k.StartsWith(prefix)) return false;
                committed.Remove(k);
                return true;
            });
        }

        /// <summary>
        /// Keeps every pending change of every chapter. The player may have gone back into older chapters before walking
        /// on, and the checkpoint stored with this call already holds what was taken there.
        /// </summary>
        public static void CommitAll()
        {
            committed.UnionWith(pending);
            committed.ExceptWith(pendingClosed);
            DiscardUncommitted();
        }

        public static void DiscardUncommitted()
        {
            pending.Clear();
            pendingClosed.Clear();
        }

        public static void Clear()
        {
            committed.Clear();
            DiscardUncommitted();
        }

        // A full scene load (restart, menu, test setup) returns every chapter to its committed state.
        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
                DiscardUncommitted();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Clear();
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }
    }
}
