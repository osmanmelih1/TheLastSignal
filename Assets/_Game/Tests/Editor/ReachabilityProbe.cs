using System.Collections.Generic;
using System.Text;
using TheLastSignal.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Tests.EditorTools
{
    /// <summary>
    /// Editor-only, read-only level QA (OVERNIGHT-PRODUCTION-01). Flood-fills the surfaces a player capsule can stand
    /// on from a start point, using walk steps, 1.5 m jump-ups and 1 m gap jumps, with doors treated as open.
    /// Reports reachable surfaces that are off the NavMesh and more than 1.2 m above it (safe perches NPCs cannot
    /// reach) and reachable surfaces outside the given playable bounds (out-of-map escapes).
    /// </summary>
    public static class ReachabilityProbe
    {
        private const int Ground = ~((1 << 2) | (1 << 6) | (1 << 7) | (1 << 10));
        private const int Solid = ~((1 << 6) | (1 << 7) | (1 << 10));

        public struct Result
        {
            public string Report;
            public List<Vector3> Perches;
            public List<Collider> PerchColliders;
            public List<Vector3> Outside;
            public List<Vector3> Entries;
            public List<Vector3> Nodes;
            public int[] Parent;
            public bool[] Seen;

            public string PathTo(Vector3 target)
            {
                int bestIdx = -1; float best = 4f;
                for (int n = 0; n < Nodes.Count; n++) { if (!Seen[n]) continue; float d = (Nodes[n] - target).sqrMagnitude; if (d < best) { best = d; bestIdx = n; } }
                if (bestIdx < 0) return "unreached";
                var sb = new StringBuilder(); int c = bestIdx, prev = -1;
                while (c >= 0) { if (prev < 0 || Mathf.Abs(Nodes[c].y - Nodes[prev].y) > 0.25f) sb.Insert(0, Nodes[c].ToString("F1") + " "); prev = c; c = Parent[c]; }
                return sb.ToString();
            }
        }

        public static Result Run(Vector3 min, Vector3 max, Vector3 start, Bounds[] playable, float cell = 0.5f)
        {
            var doors = new List<Collider>();
            foreach (Door door in Object.FindObjectsByType<Door>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (Collider c in door.GetComponentsInChildren<Collider>())
                    if (c.enabled) { c.enabled = false; doors.Add(c); }
            Physics.SyncTransforms();
            try { return Flood(min, max, start, playable, cell); }
            finally { foreach (Collider c in doors) c.enabled = true; Physics.SyncTransforms(); }
        }

        private static Result Flood(Vector3 min, Vector3 max, Vector3 start, Bounds[] playable, float cell)
        {
            int nx = (int)((max.x - min.x) / cell) + 1, nz = (int)((max.z - min.z) / cell) + 1;
            var nodes = new List<Vector3>();
            var cols = new List<Collider>();
            var grid = new Dictionary<long, List<int>>();
            float span = max.y - min.y;
            for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                var o = new Vector3(min.x + i * cell, max.y, min.z + k * cell);
                foreach (RaycastHit h in Physics.RaycastAll(o, Vector3.down, span, Ground, QueryTriggerInteraction.Ignore))
                {
                    if (h.normal.y < 0.7f) continue;
                    Vector3 p = h.point;
                    if (Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 0.95f, 0.33f, Solid,
                            QueryTriggerInteraction.Ignore)) continue;
                    long key = (long)i * 100000 + k;
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                    list.Add(nodes.Count);
                    nodes.Add(p);
                    cols.Add(h.collider);
                }
            }

            int startIdx = -1;
            float best = 9f;
            for (int n = 0; n < nodes.Count; n++)
            {
                float d = (nodes[n] - start).sqrMagnitude;
                if (d < best) { best = d; startIdx = n; }
            }
            var result = new Result { Perches = new List<Vector3>(), PerchColliders = new List<Collider>(), Outside = new List<Vector3>(), Entries = new List<Vector3>() };
            if (startIdx < 0) { result.Report = "no start node, nodes=" + nodes.Count; return result; }

            var seen = new bool[nodes.Count];
            var parent = new int[nodes.Count];
            parent[startIdx] = -1;
            var queue = new Queue<int>();
            queue.Enqueue(startIdx);
            seen[startIdx] = true;
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1, 2, -2, 0, 0 };
            int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1, 0, 0, 2, -2 };
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                Vector3 pa = nodes[a];
                int ia = Mathf.RoundToInt((pa.x - min.x) / cell), ka = Mathf.RoundToInt((pa.z - min.z) / cell);
                for (int d = 0; d < dx.Length; d++)
                {
                    if (!grid.TryGetValue((long)(ia + dx[d]) * 100000 + (ka + dz[d]), out var list)) continue;
                    foreach (int b in list)
                    {
                        if (seen[b]) continue;
                        Vector3 pb = nodes[b];
                        float dy = pb.y - pa.y;
                        bool far = d >= 8;
                        if (dy > 1.5f || (far && dy > 0.5f)) continue;
                        float top = Mathf.Max(pa.y, pb.y) + (dy > 0.4f || far ? 1.25f : 0.05f);
                        // A drop must not pass through a floor or ceiling between the two surfaces.
                        if (dy < -0.3f && Physics.Raycast(pb + Vector3.up * 0.1f, Vector3.up, -dy + 0.3f, Solid,
                                QueryTriggerInteraction.Ignore)) continue;
                        // The jump arc must clear the space above the take-off point (no jumping through a ceiling).
                        if (top > pa.y + 0.1f && Physics.SphereCast(pa + Vector3.up * 0.4f, 0.3f, Vector3.up,
                                out _, top + 0.9f - pa.y - 0.4f, Solid, QueryTriggerInteraction.Ignore)) continue;
                        var mid = new Vector3((pa.x + pb.x) * 0.5f, top, (pa.z + pb.z) * 0.5f);
                        if (Physics.CheckCapsule(mid + Vector3.up * 0.4f, mid + Vector3.up * 0.9f, 0.3f, Solid,
                                QueryTriggerInteraction.Ignore)) continue;
                        seen[b] = true;
                        parent[b] = a;
                        queue.Enqueue(b);
                    }
                }
            }

            result.Nodes = nodes; result.Parent = parent; result.Seen = seen;
            var bad = new bool[nodes.Count];
            int reach = 0;
            float maxY = float.MinValue;
            var perch = new Dictionary<Collider, int>();
            var outside = new Dictionary<string, int>();
            var outsidePos = new Dictionary<string, Vector3>();
            for (int n = 0; n < nodes.Count; n++)
            {
                if (!seen[n]) continue;
                reach++;
                Vector3 p = nodes[n];
                maxY = Mathf.Max(maxY, p.y);
                bool inside = false;
                foreach (Bounds b in playable) if (b.Contains(p)) { inside = true; break; }
                if (!inside)
                {
                    string name = Path(cols[n].transform);
                    if (!outside.ContainsKey(name)) { outside[name] = 0; outsidePos[name] = p; }
                    outside[name]++;
                    result.Outside.Add(p);
                    bad[n] = true;
                    continue;
                }
                bool onNav = NavMesh.SamplePosition(p, out NavMeshHit nh, 0.7f, NavMesh.AllAreas) &&
                             Mathf.Abs(nh.position.y - p.y) < 0.5f;
                if (onNav) continue;
                if (!NavMesh.SamplePosition(p + Vector3.down * 1.5f, out NavMeshHit lo, 3f, NavMesh.AllAreas)) continue;
                if (p.y - lo.position.y <= 1.2f) continue;
                if (!perch.ContainsKey(cols[n])) { perch[cols[n]] = 0; result.PerchColliders.Add(cols[n]); }
                perch[cols[n]]++;
                result.Perches.Add(p);
                bad[n] = true;
            }
            var entryKeys = new HashSet<long>();
            for (int n = 0; n < nodes.Count; n++)
            {
                if (!seen[n] || !bad[n] || parent[n] < 0 || bad[parent[n]]) continue;
                Vector3 e = nodes[parent[n]];
                long key = ((long)Mathf.RoundToInt(e.x) * 1000 + Mathf.RoundToInt(e.z)) * 100 + Mathf.RoundToInt(e.y);
                if (entryKeys.Add(key)) result.Entries.Add(e);
            }

            var sb = new StringBuilder();
            sb.AppendLine($"nodes={nodes.Count} reachable={reach} maxY={maxY:F2} start={nodes[startIdx]}");
            sb.AppendLine($"PERCH colliders={perch.Count} cells={result.Perches.Count}");
            foreach (var kv in perch)
                sb.AppendLine($"  {Path(kv.Key.transform)} x{kv.Value} top={kv.Key.bounds.max.y:F2} c={kv.Key.bounds.center}");
            sb.AppendLine($"OUTSIDE cells={result.Outside.Count}");
            foreach (var kv in outside) sb.AppendLine($"  {kv.Key} x{kv.Value} at {outsidePos[kv.Key]}");
            sb.AppendLine($"ENTRIES (legit node -> bad node) {result.Entries.Count}");
            foreach (Vector3 e in result.Entries) sb.AppendLine($"  {e.x:F1},{e.y:F2},{e.z:F1}");
            result.Report = sb.ToString();
            return result;
        }

        /// <summary>
        /// Adds invisible no-stand volumes (layer Ignore Raycast, ignored by NavMesh, camera, sight and shots) on top
        /// of the given colliders, from their top up by <paramref name="height"/>. Undo-registered; caller saves.
        /// </summary>
        public static string AddGuards(IEnumerable<Collider> colliders, float height, string rootName, float inset = 0f)
        {
            GameObject root = GameObject.Find(rootName) ?? new GameObject(rootName);
            UnityEditor.Undo.RegisterCreatedObjectUndo(root, "guards");
            var sb = new StringBuilder();
            foreach (Collider c in colliders)
            {
                if (!c) continue;
                Bounds b = c.bounds;
                var go = new GameObject("NoStand " + c.name) { layer = 2 };
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(b.center.x, b.max.y + height * 0.5f + 0.01f, b.center.z);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(Mathf.Max(0.1f, b.size.x - inset * 2f), height, Mathf.Max(0.1f, b.size.z - inset * 2f));
                var mod = go.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
                mod.ignoreFromBuild = true;
                sb.AppendLine($"{go.name} {go.transform.position} {box.size}");
            }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
            Physics.SyncTransforms();
            return sb.ToString();
        }

        public static string Path(Transform t)
        {
            string s = t.name;
            for (int i = 0; i < 2 && t.parent; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
