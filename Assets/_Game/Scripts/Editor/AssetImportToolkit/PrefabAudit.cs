using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace TheLastSignal.EditorTools.AssetImportToolkit
{
    internal sealed partial class AssetAudit
    {
        private static string At(Component c) => AnimationUtility.CalculateTransformPath(c.transform, null);

        // Prefab assets are not live scene objects. Check local activation up the hierarchy.
        private static bool Active(Transform t)
        {
            for (; t; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private void InspectPrefab(GameObject root)
        {
            string[] dependencies = AssetDatabase.GetDependencies(path, true);
            var missing = dependencies.Where(p => p.StartsWith("Assets/") &&
                string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(p, AssetPathToGUIDOptions.OnlyExistingAssets))).ToArray();
            if (missing.Length > 0) Fail("Eksik bağımlılık • " + string.Join(", ", missing));
            else Pass($"Çözümlenen bağımlılık yolu sayısı (kök hariç) {dependencies.Count(p => p != path)}");

            foreach (string source in dependencies.Append(path).Distinct())
                if (source.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) || source == path)
                    InspectModel(source);

            int problems = 0;
            foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.GetPrefabInstanceStatus(node.gameObject) == PrefabInstanceStatus.MissingAsset)
                {
                    Fail($"{At(node)} • Kayıp iç prefab.");
                    problems++;
                }
                Vector3 size = node.localScale;
                if (size.x <= 0 || size.y <= 0 || size.z <= 0)
                    Warn($"{At(node)} • Sıfır veya negatif ölçek {size}.");
                foreach (Component component in node.GetComponents<Component>())
                {
                    if (!component) { Fail($"{At(node)} • Missing Script"); problems++; }
                    else problems += BrokenReferences(component, $"{At(node)} / {component.GetType().Name}");
                }
            }
            if (problems == 0) Pass("Bileşenlerde Missing Script veya tanımlı kimliği kayıp nesne referansı görülmedi.");
            if ((root.transform.localScale - Vector3.one).sqrMagnitude > 0.0001f)
                Warn($"Kök ölçek {root.transform.localScale} • metre birimini kontrol edin.");
            else Pass($"Kök ölçek {root.transform.localScale}");

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            InspectRenderers(renderers);
            InspectCollision(root);
            InspectLods(root, renderers);
        }

        private int BrokenReferences(Object target, string label)
        {
            using var data = new SerializedObject(target);
            var property = data.GetIterator();
            int count = 0;
            bool descend = true;
            while (property.Next(descend))
            {
                descend = property.propertyType == SerializedPropertyType.Generic;
                if (property.propertyType != SerializedPropertyType.ObjectReference ||
                    property.objectReferenceValue || property.objectReferenceInstanceIDValue == 0) continue;
                Fail($"{label}.{property.propertyPath} • Kayıp referans.");
                count++;
            }
            return count;
        }

        private void InspectModel(string source)
        {
            if (AssetImporter.GetAtPath(source) is not ModelImporter model)
            {
                if (source.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) Unknown($"{source} • ModelImporter okunamadı.");
                return;
            }
            string info = $"{source} • Scale Factor {model.globalScale:g4}, fileScale {model.fileScale:g4}, " +
                          $"useFileScale {model.useFileScale}, Read/Write {model.isReadable}, " +
                          $"compression {model.meshCompression}, addCollider {model.addCollider}, " +
                          $"materials {model.materialImportMode}, rig {model.animationType}, Avatar {model.avatarSetup}, " +
                          $"optimize {model.optimizeGameObjects}, importAnimation {model.importAnimation}";
            if (model.globalScale <= 0) Fail(info);
            else if (!Mathf.Approximately(model.globalScale, 1f) || model.addCollider || model.isReadable)
                Warn(info + " • Boyut ve maliyeti kontrol edin.");
            else Pass(info);
            // A prefab may also depend on static weapon FBXs. Enforce the rig on the selected model only.
            if (!Character || source != path) return;
            if (model.animationType != ModelImporterAnimationType.Human) Fail("Seçili model Humanoid değil.");
            if (model.avatarSetup == ModelImporterAvatarSetup.CopyFromOther && !model.sourceAvatar)
                Fail("Copy From Other Avatar için kaynak yok.");
            var clips = AssetDatabase.LoadAllAssetsAtPath(source).OfType<AnimationClip>()
                .Where(c => c && !c.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (clips.Length == 0) Unknown("Gömülü klip yok. Ayrı klipleri controller üzerinden denetleyin.");
            foreach (var clip in clips) InspectClip(clip);
        }

        private void InspectCollision(GameObject root)
        {
            var colliders = root.GetComponentsInChildren<Collider>(true);
            int solids = colliders.Count(c => c.enabled && !c.isTrigger && Active(c.transform) &&
                (c is not MeshCollider mesh || mesh.sharedMesh));
            string status = $"Collider {colliders.Length} • etkin katı {solids}";
            if (solids == 0 && !Character) Warn(status + " • Zemin, duvar ve Physics Colliders bake boşluğu riski.");
            else if (solids == 0) Unknown(status + " • Oynanış kökünde kontrol edin.");
            else Pass(status);
            foreach (MeshCollider collider in colliders.OfType<MeshCollider>())
            {
                Mesh mesh = collider.sharedMesh;
                if (!mesh) { Fail($"{At(collider)} • MeshCollider mesh eksik."); continue; }
                long faces = Triangles(mesh);
                string detail = $"{At(collider)} • MeshCollider {faces} üçgen, convex {collider.convex}";
                if (!collider.convex && collider.attachedRigidbody && !collider.attachedRigidbody.isKinematic)
                    Fail(detail + " • Dinamik Rigidbody ile uyumsuz.");
                else if (faces > 2000 || mesh.vertexCount > 2000)
                    Warn(detail + " • Basit çarpışma hacmi yeterli mi kontrol edin.");
                else Pass(detail);
            }
            if (Character) return;
            foreach (var obstacle in root.GetComponentsInChildren<NavMeshObstacle>(true))
                if (obstacle.carving) Warn($"{At(obstacle)} • Carving var. Hareketli parçanın bake kapsamını inceleyin.");
            foreach (var body in root.GetComponentsInChildren<Rigidbody>(true))
                if (!body.isKinematic) Warn($"{At(body)} • Dinamik nesneyi sabit NavMesh kaynağı olarak kullanmayın.");
            foreach (var script in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (script && script.GetType().Name is "NavMeshModifier" or "NavMeshModifierVolume")
                    Warn($"{At(script)} • {script.GetType().Name} alan, katman ve ajan filtrelerini inceleyin.");
            Unknown("NavMesh • Sahne katmanları, geçiş açıklığı ve rota sürekliliği prefab üzerinden doğrulanamaz.");
        }

        private void InspectLods(GameObject root, Renderer[] renderers)
        {
            var groups = root.GetComponentsInChildren<LODGroup>(true);
            if (groups.Length == 0)
            {
                if (renderers.Length != 0) Warn("LODGroup yok. Görünür boyut ve tekrar sayısını inceleyin.");
                return;
            }
            var used = new HashSet<Renderer>();
            foreach (var group in groups)
            {
                var lods = group.GetLODs();
                if (!group.enabled || lods.Length < 2 || group.size <= 0)
                    Warn($"{At(group)} • LODGroup etkinliği {group.enabled}, seviye {lods.Length}, boyut {group.size:g3}");
                float previous = float.PositiveInfinity;
                for (int i = 0; i < lods.Length; i++)
                {
                    float height = lods[i].screenRelativeTransitionHeight;
                    var members = lods[i].renderers;
                    string detail = $"{At(group)} • LOD{i} • eşik {height:g3}, renderer {members.Length}";
                    if (!(height >= 0 && height <= 1 && height < previous) || members.Length == 0 ||
                        members.Any(r => !r || !r.transform.IsChildOf(group.transform)))
                        Fail(detail + " • Eşik sırası, boş veya dış renderer.");
                    else Pass(detail);
                    foreach (var member in members)
                        if (member && !used.Add(member)) Warn($"{At(member)} • Tekrarlanan LOD ataması.");
                    previous = height;
                }
            }
            foreach (var renderer in renderers)
                if (renderer is MeshRenderer or SkinnedMeshRenderer && !used.Contains(renderer))
                    Warn($"{At(renderer)} • LOD dışında.");
        }
    }
}
