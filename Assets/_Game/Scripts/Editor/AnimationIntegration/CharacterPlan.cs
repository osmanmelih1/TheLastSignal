using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static TheLastSignal.EditorTools.AnimationIntegration.AnimationProfile;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    // Everything assembled here belongs to a temporary preview scene. The only persistent
    // write is a new variant at a vacant path, following a second, matching inspection.
    internal sealed partial class CharacterPlan
    {
        readonly AnimationProfile profile;
        readonly Report log;
        readonly AnimatorController controller;
        Scene scene;
        GameObject root;
        Transform visual;
        Animator animator;
        float height, floor, radius, marker;
        Vector3 center;
        public AlignmentPreview Preview { get; private set; }
        const string Carrier = "TLS_Model";
        public CharacterPlan(AnimationProfile profile, AnimatorController controller)
        {
            this.profile = profile;
            this.controller = controller;
            log = profile.Log;
        }

        public void Run(GameObject source, GameObject model, Vector3 offset, float scale, float yaw,
            bool hide, GameObject[] gear, string path, string approvedPreview)
        {
            new ControllerGraph(profile).Validate(controller);
            log.Require(source && model && source != model, "Ayrı gameplay prefabı ve model gerekli.");
            log.Require(PrefabUtility.GetPrefabAssetType(source) is PrefabAssetType.Regular or PrefabAssetType.Variant,
                "Gameplay kaynağı .prefab olmalı.");
            log.Require(scale > 0 && scale < 1000 && offset.magnitude < 100 && Mathf.Abs(yaw) <= 360,
                "Ölçek, ofset veya açı geçersiz.");
            if (log.Errors > 0) return;
            CheckArt(model, true);
            scene = EditorSceneManager.NewPreviewScene();
            try
            {
                root = Instance(source);
                log.Require(!root.GetComponentInChildren<Animator>(true) && !root.transform.Find(Carrier),
                    "Mevcut Animator/model algılandı. İkinci model eklenmez.");
                CheckGameplay();
                log.Require(!visual.Find(Carrier), "TLS_Model mevcut.");
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled))
                {
                    var filter = r.GetComponent<MeshFilter>();
                    bool simple = r is MeshRenderer && filter && filter.sharedMesh &&
                        (filter.sharedMesh.name is "Capsule" or "Cube" or "Sphere" or "Cylinder") &&
                        (r.name is "Visual" or "Body" or "Face" or "Ear_L" or "Ear_R");
                    if (hide && simple)
                    {
                        log.Info($"Varyantta kapanacak Renderer • {r.name}");
                        r.enabled = false;
                        Record(r);
                    }
                    else log.Warn($"Görünür eski Renderer • {r.name}. Çakışmayı denetleyin.");
                }
                var carrier = Child(visual, Carrier);
                var v = visual.localScale;
                carrier.localScale = new Vector3(1 / v.x, 1 / v.y, 1 / v.z);
                carrier.localPosition = Vector3.Scale(offset - visual.localPosition, carrier.localScale);
                var art = Instance(model);
                Mount(art, carrier);
                art.transform.localScale *= scale;
                art.transform.localRotation = Quaternion.Euler(0, yaw, 0) * model.transform.localRotation;
                Record(art.transform);
                animator = art.GetComponentInChildren<Animator>(true);
                CheckAvatar();
                InspectPose(art);
                if (animator.applyRootMotion) log.Warn("Modelde Root Motion açık. Varyantta kapatılacak.");
                if (animator.runtimeAnimatorController && animator.runtimeAnimatorController != controller)
                    log.Warn("Modeldeki Controller referansı yalnız varyantta değişecek.");
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = controller;
                Record(animator);
                var driver = Presentation(profile.Driver);
                var actual = new AnimationProfile(profile.Role, root, new Report());
                log.Require(actual.Log.Errors == 0 && profile.Parameters.All(pair =>
                    actual.Parameters.TryGetValue(pair.Key, out var bound) && bound == pair.Value),
                    "Eklenen sürücünün gerçek alanları veya varsayılanları profille uyuşmuyor.");
                Connect(driver, "animator", animator);
                if (profile.Player)
                {
                    Connect(driver, "facing", visual);
                    Equipment(gear);
                }
                Verify(root, gear);
                log.Info($"Varyant • {path}");
                if (approvedPreview == null || log.Errors != 0) return;
                log.Require(log.ToString() == approvedPreview, "Girdiler veya inceleme değişti. Önizlemeyi yenileyin.");
                IntegrationWindow.RequireVacant(path);
                var result = PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                log.Require(saved && result && PrefabUtility.GetPrefabAssetType(result) == PrefabAssetType.Variant &&
                    PrefabUtility.GetCorrespondingObjectFromSource(result) == source,
                    $"Kayıt doğrulanamadı. Hedefi inceleyin • {path}");
                log.Info($"Varyant kaydedildi • {path}");
                Verify(result, gear);
                log.Info("Kayıt sonrası Animator, sürücü ve bağlantılar doğrulandı.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        void CheckGameplay()
        {
            log.Require(root.activeSelf && root.layer == (profile.Player ? 6 : 7) && root.transform.localScale == Vector3.one,
                "Aktif, birim ölçekli kök ve doğru Player/NPC katmanı gerekli.");
            log.Require(root.GetComponentsInChildren<Component>(true).All(c => c), "Gameplay prefabında Missing Script.");
            MonoBehaviour Need(string type)
            {
                var c = Find(root, "TheLastSignal." + type);
                log.Require(c && c.enabled, $"Kökte aktif {type} gerekli.");
                return c;
            }
            Need("Combat.Health");
            var owner = Find(root, profile.Owner);
            log.Require(owner && owner.enabled, "Motor veya NPC beyni kapalı.");
            visual = Reference(owner, "visual") as Transform;
            log.Require(visual && visual.parent == root.transform && visual.gameObject.activeSelf &&
                visual.localRotation == Quaternion.identity && Positive(visual.localScale),
                "visual doğrudan, aktif, nötr dönüşlü ve pozitif ölçekli bir çocuk olmalı.");
            log.Require(!visual.GetComponentInChildren<Collider>(true) && !visual.GetComponentInChildren<Rigidbody>(true)
                && !visual.GetComponentInChildren<NavMeshAgent>(true), "Visual altında fizik veya agent bulundu.");
            log.Info($"Korunur • {root.name}/{visual.name} • konum {visual.localPosition} • ölçek {visual.localScale}");
            if (profile.Player)
            {
                var camera = Need("Player.PlayerCamera");
                Need("Player.Inventory");
                Need("Player.PlayerAim");
                Need("Interaction.Interactor");
                log.Require(Reference(Need("Combat.Weapon"), "config"), "Weapon.config eksik.");
                Need("Player.PlayerActions");
                var bottle = Reference(Need("Player.BottleThrower"), "config");
                log.Require(bottle && Reference(bottle, "projectilePrefab"), "BottleThrower config veya projectilePrefab eksik.");
                var target = Reference(owner, "cameraTarget") as Transform;
                log.Require(target && target.parent == root.transform && target != visual && target.gameObject.activeSelf &&
                    Reference(camera, "cameraTarget") == target, "PlayerMotor ve PlayerCamera bağımsız aynı CameraTarget'ı kullanmalı.");
                var body = root.GetComponent<CharacterController>();
                log.Require(body && body.enabled && body.radius > 0 && body.height >= 2 * body.radius &&
                    root.GetComponentsInChildren<CharacterController>(true).Length == 1, "CharacterController geçersiz.");
                height = body.height;
                floor = body.center.y - height / 2;
                radius = body.radius;
                center = body.center;
                marker = target.localPosition.y;
                log.Info($"CameraTarget • {target.name} Y={target.localPosition.y:F2} m. CharacterController korunur.");
            }
            else
            {
                var config = Reference(owner, "config");
                foreach (var sensor in new[] { "AI.VisionSensor", "AI.HearingSensor" })
                {
                    var settings = Reference(Need(sensor), "config");
                    if (!settings) log.Warn($"{sensor} config boş. NpcBrain.Awake yedeğini doğrulayın.");
                    else if (settings != config) log.Warn($"{sensor} ayrı config kullanıyor. Bağlantı korunur.");
                }
                log.Info($"PatrolRoute • {Reference(owner, "patrolRoute")} / Target • {Reference(owner, "target")} (boş olabilir)");
                var bar = Need("UI.WorldHealthBar");
                var body = root.GetComponent<CapsuleCollider>();
                var agent = root.GetComponent<NavMeshAgent>();
                log.Require(body && body.enabled && !body.isTrigger && body.direction == 1 && body.radius > 0 &&
                    body.height >= 2 * body.radius && root.GetComponentsInChildren<Collider>(true).Length == 1 &&
                    agent && agent.height > 0 && agent.radius > 0 &&
                    root.GetComponentsInChildren<NavMeshAgent>(true).Length == 1, "Tek kök NavMeshAgent ve katı Y kapsülü gerekli.");
                if (agent.enabled) log.Warn("NavMeshAgent başlangıçta açık. NpcBrain yerleşimini doğrulayın.");
                height = body.height;
                floor = body.center.y - height / 2;
                float top = floor + height;
                float barY = top + Number(bar, "heightOffset");
                float attackY = Number(config, "eyeHeight") - 0.3f;
                log.Info($"Temas • {Number(config, "attackWindup"):F2} sn. Hasarı NpcBrain.ResolveAttack yönetir.");
                radius = body.radius;
                center = body.center;
                marker = attackY;
                log.Require(barY >= top && attackY > floor && attackY < top, "Sağlık çubuğu veya saldırı yüksekliği uyumsuz.");
                log.Info($"Agent h={agent.height:F2} r={agent.radius:F2} • WorldHealthBar Y={barY:F2} • CanStrikeFrom Y={attackY:F2} (kökten).");
                if (Mathf.Abs(agent.height - height) > 0.1f || Mathf.Abs(agent.radius - body.radius) > 0.1f)
                    log.Warn("Agent ve collider boyutlarını inceleyin.");
                using var data = new SerializedObject(owner);
                if (data.FindProperty("attackOrigin") != null)
                    log.Error("Beklenmeyen attackOrigin API'si. Yeni sözleşmeyi inceleyin.");
            }
        }

        void CheckAvatar()
        {
            log.Require(animator && animator.enabled && animator.gameObject.activeInHierarchy &&
                animator.avatar && animator.avatar.isValid && animator.avatar.isHuman, "Aktif Animator ve geçerli Humanoid Avatar gerekli.");
            log.Info($"Avatar • {animator.avatar.name} • Humanoid");
            foreach (var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                log.Require(animator.GetBoneTransform(bone), $"{bone} erişilemiyor. Avatar ve Optimize Game Objects ayarlarını inceleyin.");
        }

        static bool Positive(Vector3 s) => s.x > 0 && s.y > 0 && s.z > 0;

        void InspectPose(GameObject art)
        {
            Vector3 Bone(HumanBodyBones key) => root.transform.InverseTransformPoint(animator.GetBoneTransform(key).position);
            var left = Bone(HumanBodyBones.LeftFoot);
            var right = Bone(HumanBodyBones.RightFoot);
            var head = Bone(HumanBodyBones.Head);
            Vector3 forward = Vector3.Cross(right - left, head - left).normalized;
            Vector3 s = animator.transform.lossyScale;
            log.Require(Positive(s), "Negatif/sıfır Animator ölçeği.");
            if (Mathf.Abs(s.x - s.y) + Mathf.Abs(s.z - s.y) > 0.01f * s.y)
                log.Warn("Eşit olmayan Animator ölçeği retarget riski taşır.");
            if (forward.z < 0.7f || head.y <= left.y)
                log.Warn("Pozdan tahmin edilen yön +Z / +Y ile uyumsuz. Model açısını kontrol edin.");
            Bounds? bounds = null;
            foreach (var skin in art.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh) continue;
                var b = skin.localBounds;
                var matrix = root.transform.worldToLocalMatrix * skin.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = matrix.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    var box = bounds ?? new Bounds(p, Vector3.zero);
                    box.Encapsulate(p);
                    bounds = box;
                }
            }
            log.Require(bounds.HasValue && bounds.Value.size.y > 0, "Görünür skinned mesh sınırları eksik.");
            var size = bounds.Value;
            Preview = new AlignmentPreview(center, height, radius, marker, size, left, right,
                Bone(HumanBodyBones.Hips), head, forward, profile.Player);
            log.Info($"Pivot {root.transform.InverseTransformPoint(art.transform.position):F3} • yön {forward:F2} • ölçek {s:F3}");
            log.Info($"Boy ≈ {size.size.y:F2} / kapsül {height:F2} m • ayak kemikleri Y={left.y:F3}, {right.y:F3} • taban ΔY ≈ {floor - size.min.y:F3}");
            if (Mathf.Abs(size.min.y - floor) > 0.05f || Mathf.Abs(size.size.y - height) > 0.2f * height)
                log.Warn("Ayak hizasını ve boyu pozda doğrulayın. Skinned bounds yaklaşık değerlerdir.");
            if (Mathf.Abs(left.y - right.y) > 0.05f || Mathf.Abs((left.x + right.x) / 2) > 0.12f)
                log.Warn("Ayaklar asimetrik veya pivot yana kaymış.");
        }

        void Verify(GameObject candidate, GameObject[] gear)
        {
            var a = candidate.GetComponentsInChildren<Animator>(true).Single();
            var driver = Find(candidate, profile.Driver);
            log.Require(driver && driver.enabled && Reference(driver, "animator") == a && a.enabled && !a.applyRootMotion &&
                a.runtimeAnimatorController == controller && a.avatar && a.avatar.isValid && a.avatar.isHuman &&
                a.transform.IsChildOf((Transform)Reference(Find(candidate, profile.Owner), "visual")),
                "Animator / sürücü / Avatar bağlantısı doğrulanamadı. NPC Topple riski.");
            if (profile.Player) VerifyEquipment(candidate, a, gear);
        }

        void CheckArt(GameObject asset, bool character)
        {
            log.Require(asset && PrefabUtility.IsPartOfPrefabAsset(asset) && !asset.transform.parent,
                "Project içinden model veya prefab kökü seçin.");
            var components = asset.GetComponentsInChildren<Component>(true);
            log.Require(components.All(c => c is Transform or MeshRenderer or MeshFilter or SkinnedMeshRenderer or LODGroup ||
                (character && c is Animator)), $"{asset.name} • Sadece görsel bileşenleri olan model gerekli. Script/fizik/diğer bileşenleri inceleyin.");
            log.Require(components.OfType<Renderer>().Any() && components.OfType<Animator>().Count() == (character ? 1 : 0),
                $"{asset.name} • Renderer veya Animator sayısı uyumsuz.");
        }

        GameObject Instance(GameObject asset)
        {
            log.Require(!asset.transform.parent && AssetDatabase.Contains(asset), "Prefab kökü seçin.");
            string path = AssetDatabase.GetAssetPath(asset);
            log.Info($"{path} • {AssetDatabase.GetAssetDependencyHash(path)}");
            return (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
        }

        Transform Child(Transform parent, string name)
        {
            var child = ObjectFactory.CreateGameObject(scene, HideFlags.None, name);
            child.layer = root.layer;
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        void Mount(GameObject asset, Transform parent)
        {
            asset.transform.SetParent(parent, false);
            asset.transform.localPosition = Vector3.zero;
            asset.transform.localRotation = Quaternion.identity;
            foreach (var t in asset.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = root.layer;
                Record(t.gameObject);
            }
            Record(asset.transform);
        }

        static void Record(Object target) => PrefabUtility.RecordPrefabInstancePropertyModifications(target);

        MonoBehaviour Presentation(string name)
        {
            var type = TypeCache.GetTypesDerivedFrom<MonoBehaviour>().SingleOrDefault(t => t.FullName == name);
            log.Require(type != null, $"{name} sınıfı bulunamadı. API uyumsuzluğu.");
            var found = root.GetComponentsInChildren(type, true);
            log.Require(found.Length == 0 || (found.Length == 1 && found[0].gameObject == root),
                $"{name} mükerrer veya kök dışında.");
            log.Info($"{name} • {(found.Length == 0 ? "varyanta ekle" : "mevcut bağlantıları koru")}");
            int before = root.GetComponents<Component>().Length;
            var c = (MonoBehaviour)(found.Length == 0 ? root.AddComponent(type) : found[0]);
            log.Require(root.GetComponents<Component>().Length == before + (found.Length == 0 ? 1 : 0),
                $"{name} ek bağımlılık oluşturdu. Kayıt durduruldu.");
            log.Require(c && c.enabled, $"{name} pasif veya eklenemedi.");
            return c;
        }

        void Connect(MonoBehaviour component, string field, Object value)
        {
            using var data = new SerializedObject(component);
            var p = data.FindProperty(field);
            log.Require(p?.propertyType == SerializedPropertyType.ObjectReference, $"API uyumsuzluğu • {component.GetType().Name}.{field}");
            if (p.objectReferenceValue == value && (value || p.objectReferenceInstanceIDValue == 0)) return;
            log.Require(!p.objectReferenceValue && p.objectReferenceInstanceIDValue == 0,
                $"{field} dolu veya kırık. Mevcut bağın üzerine yazılmadı.");
            p.objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
            log.Require(Reference(component, field) == value, $"{field} bağlanamadı.");
            log.Info($"{field} → {value.name}");
        }
    }
}
