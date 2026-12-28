using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools.AssetImportToolkit
{
    internal sealed partial class AssetAudit
    {
        private readonly Dictionary<string, string> bones = new();

        private void InspectCharacter(GameObject root)
        {
            var scripts = root.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c).ToArray();
            string expected = Player ? "TheLastSignal.Player.PlayerAnimationDriver" : "TheLastSignal.AI.AgentAnimationDriver";
            var drivers = scripts.Where(c => c.GetType().FullName == expected).ToArray();
            var driver = drivers.FirstOrDefault();
            if (!Player && scripts.Any(c => c.GetType().FullName ==
                (profile == Profile.Runner ? "TheLastSignal.AI.ListenerBrain" : "TheLastSignal.AI.RunnerBrain")))
                Warn($"{profile} profilinden farklı NPC beyni bulundu. Seçimi kontrol edin.");
            if (!driver) Unknown($"{expected} yok. Controller varsa varsayılan adlar kullanılacak.");
            else
            {
                if (drivers.Length > 1) Fail("Birden fazla sürücü var. İlk sürücü inceleniyor.");
                if (!driver.enabled || !Active(driver.transform)) Warn($"{At(driver)} • Sürücü pasif.");
                string owner = Player ? "TheLastSignal.Player.PlayerMotor" : $"TheLastSignal.AI.{profile}Brain";
                if (!scripts.Any(s => s.gameObject == driver.gameObject && s.GetType().FullName == owner))
                    Fail($"{At(driver)} • Sürücü ile aynı nesnede {owner} bekleniyor.");
            }
            using var data = driver ? new SerializedObject(driver) : null;
            var assigned = data?.FindProperty("animator")?.objectReferenceValue as Animator;
            var candidates = (driver ? driver.gameObject : root).GetComponentsInChildren<Animator>(true);
            var animator = assigned ? assigned : candidates.FirstOrDefault(a => Active(a.transform)) ?? candidates.FirstOrDefault();
            if (!assigned && candidates.Length > 1) Warn("Birden fazla Animator var. Otomatik seçimi doğrulayın.");
            if (animator && !animator.transform.IsChildOf(root.transform))
            {
                Fail("Sürücü prefab dışındaki Animator'a bağlı.");
                animator = null;
            }
            if (!animator) Fail("Karakterde kullanılabilir Animator yok.");
            else
            {
                if (!animator.enabled || !Active(animator.transform)) Warn($"{At(animator)} • Animator pasif.");
                if (!animator.GetComponentInChildren<SkinnedMeshRenderer>(true))
                    Unknown("Animator altında skin bulunamadı. Yalnız animasyon içeren FBX olabilir.");
                if (animator.applyRootMotion) Fail($"{At(animator)} • Apply Root Motion açık. Sürücü kapalı olmasını bekler.");
                else Pass($"{At(animator)} • Apply Root Motion kapalı.");
                InspectAvatar(animator.avatar, animator);
                if (animator.runtimeAnimatorController) InspectController(animator.runtimeAnimatorController, data);
                else if (driver) Fail("Sürücü var ancak Animator Controller eksik.");
                else Unknown("Controller bağlı değil. Bağımsız controller seçilebilir.");
            }
            if (Player) InspectSockets(root, scripts, animator);
        }

        private void InspectAvatar(Avatar avatar, Animator animator = null)
        {
            if (!avatar || !avatar.isValid || !avatar.isHuman)
            {
                Fail("Geçerli Humanoid Avatar yok.");
                return;
            }
            Pass($"{avatar.name} • Geçerli Humanoid Avatar.");
            var mapping = avatar.humanDescription.human;
            if (mapping == null || mapping.Length == 0)
            {
                Unknown("Humanoid kemik eşlemesi okunamadı.");
                return;
            }
            foreach (var entry in mapping)
                if (!string.IsNullOrEmpty(entry.humanName) && !string.IsNullOrEmpty(entry.boneName))
                    bones[entry.humanName] = entry.boneName;
            string[] names = HumanTrait.BoneName;
            var required = Enumerable.Range(0, names.Length).Where(HumanTrait.RequiredBone).Select(i => names[i]).ToArray();
            var missing = required.Where(name => !bones.ContainsKey(name)).ToArray();
            if (missing.Length > 0) Fail("Zorunlu kemik eşlemesi eksik • " + string.Join(", ", missing));
            else Pass($"Zorunlu kemik eşlemeleri mevcut. Toplam {bones.Count} eşleme.");
            if (!animator) return;
            var visible = new HashSet<string>(animator.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            var hidden = required.Where(bones.ContainsKey).Select(key => bones[key]).Where(n => !visible.Contains(n)).ToArray();
            if (hidden.Length > 0)
                Warn("Hiyerarşide görülemeyen kemikler • " + string.Join(", ", hidden) + ". Optimize Game Objects ayarını kontrol edin.");
        }

        private void InspectSockets(GameObject root, MonoBehaviour[] scripts, Animator animator)
        {
            var rigs = scripts.Where(c => c.GetType().FullName == "TheLastSignal.Player.WeaponSocketRig").ToArray();
            var rig = rigs.FirstOrDefault();
            if (rigs.Length > 1) Fail("Mükerrer WeaponSocketRig.");
            using var data = rig ? new SerializedObject(rig) : null;
            Transform Field(string field) => data?.FindProperty(field)?.objectReferenceValue as Transform;
            var model = Field("modelRoot");
            if (model && !model.IsChildOf(root.transform))
            {
                Fail("WeaponSocketRig.modelRoot prefab dışında.");
                return;
            }
            var socketAnimator = (model ? model.gameObject : rig ? rig.gameObject : root).GetComponentInChildren<Animator>(true);
            if (!model) model = socketAnimator ? socketAnimator.transform : root.transform;
            if (!rig) Unknown("WeaponSocketRig yok. Yalnızca modeldeki soket isimleri ve üst kemikler inceleniyor.");
            else if (!socketAnimator || socketAnimator != animator)
                Fail("WeaponSocketRig.modelRoot ve sürücünün Animator bağlantısını karşılaştırın.");
            else Pass($"WeaponSocketRig arama kökü • {At(model)}");
            if (rig && (!rig.enabled || !Active(rig.transform))) Warn("WeaponSocketRig pasif.");
            bool fallback = data?.FindProperty("createSocketsOnHumanoidBones")?.boolValue == true;
            var nodes = model.GetComponentsInChildren<Transform>(true);
            string[] slots = { "pistol", "axe", "medkit", "bottle" };
            var visuals = slots.Select(slot => Field(slot + ".visual")).Where(t => t).ToArray();
            if (visuals.Distinct().Count() != visuals.Length ||
                visuals.Any(t => visuals.Any(other => t != other && t.IsChildOf(other))))
                Fail("WeaponSocketRig • Ortak veya iç içe ekipman görselleri.");
            if (root.GetComponentsInChildren<Transform>(true).Any(t => t.name is "WeaponPivot" or "Stand-in pistol"))
                Warn("WeaponFeedback ile çift tabanca riski. Kalıcı placeholder görünümlerini inceleyin.");

            foreach (string weapon in slots)
            {
                Transform visual = Field(weapon + ".visual");
                if (rig && data.FindProperty(weapon + ".visual") == null) Fail($"{weapon} Mount alanı bulunamadı.");
                if (rig && !visual) Warn($"{weapon}.visual boş. WeaponFeedback geçici görünümünü inceleyin.");
                if (visual && !visual.IsChildOf(model) && PrefabUtility.IsPartOfPrefabAsset(visual) && !visual.parent)
                    Unknown($"{weapon} • Harici prefab Awake içinde örneklenir. Çalışma anında doğrulayın.");
                else if (visual && (!visual.IsChildOf(model) || visual == model))
                    Fail($"{weapon}.visual modelin ayrı çocuğu veya görsel prefab kökü olmalı.");
                if (visual && !visual.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled))
                    Warn($"{weapon} • Renderer kapalı veya eksik. ShowsInHand başarısız olabilir.");
                if (visual && weapon == "pistol")
                {
                    var muzzles = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Muzzle").ToArray();
                    if (muzzles.Length != 1 || muzzles[0] == visual) Fail("Pistol altında tek Muzzle gerekli.");
                    else if (Vector3.Dot(visual.forward, muzzles[0].forward) < 0.95f)
                        Warn("Muzzle +Z doğrultusunu namlu ile karşılaştırın.");
                }
                Transform hand = Check(weapon + ".handSocket", "Socket_Hand_R", HumanBodyBones.RightHand);
                if (hand && !Active(hand)) Warn($"{weapon} • El soketi pasif, geçici görünüm devreye girebilir.");
                if (weapon is "medkit" or "bottle")
                {
                    if (rig && (Field(weapon + ".stowSocket") || data.FindProperty(weapon + ".hideWhenStowSocketMissing")?.boolValue != true))
                        Fail($"{weapon} • Taşıma soketi boş ve hideWhenStowSocketMissing açık olmalı.");
                    continue;
                }
                Transform stow = weapon == "pistol"
                    ? Check("pistol.stowSocket", "Socket_Holster_R", HumanBodyBones.Hips)
                    : Check("axe.stowSocket", "Socket_Back", HumanBodyBones.Chest);
                if (hand && hand == stow) Fail($"{weapon} • El ve taşıma soketi aynı.");
            }

            Transform Check(string field, string name, HumanBodyBones bone)
            {
                Transform target = Field(field);
                var matches = nodes.Where(t => t.name == name).ToArray();
                if (!target && matches.Length > 1) Warn($"{field} • {matches.Length} adet {name}. İlk eşleşme kullanılır.");
                if (!target) target = matches.FirstOrDefault();
                string human = HumanTrait.BoneName[(int)bone];
                bool mapped = bones.TryGetValue(human, out string boneName);
                if (!target)
                {
                    if (fallback && mapped) Unknown($"{field} • {name} yok. {human} çalışma zamanı yedeği denenmedi.");
                    else Warn($"{field} • {name} bulunamadı. {human} bağlantısını inceleyin.");
                    return null;
                }
                if (!target.IsChildOf(model) || visuals.Any(v => target.IsChildOf(v)))
                    Fail($"{field} • {At(target)} model dışında veya silahın altında.");
                else
                {
                    if (target.name != name) Warn($"{field} • Özel atama {target.name}, varsayılan {name}.");
                    bool found = false;
                    for (var parent = target.parent; parent && parent.IsChildOf(model); parent = parent.parent)
                        if (mapped && parent.name == boneName) found = true;
                    if (mapped && !found) Warn($"{field} → {At(target)} • Beklenen üst kemik {boneName} bulunamadı.");
                    else if (found) Pass($"{field} → {At(target)} • {human}");
                    else Unknown($"{field} → {At(target)} • {human} üst kemiği doğrulanamadı.");
                }
                return target;
            }
        }
    }
}
