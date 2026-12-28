using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// The east stairs belong to two chapters: Awakening shows them from inside, the roof shows the stairhouse from outside.
    /// Only one of them may show its rooms, so the roof's parts used to be switched off as a whole while Awakening was awake
    /// behind the closed door. Then the entire stairhouse vanished from the roof, and the roof's floor lay over the last flight
    /// of Awakening's stairs. This tool cuts every mesh of the roof that reaches into the stairs in two: what faces the stairs
    /// (off while Awakening is awake) and what is seen from the roof (always on). Run it again when one of the models changes.
    /// </summary>
    internal static class StairhouseSplit
    {
        private const string Folder = "Assets/_Game/Art/LastSignal/Models/StairSplit", GroupName = "CMP_LS_StairInside";
        // The room of the stairs in Awakening: the upper flight with the way to the door, and everything below the roof.
        private static readonly Bounds[] Rooms =
        {
            Box(new Vector3(14.93f, 7f, 42.03f), new Vector3(21.97f, 15.93f, 57.97f)),
            Box(new Vector3(10.03f, -1f, 42.03f), new Vector3(21.97f, 11.93f, 57.97f))
        };
        // How far in front of a surface the space it faces is looked up.
        private const float Ahead = 0.04f, Least = 1e-7f;

        private static Bounds Box(Vector3 min, Vector3 max) { var b = new Bounds(); b.SetMinMax(min, max); return b; }

        private struct Corner
        {
            public Vector3 At, World, Normal;
            public Vector4 Tangent, Uv, Uv2;
            public Color Color;

            public static Corner Mix(Corner a, Corner b, float t) => new()
            {
                At = Vector3.Lerp(a.At, b.At, t), World = Vector3.Lerp(a.World, b.World, t), Normal = Vector3.Lerp(a.Normal, b.Normal, t).normalized,
                Tangent = Vector4.Lerp(a.Tangent, b.Tangent, t), Uv = Vector4.Lerp(a.Uv, b.Uv, t), Uv2 = Vector4.Lerp(a.Uv2, b.Uv2, t),
                Color = Color.Lerp(a.Color, b.Color, t)
            };
        }

        [MenuItem("The Last Signal/Art/Split Roof Stairhouse")]
        private static void Menu()
        {
            if (EditorSceneManager.GetActiveScene().name != "LastSignal") { EditorUtility.DisplayDialog("Split Roof Stairhouse", "Open the LastSignal scene first.", "OK"); return; }
            Debug.Log(Run());
        }

        /// <summary>Works on the open LastSignal scene and leaves it unsaved. Returns what was done.</summary>
        internal static string Run()
        {
            ChapterScene chapter = Object.FindFirstObjectByType<ChapterScene>();
            Transform art = GameObject.Find("ART Hayrunisa").transform, house = art.Find("CMP_LS_EastStairhouse"), deck = art.Find("CMP_LS_Deck");
            if (!chapter || !house || !deck) return "nothing done: parts are missing";
            Transform old = art.Find(GroupName);
            if (old) Restore(old, house, deck);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Game/Art/LastSignal/Models", "StairSplit");
            var inside = new GameObject(GroupName) { isStatic = false };
            inside.transform.SetParent(art, false);
            var done = new List<string>();
            var used = new HashSet<string>();
            foreach (LODGroup part in house.GetComponentsInChildren<LODGroup>().Concat(deck.GetComponentsInChildren<LODGroup>()))
            {
                LOD[] lods = part.GetLODs();
                var filters = lods.Select(l => l.renderers.Where(r => r is MeshRenderer).Select(r => r.GetComponent<MeshFilter>()).ToArray()).ToArray();
                var cut = filters.Select(level => level.Select(f => Cut(f)).ToArray()).ToArray();
                int into = cut.Sum(level => level.Sum(c => c.inside)), all = cut.Sum(level => level.Sum(c => c.all));
                if (into == 0) continue;
                string name = part.name; for (int i = 2; !used.Add(name); i++) name = $"{part.name}_{i}";
                var twin = new GameObject(part.name + " inside") { layer = part.gameObject.layer };
                twin.transform.SetParent(inside.transform, false);
                twin.transform.SetPositionAndRotation(part.transform.position, part.transform.rotation);
                twin.transform.localScale = part.transform.lossyScale;
                var levels = new LOD[lods.Length];
                for (int l = 0; l < lods.Length; l++)
                {
                    var shown = new List<Renderer>();
                    for (int k = 0; k < filters[l].Length; k++)
                    {
                        MeshFilter from = filters[l][k];
                        var (inner, outer, _, _) = cut[l][k];
                        string file = $"{name}_L{l}{(filters[l].Length > 1 ? "_" + k : "")}";
                        if (inner)
                        {
                            var copy = new GameObject(from.name) { layer = from.gameObject.layer };
                            copy.transform.SetParent(twin.transform, false);
                            copy.transform.SetPositionAndRotation(from.transform.position, from.transform.rotation);
                            copy.transform.localScale = from.transform.localScale;
                            copy.AddComponent<MeshFilter>().sharedMesh = Save(inner, file + "_In");
                            var shows = copy.AddComponent<MeshRenderer>();
                            EditorUtility.CopySerialized(from.GetComponent<MeshRenderer>(), shows);
                            shows.sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
                            shown.Add(shows);
                        }
                        if (outer) from.sharedMesh = Save(outer, file + "_Out");
                        else from.GetComponent<MeshRenderer>().enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(from);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(from.GetComponent<MeshRenderer>());
                    }
                    levels[l] = new LOD(lods[l].screenRelativeTransitionHeight, shown.ToArray()) { fadeTransitionWidth = lods[l].fadeTransitionWidth };
                }
                var group = twin.AddComponent<LODGroup>();
                group.fadeMode = part.fadeMode;
                group.animateCrossFading = part.animateCrossFading;
                group.SetLODs(levels);
                // The same measure as the outside, so both halves change their detail at the same distance.
                group.localReferencePoint = part.localReferencePoint;
                group.size = part.size;
                done.Add($"{name}: {into} of {all} triangles face the stairs");
            }
            var data = new SerializedObject(chapter);
            SerializedProperty shared = data.FindProperty("onceAlone");
            for (int i = 0; i < shared.arraySize; i++)
                if (shared.GetArrayElementAtIndex(i).objectReferenceValue == house.gameObject)
                    shared.GetArrayElementAtIndex(i).objectReferenceValue = inside;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(chapter.gameObject.scene);
            return string.Join("\n", done);
        }

        // Back to the delivered meshes, so the tool always cuts the original.
        private static void Restore(Transform old, params Transform[] owners)
        {
            foreach (Transform owner in owners)
                foreach (MeshFilter f in owner.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh && !AssetDatabase.GetAssetPath(f.sharedMesh).StartsWith(Folder) && f.GetComponent<MeshRenderer>().enabled) continue;
                    PrefabUtility.RevertObjectOverride(f, InteractionMode.AutomatedAction);
                    PrefabUtility.RevertObjectOverride(f.GetComponent<MeshRenderer>(), InteractionMode.AutomatedAction);
                }
            var chapter = new SerializedObject(Object.FindFirstObjectByType<ChapterScene>());
            SerializedProperty shared = chapter.FindProperty("onceAlone");
            for (int i = 0; i < shared.arraySize; i++)
                if (shared.GetArrayElementAtIndex(i).objectReferenceValue == old.gameObject)
                    shared.GetArrayElementAtIndex(i).objectReferenceValue = owners[0].gameObject;
            chapter.ApplyModifiedPropertiesWithoutUndo();
            Object.DestroyImmediate(old.gameObject);
        }

        private static Mesh Save(Mesh mesh, string name)
        {
            string path = $"{Folder}/{name}.asset";
            mesh.name = name;
            var there = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!there)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, there);
            there.name = name;
            return there;
        }

        private static (Mesh inner, Mesh outer, int inside, int all) Cut(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            Matrix4x4 world = filter.transform.localToWorldMatrix;
            var corners = Read(mesh, world);
            var inner = new List<List<Corner>>();
            var outer = new List<List<Corner>>();
            int into = 0, all = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var here = new List<Corner>();
                var there = new List<Corner>();
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    all++;
                    var face = new List<Corner> { corners[t[i]], corners[t[i + 1]], corners[t[i + 2]] };
                    Vector3 normal = Vector3.Cross(face[1].World - face[0].World, face[2].World - face[0].World).normalized;
                    var rest = new List<List<Corner>> { face };
                    bool counted = false;
                    foreach (Bounds room in Rooms)
                    {
                        var left = new List<List<Corner>>();
                        foreach (List<Corner> piece in rest)
                        {
                            List<Corner> middle = Within(piece, room, normal * Ahead, left);
                            if (middle == null) continue;
                            Fan(middle, here);
                            counted = true;
                        }
                        rest = left;
                    }
                    if (counted) into++;
                    // A face that stays whole keeps its three corners.
                    if (!counted) there.AddRange(face);
                    else foreach (List<Corner> piece in rest) Fan(piece, there);
                }
                inner.Add(here);
                outer.Add(there);
            }
            return (into == 0 ? null : Build(mesh, inner), into == 0 ? mesh : outer.All(o => o.Count == 0) ? null : Build(mesh, outer), into, all);
        }

        /// <summary>The part of a face that looks into the room. What is cut off is added to <paramref name="left"/>.</summary>
        private static List<Corner> Within(List<Corner> face, Bounds room, Vector3 ahead, List<List<Corner>> left)
        {
            var kept = new List<List<Corner>>();
            List<Corner> now = face;
            for (int axis = 0; axis < 3; axis++)
                foreach (int side in new[] { 1, -1 })
                {
                    float edge = side > 0 ? room.max[axis] : room.min[axis];
                    var isIn = new List<Corner>();
                    var isOut = new List<Corner>();
                    for (int i = 0; i < now.Count; i++)
                    {
                        Corner a = now[i], b = now[(i + 1) % now.Count];
                        float da = (edge - a.World[axis] - ahead[axis]) * side, db = (edge - b.World[axis] - ahead[axis]) * side;
                        if (da >= 0f) isIn.Add(a);
                        if (da <= 0f) isOut.Add(a);
                        if (da * db >= 0f) continue;
                        Corner c = Corner.Mix(a, b, da / (da - db));
                        isIn.Add(c);
                        isOut.Add(c);
                    }
                    if (Area(isIn) < Least)
                    {
                        left.Add(face); // nothing of it looks into the room: it stays whole
                        return null;
                    }
                    if (Area(isOut) >= Least) kept.Add(isOut);
                    now = isIn;
                }
            left.AddRange(kept);
            return now;
        }

        private static float Area(List<Corner> face)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 2; i < face.Count; i++) sum += Vector3.Cross(face[i - 1].World - face[0].World, face[i].World - face[0].World);
            return sum.magnitude * 0.5f;
        }

        private static void Fan(List<Corner> face, List<Corner> into)
        {
            for (int i = 2; i < face.Count; i++) { into.Add(face[0]); into.Add(face[i - 1]); into.Add(face[i]); }
        }

        private static Corner[] Read(Mesh mesh, Matrix4x4 world)
        {
            Vector3[] at = mesh.vertices, normal = mesh.normals;
            Vector4[] tangent = mesh.tangents;
            Color[] color = mesh.colors;
            var uv = new List<Vector4>();
            var uv2 = new List<Vector4>();
            mesh.GetUVs(0, uv);
            mesh.GetUVs(1, uv2);
            var result = new Corner[at.Length];
            for (int i = 0; i < at.Length; i++)
                result[i] = new Corner
                {
                    At = at[i], World = world.MultiplyPoint3x4(at[i]), Normal = normal.Length > 0 ? normal[i] : Vector3.up,
                    Tangent = tangent.Length > 0 ? tangent[i] : new Vector4(1f, 0f, 0f, 1f), Uv = uv.Count > 0 ? uv[i] : default,
                    Uv2 = uv2.Count > 0 ? uv2[i] : default, Color = color.Length > 0 ? color[i] : Color.white
                };
            return result;
        }

        private static Mesh Build(Mesh like, List<List<Corner>> parts)
        {
            var index = new Dictionary<Corner, int>();
            var list = new List<Corner>();
            var triangles = parts.Select(p => p.Select(c =>
            {
                if (index.TryGetValue(c, out int i)) return i;
                index[c] = list.Count;
                list.Add(c);
                return list.Count - 1;
            }).ToArray()).ToList();
            var mesh = new Mesh { indexFormat = list.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(list.Select(c => c.At).ToList());
            mesh.SetNormals(list.Select(c => c.Normal).ToList());
            if (like.tangents.Length > 0) mesh.SetTangents(list.Select(c => c.Tangent).ToList());
            if (like.uv.Length > 0) mesh.SetUVs(0, list.Select(c => new Vector2(c.Uv.x, c.Uv.y)).ToList());
            if (like.uv2.Length > 0) mesh.SetUVs(1, list.Select(c => new Vector2(c.Uv2.x, c.Uv2.y)).ToList());
            if (like.colors.Length > 0) mesh.SetColors(list.Select(c => c.Color).ToList());
            mesh.subMeshCount = triangles.Count;
            for (int s = 0; s < triangles.Count; s++) mesh.SetTriangles(triangles[s], s);
            mesh.RecalculateBounds();
            MeshUtility.Optimize(mesh);
            return mesh;
        }
    }
}
