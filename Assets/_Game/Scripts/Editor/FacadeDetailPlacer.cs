using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// MAP-03-VISUAL-01 editor tool. Dresses every active TLS04 Apartment, Corner and Retail shell in the open
    /// scene with BLENDER-06 facade details (windows, doors, storefronts, shutters, sills, cornices, downpipes,
    /// AC units, sign brackets, fire escapes), using the measured BLENDER-04 apertures in TLS04_Apertures.csv.
    /// Output goes under one root object, so it can be disabled or deleted as a unit. Idempotent: an existing
    /// root with the same name is replaced. Seeded, so the same scene gives the same result. Adds no colliders.
    /// Faces whose openings are covered by a neighbouring collider within 2.5 m are skipped.
    /// </summary>
    public static class FacadeDetailPlacer
    {
        public const string RootName = "MAP03_FacadeDetail";
        private const string Kit = "Assets/_Game/Art/ArchitectureDetail/";
        private const string ShellFolder = "Assets/_Game/Art/Architecture/Prefabs/TLS04_";

        private struct Aperture
        {
            public string Face;
            public float Along, Offset, Bottom, Width, Height;
            public bool Door;
        }

        private sealed class Shell
        {
            public float Width, Top, Depth;
            public readonly List<Aperture> Apertures = new List<Aperture>();
        }

        private sealed class Context
        {
            public Transform Group;
            public Transform Building;
            public System.Random Rng;
            public Material Tint;
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        }

        public static string Place(Transform parent, int seed)
        {
            var shells = LoadTable();
            var old = parent.Find(RootName);
            if (old)
                Undo.DestroyObjectImmediate(old.gameObject);

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, RootName);
            root.transform.SetParent(parent, false);
            Physics.SyncTransforms();

            var tints = new[]
            {
                AssetDatabase.LoadAssetAtPath<Material>(Kit + "Materials/TLS06_Detail.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(Kit + "Materials/TLS06_Detail_Green.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(Kit + "Materials/TLS06_Detail_Umber.mat")
            };
            var report = new StringBuilder();
            var total = new Dictionary<string, int>();
            int skipped = 0, index = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (!source || !PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                    continue;
                string path = AssetDatabase.GetAssetPath(source);
                if (!path.StartsWith(ShellFolder))
                    continue;
                string kind = Path.GetFileNameWithoutExtension(path).Substring(6);
                if (!shells.TryGetValue(kind, out var shell))
                    continue;

                var group = new GameObject($"FD_{kind}_{index++:00}").transform;
                group.SetParent(root.transform, false);
                group.SetPositionAndRotation(t.position, t.rotation);
                group.localScale = t.lossyScale;
                Vector3 p = t.position;
                var ctx = new Context
                {
                    Group = group, Building = t,
                    Rng = new System.Random(seed ^ (Mathf.RoundToInt(p.x * 10) * 73856093) ^ (Mathf.RoundToInt(p.z * 10) * 19349663))
                };
                ctx.Tint = tints[ctx.Rng.Next(tints.Length)] ?? tints[0];
                skipped += Dress(kind, shell, ctx);
                foreach (var kv in ctx.Counts)
                    total[kv.Key] = total.TryGetValue(kv.Key, out int n) ? n + kv.Value : kv.Value;
                report.AppendLine($"{group.name} at {t.position} yaw {t.eulerAngles.y:0} scale {t.lossyScale} tint {ctx.Tint.name}: {Summary(ctx.Counts)}");
            }
            report.Insert(0, $"buildings {index}, hidden openings skipped {skipped}, placed {Summary(total)}\n");
            return report.ToString();
        }

        private static string Summary(Dictionary<string, int> counts)
        {
            var parts = new List<string>();
            int sum = 0;
            foreach (var kv in counts) { parts.Add($"{kv.Key.Replace("TLS06_", "")} {kv.Value}"); sum += kv.Value; }
            parts.Sort();
            return $"{sum} ({string.Join(", ", parts)})";
        }

        private static int Dress(string kind, Shell shell, Context ctx)
        {
            int skipped = 0;
            int floors = Mathf.RoundToInt(shell.Top / 3f);
            float escapeColumn = float.NaN;
            if ((kind == "Apartment" && ctx.Rng.NextDouble() < 0.7) || (kind == "Corner" && ctx.Rng.NextDouble() < 0.5))
                escapeColumn = FireEscape(shell, floors, ctx);

            bool signed = false;
            foreach (var a in shell.Apertures)
            {
                Local(shell, a.Face, a.Along, a.Offset, a.Bottom, out var pos, out float yaw, out var outward);
                if (!Visible(ctx, pos, outward, Mathf.Min(a.Height * 0.5f, 1f)))
                {
                    skipped++;
                    continue;
                }
                string prefab = Choose(kind, a, ctx.Rng);
                bool tinted = prefab.Contains("Window_") || prefab.Contains("Door_");
                Spawn(ctx, prefab, pos, yaw, tinted);

                bool upper = a.Bottom >= 2.5f;
                bool onEscape = a.Face == "Front" && !float.IsNaN(escapeColumn) && Mathf.Abs(a.Along - escapeColumn) < 2f;
                if (!a.Door && upper && !onEscape && a.Face != "Rear" && prefab.EndsWith("Intact") && ctx.Rng.NextDouble() < 0.14)
                    Spawn(ctx, "TLS06_AC_Unit", pos + Vector3.down * 0.72f, yaw, false);
                if (!signed && a.Door && a.Face == "Front" && (kind == "Retail" || (kind == "Corner" && ctx.Rng.NextDouble() < 0.5)))
                {
                    Local(shell, "Front", a.Along + a.Width * 0.5f + 0.45f, 0, 3.2f, out var sp, out float sy, out _);
                    Spawn(ctx, "TLS06_SignBracket", sp, sy, false);
                    signed = true;
                }
            }

            foreach (var face in new[] { "Front", "Left", "Right" })
            {
                float length = face == "Front" ? shell.Width : shell.Depth;
                Local(shell, face, length * 0.5f, 0, shell.Top - 0.5f, out var probe, out _, out var outward);
                if (!Visible(ctx, probe, outward, 0.2f))
                    continue;
                for (float s = 1.5f; s < length; s += 3f)
                {
                    Local(shell, face, s, 0, shell.Top - 0.10f, out var cp, out float cy, out _);
                    Spawn(ctx, "TLS06_Cornice_3m", cp, cy, false);
                }
                if (face == "Front" || ctx.Rng.NextDouble() < 0.5)
                    Downpipe(shell, face, ctx.Rng.NextDouble() < 0.5 ? 0.22f : length - 0.22f, ctx);
            }
            return skipped;
        }

        private static float FireEscape(Shell shell, int floors, Context ctx)
        {
            var columns = new List<float>();
            foreach (var a in shell.Apertures)
                if (a.Face == "Front" && a.Bottom > 2.5f && a.Bottom < 4f && a.Along > 2f && a.Along < shell.Width - 2f)
                    columns.Add(a.Along);
            if (columns.Count == 0)
                return float.NaN;
            float column = columns[ctx.Rng.Next(columns.Count)];
            Local(shell, "Front", column, 0, 3.5f, out var probe, out float yaw, out var outward);
            // Fire escapes only on facades facing a street wider than 6.5 m, not in narrow alleys.
            if (!Visible(ctx, probe, outward, 0f, 6.5f))
                return float.NaN;
            for (int floor = 1; floor < floors; floor++)
            {
                Local(shell, "Front", column, 0, floor * 3f, out var pos, out _, out _);
                Spawn(ctx, floor == 1 ? "TLS06_FireEscape_Base" : "TLS06_FireEscape_Floor", pos, yaw, false);
            }
            return column;
        }

        private static void Downpipe(Shell shell, string face, float along, Context ctx)
        {
            Local(shell, face, along, 0, 0, out var basePos, out float yaw, out var outward);
            if (!Visible(ctx, basePos, outward, 1f))
                return;
            Spawn(ctx, "TLS06_Downpipe_Shoe", basePos, yaw, false);
            float y = 0.4f, end = shell.Top - 0.6f;
            while (y < end - 0.05f)
            {
                var seg = Spawn(ctx, "TLS06_Downpipe_3m", basePos + Vector3.up * y, yaw, false);
                float len = Mathf.Min(3f, end - y);
                seg.localScale = new Vector3(1f, len / 3f, 1f);
                y += len;
            }
            Spawn(ctx, "TLS06_Downpipe_Head", basePos + Vector3.up * end, yaw, false);
        }

        private static string Choose(string kind, Aperture a, System.Random rng)
        {
            int w = Mathf.RoundToInt(a.Width * 1000), h = Mathf.RoundToInt(a.Height * 1000);
            bool ground = a.Bottom < 1f;
            if (a.Door)
            {
                if (w == 1000 && h == 2250) return "TLS06_Door_Rear";
                if (w == 1800) return kind == "Retail" && rng.NextDouble() < 0.5 ? "TLS06_Shutter_Door" : "TLS06_Door_Double";
                return "TLS06_Door_Apartment";
            }
            if (kind == "Retail" && ground && a.Face == "Front" && w == 1900)
                return rng.NextDouble() < 0.35 ? "TLS06_Shutter_Window" : "TLS06_Storefront_L";
            string size = w == 1900 ? "L" : h == 1875 ? "T" : "S";
            bool broken = rng.NextDouble() < (ground ? 0.28 : 0.14);
            return $"TLS06_Window_{size}_{(broken ? "Broken" : "Intact")}";
        }

        private static void Local(Shell s, string face, float along, float offset, float y, out Vector3 pos, out float yaw, out Vector3 outward)
        {
            switch (face)
            {
                case "Rear": pos = new Vector3(along, y, -s.Depth); yaw = 180; outward = Vector3.back; break;
                case "Right": pos = new Vector3(s.Width, y, -along); yaw = 90; outward = Vector3.right; break;
                case "Left": pos = new Vector3(0, y, -along); yaw = 270; outward = Vector3.left; break;
                default: pos = new Vector3(along, y, 0); yaw = 0; outward = Vector3.forward; break;
            }
        }

        private static bool Visible(Context ctx, Vector3 local, Vector3 outwardLocal, float lift, float reach = 2.5f)
        {
            Vector3 world = ctx.Building.TransformPoint(local + Vector3.up * lift);
            Vector3 dir = ctx.Building.TransformDirection(outwardLocal).normalized;
            Vector3 origin = world + dir * 0.08f;
            Vector3 inside = world - dir * 0.15f;
            foreach (var c in Physics.OverlapSphere(origin + dir * 0.25f, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                if (Covers(c, inside))
                    return false;
            foreach (var hit in Physics.RaycastAll(origin, dir, reach, ~0, QueryTriggerInteraction.Ignore))
                if (Covers(hit.collider, inside))
                    return false;
            return true;
        }

        // The shell's own solid volume (it contains a point just behind the facade) and thin props
        // such as lamp poles do not hide a facade. Neighbouring buildings and walls do.
        private static bool Covers(Collider c, Vector3 insideOwnWall)
        {
            if (c.bounds.Contains(insideOwnWall))
                return false;
            var size = c.bounds.size;
            return Mathf.Max(size.x, size.z) > 1f && size.y > 1.5f;
        }

        private static Transform Spawn(Context ctx, string prefab, Vector3 pos, float yaw, bool tinted)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "Prefabs/" + prefab + ".prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, ctx.Group);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            if (tinted && ctx.Tint && ctx.Tint.name != "TLS06_Detail")
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    var mats = r.sharedMaterials;
                    mats[0] = ctx.Tint;
                    r.sharedMaterials = mats;
                }
            ctx.Counts[prefab] = ctx.Counts.TryGetValue(prefab, out int n) ? n + 1 : 1;
            return go.transform;
        }

        private static Dictionary<string, Shell> LoadTable()
        {
            var table = AssetDatabase.LoadAssetAtPath<TextAsset>(Kit + "TLS04_Apertures.csv");
            var shells = new Dictionary<string, Shell>();
            var inv = CultureInfo.InvariantCulture;
            foreach (var raw in table.text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("# "))
                    continue;
                var f = line.TrimStart('#').Split(',');
                if (!shells.TryGetValue(f[0], out var shell))
                    shells[f[0]] = shell = new Shell();
                if (line.StartsWith("#"))
                {
                    shell.Width = float.Parse(f[1], inv);
                    shell.Top = float.Parse(f[2], inv);
                    shell.Depth = float.Parse(f[3], inv);
                    continue;
                }
                shell.Apertures.Add(new Aperture
                {
                    Face = f[1],
                    Along = float.Parse(f[2], inv) / 1000f,
                    Offset = float.Parse(f[3], inv) / 1000f,
                    Bottom = float.Parse(f[4], inv) / 1000f,
                    Width = float.Parse(f[5], inv) / 1000f,
                    Height = float.Parse(f[6], inv) / 1000f,
                    Door = f[7] == "1"
                });
            }
            return shells;
        }
    }
}
