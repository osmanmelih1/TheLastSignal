using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheLastSignal.Tests.EditorTools
{
    /// <summary>
    /// Editor-only greybox builder (OVERNIGHT-PRODUCTION-01). Reads a tab-separated layout and creates replaceable
    /// primitive geometry under one root, so art can later swap visuals while gameplay roots and colliders stay.
    /// Columns: kind group name material x y z sx sy sz rx ry rz extra.
    /// Kinds: box (collider), deco (no collider), cyl, cyldeco, sphere, prefab (extra = asset path), light, spot,
    /// guard (invisible Ignore Raycast blocker, NavMesh ignored), text (extra = label), cut (deactivate the scene
    /// object named extra whose bounds centre is nearest to x y z).
    /// </summary>
    public static class LevelKit
    {
        private const string MaterialFolder = "Assets/_Game/Art/Materials/Overnight";

        private static readonly Dictionary<string, Color> NewMaterials = new()
        {
            { "M_OVN_Grass", new Color(0.30f, 0.36f, 0.20f) }, { "M_OVN_Dirt", new Color(0.42f, 0.35f, 0.26f) },
            { "M_OVN_Foliage", new Color(0.20f, 0.31f, 0.14f) }, { "M_OVN_FoliageDark", new Color(0.13f, 0.21f, 0.11f) },
            { "M_OVN_FoliageAutumn", new Color(0.50f, 0.33f, 0.14f) }, { "M_OVN_Bark", new Color(0.27f, 0.20f, 0.14f) },
            { "M_OVN_SidingBlue", new Color(0.43f, 0.52f, 0.60f) }, { "M_OVN_SidingCream", new Color(0.78f, 0.73f, 0.60f) },
            { "M_OVN_SidingGrey", new Color(0.55f, 0.55f, 0.53f) }, { "M_OVN_SidingGreen", new Color(0.46f, 0.55f, 0.45f) },
            { "M_OVN_Roof", new Color(0.22f, 0.20f, 0.20f) }, { "M_OVN_White", new Color(0.86f, 0.86f, 0.84f) },
            { "M_OVN_Red", new Color(0.62f, 0.10f, 0.08f) }, { "M_OVN_ContainerRed", new Color(0.50f, 0.17f, 0.12f) },
            { "M_OVN_ContainerBlue", new Color(0.16f, 0.27f, 0.42f) }, { "M_OVN_ContainerGreen", new Color(0.22f, 0.36f, 0.25f) },
            { "M_OVN_ContainerOrange", new Color(0.70f, 0.38f, 0.12f) }, { "M_OVN_Fence", new Color(0.55f, 0.50f, 0.42f) },
            { "M_OVN_Curb", new Color(0.60f, 0.59f, 0.56f) }, { "M_OVN_Marking", new Color(0.85f, 0.75f, 0.30f) },
        };

        private static readonly Dictionary<string, Color> Emissive = new()
        {
            { "M_OVN_GlowWarm", new Color(1f, 0.62f, 0.30f) }, { "M_OVN_GlowRed", new Color(1f, 0.12f, 0.08f) },
            { "M_OVN_GlowCool", new Color(0.70f, 0.85f, 1f) }, { "M_OVN_GlowGreen", new Color(0.30f, 1f, 0.45f) },
        };

        private static readonly Dictionary<string, Material> Cache = new();

        public static Material Mat(string name)
        {
            if (Cache.TryGetValue(name, out Material m) && m) return m;
            m = null;
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Material"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name) { m = AssetDatabase.LoadAssetAtPath<Material>(path); break; }
            }
            if (!m && (NewMaterials.ContainsKey(name) || Emissive.ContainsKey(name)))
            {
                if (!AssetDatabase.IsValidFolder(MaterialFolder))
                    AssetDatabase.CreateFolder("Assets/_Game/Art/Materials", "Overnight");
                m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                if (NewMaterials.TryGetValue(name, out Color c))
                {
                    m.SetColor("_BaseColor", c);
                    m.SetFloat("_Smoothness", 0.15f);
                }
                else
                {
                    Color e = Emissive[name];
                    m.SetColor("_BaseColor", e * 0.6f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", e * 3f);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                AssetDatabase.CreateAsset(m, MaterialFolder + "/" + name + ".mat");
            }
            if (!m) throw new System.Exception("missing material " + name);
            Cache[name] = m;
            return m;
        }

        public static string Build(string tsvPath, string rootName)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (Application.isPlaying) return "guard: playing";
            GameObject existing = GameObject.Find(rootName);
            if (existing) Object.DestroyImmediate(existing);
            var root = new GameObject(rootName).transform;
            var groups = new Dictionary<string, Transform>();
            var sb = new StringBuilder();
            int count = 0, cuts = 0;
            var lines = File.ReadAllLines(tsvPath);
            foreach (string raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#")) continue;
                string[] r = raw.Split('\t');
                string kind = r[0], groupName = r[1], name = r[2], mat = r[3];
                var p = new Vector3(F(r[4]), F(r[5]), F(r[6]));
                var s = new Vector3(F(r[7]), F(r[8]), F(r[9]));
                var rot = Quaternion.Euler(F(r[10]), F(r[11]), F(r[12]));
                string extra = r.Length > 13 ? r[13] : "";
                if (kind == "cut")
                {
                    if (Cut(extra, p)) cuts++; else sb.AppendLine("cut miss " + extra + " " + p);
                    continue;
                }
                if (!groups.TryGetValue(groupName, out Transform group))
                {
                    group = new GameObject(groupName).transform;
                    group.SetParent(root, false);
                    groups[groupName] = group;
                }
                GameObject go = Make(kind, name, mat, s, extra);
                if (!go) { sb.AppendLine("skip " + raw); continue; }
                go.transform.SetParent(group, false);
                go.transform.SetPositionAndRotation(p, rot);
                count++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Physics.SyncTransforms();
            AssetDatabase.SaveAssets();
            return $"built {count} objects, {cuts} cuts\n" + sb;
        }

        private static GameObject Make(string kind, string name, string mat, Vector3 s, string extra)
        {
            GameObject go;
            switch (kind)
            {
                case "box":
                case "deco":
                case "guard":
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.transform.localScale = s;
                    if (kind == "deco") Object.DestroyImmediate(go.GetComponent<Collider>());
                    if (kind == "guard")
                    {
                        Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                        Object.DestroyImmediate(go.GetComponent<MeshFilter>());
                        go.layer = 2;
                        go.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
                    }
                    else go.layer = 8;
                    break;
                case "cyl":
                case "cyldeco":
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    go.transform.localScale = new Vector3(s.x, s.y * 0.5f, s.z);
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    if (kind == "cyl")
                    {
                        var box = go.AddComponent<BoxCollider>();
                        box.size = new Vector3(0.8f, 2f, 0.8f);
                    }
                    go.layer = 8;
                    break;
                case "sphere":
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.transform.localScale = s;
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.layer = 8;
                    break;
                case "prefab":
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(extra);
                    if (!asset) return null;
                    go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                    if (s.x > 0f) go.transform.localScale = s;
                    break;
                case "light":
                case "spot":
                    go = new GameObject();
                    var light = go.AddComponent<Light>();
                    light.type = kind == "spot" ? LightType.Spot : LightType.Point;
                    light.range = s.x;
                    light.intensity = s.y;
                    if (kind == "spot") light.spotAngle = s.z > 0f ? s.z : 70f;
                    light.color = mat switch
                    {
                        "Warm" => new Color(1f, 0.70f, 0.42f), "Red" => new Color(1f, 0.18f, 0.10f),
                        "Green" => new Color(0.35f, 1f, 0.5f), "Amber" => new Color(1f, 0.55f, 0.15f),
                        _ => new Color(0.70f, 0.85f, 1f)
                    };
                    light.shadows = LightShadows.None;
                    break;
                case "text":
                    go = new GameObject();
                    var tm = go.AddComponent<TextMesh>();
                    tm.text = extra.Replace("\\n", "\n");
                    tm.characterSize = s.x > 0f ? s.x : 0.2f;
                    tm.fontSize = 64;
                    tm.anchor = TextAnchor.MiddleCenter;
                    tm.alignment = TextAlignment.Center;
                    tm.color = mat == "Dark" ? new Color(0.1f, 0.1f, 0.1f) : mat == "Red" ? new Color(0.8f, 0.1f, 0.1f) : Color.white;
                    break;
                default:
                    return null;
            }
            go.name = name;
            if (kind is "box" or "deco" or "cyl" or "cyldeco" or "sphere")
                go.GetComponent<Renderer>().sharedMaterial = Mat(mat);
            return go;
        }

        private static bool Cut(string name, Vector3 near)
        {
            GameObject best = null;
            float bestD = 0.8f * 0.8f;
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t.name != name) continue;
                var c = t.GetComponent<Collider>();
                Vector3 centre = c ? c.bounds.center : t.position;
                float d = (centre - near).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t.gameObject; }
            }
            if (!best) return false;
            Undo.RecordObject(best, "cut");
            best.SetActive(false);
            if (PrefabUtility.IsPartOfPrefabInstance(best)) PrefabUtility.RecordPrefabInstancePropertyModifications(best);
            return true;
        }

        // ------------------------------------------------------------ openable storage prefabs (K-04 placeholders)

        public const string CabinetPath = "Assets/_Game/Prefabs/Interactables/Cabinet_Openable.prefab";
        public const string DrawersPath = "Assets/_Game/Prefabs/Interactables/DrawerUnit_Openable.prefab";

        /// <summary>
        /// Creates two replaceable placeholder prefabs. Every door and drawer is its own pivot with its own
        /// OpenableContainer, so each part opens independently and only exposes its own LootSocket.
        /// Cabinet 0.9 x 2.0 x 0.5 m: Door_L, Door_R (hinge, 100 deg), Drawer_01 (slide 0.3 m).
        /// Drawer unit 0.6 x 0.8 x 0.45 m: Drawer_01, Drawer_02.
        /// </summary>
        public static string CreateStoragePrefabs()
        {
            var sb = new StringBuilder();
            GameObject cab = new GameObject("Cabinet_Openable");
            Material body = Mat("M_GB_Metal"), front = Mat("M_OVN_SidingGrey"), inner = Mat("M_OVN_White");
            Transform b = Child(cab.transform, "Body", Vector3.zero);
            Part(b, "Back", body, new Vector3(0, 1.0f, -0.235f), new Vector3(0.9f, 2.0f, 0.03f), true, 8);
            Part(b, "Side_L", body, new Vector3(-0.435f, 1.0f, 0), new Vector3(0.03f, 2.0f, 0.5f), true, 8);
            Part(b, "Side_R", body, new Vector3(0.435f, 1.0f, 0), new Vector3(0.03f, 2.0f, 0.5f), true, 8);
            Part(b, "Top", body, new Vector3(0, 1.985f, 0), new Vector3(0.9f, 0.03f, 0.5f), true, 8);
            Part(b, "Divider", body, new Vector3(0, 0.5f, 0), new Vector3(0.84f, 0.03f, 0.47f), true, 8);
            Part(b, "Shelf", inner, new Vector3(0, 1.22f, -0.02f), new Vector3(0.84f, 0.025f, 0.42f), true, 8);
            Part(b, "Base", body, new Vector3(0, 0.025f, 0), new Vector3(0.9f, 0.05f, 0.5f), true, 8);
            Child(b, "LootSocket_01", new Vector3(-0.2f, 1.235f, -0.02f));
            Child(b, "LootSocket_02", new Vector3(0.2f, 1.235f, -0.02f));
            Door(cab.transform, "Door_L", new Vector3(-0.42f, 0.51f, 0.25f), 0.42f, front, -100f);
            Door(cab.transform, "Door_R", new Vector3(0.42f, 0.51f, 0.25f), -0.42f, front, 100f);
            Drawer(cab.transform, "Drawer_01", new Vector3(0, 0.06f, -0.22f), new Vector3(0.82f, 0.4f, 0.46f), front, inner, 0.3f);
            Child(cab.transform, "InteractPoint", new Vector3(0, 0, 0.6f)).localRotation = Quaternion.Euler(0, 180, 0);
            PrefabUtility.SaveAsPrefabAsset(cab, CabinetPath);
            Object.DestroyImmediate(cab);
            sb.AppendLine(CabinetPath);

            GameObject unit = new GameObject("DrawerUnit_Openable");
            Transform ub = Child(unit.transform, "Body", Vector3.zero);
            Part(ub, "Back", body, new Vector3(0, 0.4f, -0.21f), new Vector3(0.6f, 0.8f, 0.03f), true, 8);
            Part(ub, "Side_L", body, new Vector3(-0.285f, 0.4f, 0), new Vector3(0.03f, 0.8f, 0.45f), true, 8);
            Part(ub, "Side_R", body, new Vector3(0.285f, 0.4f, 0), new Vector3(0.03f, 0.8f, 0.45f), true, 8);
            Part(ub, "Top", Mat("M_GB_Wood"), new Vector3(0, 0.785f, 0), new Vector3(0.62f, 0.03f, 0.47f), true, 8);
            Part(ub, "Base", body, new Vector3(0, 0.02f, 0), new Vector3(0.6f, 0.04f, 0.45f), true, 8);
            Drawer(unit.transform, "Drawer_01", new Vector3(0, 0.43f, -0.2f), new Vector3(0.54f, 0.3f, 0.41f), Mat("M_GB_Wood"), inner, 0.28f);
            Drawer(unit.transform, "Drawer_02", new Vector3(0, 0.07f, -0.2f), new Vector3(0.54f, 0.3f, 0.41f), Mat("M_GB_Wood"), inner, 0.28f);
            Child(unit.transform, "InteractPoint", new Vector3(0, 0, 0.6f)).localRotation = Quaternion.Euler(0, 180, 0);
            PrefabUtility.SaveAsPrefabAsset(unit, DrawersPath);
            Object.DestroyImmediate(unit);
            sb.AppendLine(DrawersPath);
            return sb.ToString();
        }

        private static Transform Child(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        private static Transform Part(Transform parent, string name, Material m, Vector3 local, Vector3 size, bool collider, int layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go.transform;
        }

        private static void Door(Transform root, string name, Vector3 hinge, float width, Material m, float angle)
        {
            Transform pivot = Child(root, name, hinge);
            Part(pivot, "Leaf", m, new Vector3(width * 0.5f, 0.735f, -0.015f), new Vector3(Mathf.Abs(width) - 0.01f, 1.46f, 0.025f), true, 9);
            Part(pivot, "Handle", Mat("M_GB_Metal"), new Vector3(width * 0.9f, 0.75f, 0.01f), new Vector3(0.02f, 0.16f, 0.03f), false, 9);
            var c = pivot.gameObject.AddComponent<TheLastSignal.Interaction.OpenableContainer>();
            var so = new SerializedObject(c);
            var parts = so.FindProperty("parts");
            parts.arraySize = 1;
            var e = parts.GetArrayElementAtIndex(0);
            e.FindPropertyRelative("part").objectReferenceValue = pivot;
            e.FindPropertyRelative("motion").enumValueIndex = 0;
            e.FindPropertyRelative("localAxis").vector3Value = Vector3.up;
            e.FindPropertyRelative("openAngle").floatValue = angle;
            so.FindProperty("openDuration").floatValue = 0.45f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Drawer(Transform root, string name, Vector3 backCentre, Vector3 size, Material frontMat, Material innerMat, float slide)
        {
            Transform pivot = Child(root, name, backCentre);
            float w = size.x, h = size.y, d = size.z;
            Part(pivot, "Bottom", innerMat, new Vector3(0, 0.01f, d * 0.5f), new Vector3(w, 0.02f, d), true, 9);
            Part(pivot, "Wall_L", innerMat, new Vector3(-w * 0.5f, h * 0.4f, d * 0.5f), new Vector3(0.015f, h * 0.8f, d), true, 9);
            Part(pivot, "Wall_R", innerMat, new Vector3(w * 0.5f, h * 0.4f, d * 0.5f), new Vector3(0.015f, h * 0.8f, d), true, 9);
            Part(pivot, "Wall_B", innerMat, new Vector3(0, h * 0.4f, 0.01f), new Vector3(w, h * 0.8f, 0.015f), true, 9);
            Part(pivot, "Front", frontMat, new Vector3(0, h * 0.5f, d + 0.01f), new Vector3(w + 0.04f, h, 0.025f), true, 9);
            Part(pivot, "Handle", Mat("M_GB_Metal"), new Vector3(0, h * 0.6f, d + 0.035f), new Vector3(0.18f, 0.025f, 0.025f), false, 9);
            Child(pivot, "LootSocket_01", new Vector3(0, 0.02f, d * 0.5f));
            var c = pivot.gameObject.AddComponent<TheLastSignal.Interaction.OpenableContainer>();
            var so = new SerializedObject(c);
            var parts = so.FindProperty("parts");
            parts.arraySize = 1;
            var e = parts.GetArrayElementAtIndex(0);
            e.FindPropertyRelative("part").objectReferenceValue = pivot;
            e.FindPropertyRelative("motion").enumValueIndex = 1;
            e.FindPropertyRelative("localAxis").vector3Value = Vector3.forward;
            e.FindPropertyRelative("slideDistance").floatValue = slide;
            so.FindProperty("openDuration").floatValue = 0.35f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Places a storage prefab and moves the given pickups into its parts. lootByPart maps part name
        /// (Door_L, Door_R, Drawer_01, Drawer_02) to a pickup; door loot sits on the body shelf behind that door.
        /// Pickups are scaled to fit and assigned to that part's loot list only.
        /// </summary>
        public static string PlaceStorage(string prefabPath, string name, Vector3 pos, float yaw, Transform parent,
            Dictionary<string, TheLastSignal.Interaction.Pickup> lootByPart)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            Undo.RegisterCreatedObjectUndo(go, "storage");
            var sb = new StringBuilder(name);
            foreach (var kv in lootByPart)
            {
                Transform part = go.transform.Find(kv.Key);
                var pickup = kv.Value;
                if (!part || !pickup) { sb.Append(" miss " + kv.Key); continue; }
                Transform socket = kv.Key.StartsWith("Door")
                    ? go.transform.Find("Body/LootSocket_0" + (kv.Key == "Door_L" ? "1" : "2"))
                    : part.Find("LootSocket_01");
                Undo.SetTransformParent(pickup.transform, kv.Key.StartsWith("Drawer") ? socket : socket.parent, "loot");
                pickup.transform.position = socket.position + Vector3.up * 0.09f;
                pickup.transform.rotation = socket.rotation;
                Vector3 s = pickup.transform.localScale;
                float k = 0.3f / Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                if (k < 1f) pickup.transform.localScale = s * k;
                var so = new SerializedObject(part.GetComponent<TheLastSignal.Interaction.OpenableContainer>());
                var loot = so.FindProperty("loot");
                loot.arraySize = 1;
                loot.GetArrayElementAtIndex(0).objectReferenceValue = pickup;
                so.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(part.GetComponent<TheLastSignal.Interaction.OpenableContainer>());
                sb.Append($" {kv.Key}={pickup.name}");
            }
            EditorSceneManager.MarkSceneDirty(go.scene);
            return sb.ToString();
        }

        private static float F(string v) => float.Parse(v, CultureInfo.InvariantCulture);
    }
}
