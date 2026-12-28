using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static TheLastSignal.EditorTools.AnimationIntegration.AnimationProfile;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    internal sealed partial class CharacterPlan
    {
        const string Rig = "TheLastSignal.Player.WeaponSocketRig";
        static readonly string[] Sockets = { "Socket_Hand_R", "Socket_Holster_R", "Socket_Back" };
        static readonly HumanBodyBones[] Bones = { HumanBodyBones.RightHand, HumanBodyBones.Hips, HumanBodyBones.Chest };

        static void CheckVisual(Transform item, bool pistol, Report log)
        {
            // WeaponSocketRig ignores the visual root's own activeSelf when deciding ownership.
            bool VisiblePart(Renderer r)
            {
                if (!r.enabled) return false;
                for (var t = r.transform; t != item; t = t.parent)
                    if (!t.gameObject.activeSelf) return false;
                return true;
            }
            if (!item.GetComponentsInChildren<Renderer>(true).Any(VisiblePart))
                log.Error($"{item.name} • Görünür Renderer yok. WeaponFeedback geçici görünümü kullanabilir.");
            if (!pistol) return;
            var muzzles = item.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Muzzle").ToArray();
            if (muzzles.Length != 1 || muzzles[0] == item)
            {
                log.Error("Pistol altında tek Muzzle gerekli. Eksikse WeaponFeedback namlu efektini WeaponPivot üzerinden verir.");
                return;
            }
            var muzzle = muzzles[0];
            var forward = item.InverseTransformDirection(muzzle.forward);
            log.Info($"Muzzle • kavramaya göre {item.InverseTransformPoint(muzzle.position):F3} • yön {forward:F3}");
            if (forward.z < 0.95f) log.Warn("Muzzle +Z yönü tabanca ekseniyle uyuşmuyor. Namlu ucunu ve VFX yönünü inceleyin.");
        }

        void Equipment(GameObject[] gear)
        {
            log.Info("WeaponFeedback • ShowsInHand doğruysa geçici görünüm kapanır. Medkit ve Bottle elde değilken gizlenir.");
            if (gear[0]) log.Warn("Pistol • tek tabanca, gömülü silah ve MuzzleInHand efektini Play Mode'da doğrulayın.");
            var rig = Presentation(Rig);
            var type = rig.GetType();
            log.Require(type.GetMethod("ShowsInHand")?.ReturnType == typeof(bool) &&
                type.GetProperty("MuzzleInHand")?.PropertyType == typeof(Transform) &&
                type.GetField("MuzzleName")?.GetRawConstantValue() as string == "Muzzle",
                "WeaponSocketRig görünürlük veya Muzzle API'si uyumsuz.");
            string[] fields = { "HandSocketName", "HolsterSocketName", "BackSocketName" };
            for (int i = 0; i < fields.Length; i++)
            {
                var field = rig.GetType().GetField(fields[i]);
                log.Require(field != null && field.IsLiteral && field.GetRawConstantValue() as string == Sockets[i],
                    $"WeaponSocketRig API uyumsuzluğu • {fields[i]}");
            }
            Connect(rig, "modelRoot", animator.transform);
            var nodes = root.GetComponentsInChildren<Transform>(true);
            foreach (var t in nodes)
            {
                if (t.name is "WeaponPivot" or "Stand-in pistol") log.Error("Mevcut geçici silah ile WeaponFeedback çakışabilir.");
                if (t.GetComponent<Renderer>() && new[] { "pistol", "axe", "gun", "weapon" }.Any(k =>
                    t.name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0))
                    log.Warn($"Olası gömülü silah • {t.name}");
            }
            var sockets = new Transform[Sockets.Length];
            for (int i = 0; i < Sockets.Length; i++)
            {
                string name = Sockets[i];
                var bone = animator.GetBoneTransform(Bones[i]);
                var matches = nodes.Where(t => t.name == name).ToArray();
                log.Require(bone && matches.Length <= 1, $"{name} mükerrer veya {Bones[i]} erişilemiyor.");
                var socket = matches.Length == 0 ? Child(bone, name) : matches[0];
                log.Require(socket.IsChildOf(bone) && socket != bone && socket.gameObject.activeInHierarchy &&
                    !socket.GetComponentInChildren<Renderer>(true), $"{name} yanlış kemikte, dolu veya pasif.");
                sockets[i] = socket;
                log.Info($"{name} → {Bones[i]} • {(matches.Length == 0 ? "yeni" : "korunur")}");
            }

            log.Require(gear.Where(g => g).Distinct().Count() == gear.Count(g => g),
                "Bir görsel birden çok ekipmana atanamaz.");
            for (int i = 0; i < gear.Length; i++)
            {
                string key = IntegrationWindow.Items[i];
                string mount = key.ToLowerInvariant();
                var stow = i < 2 ? sockets[i + 1] : null;
                var parent = stow ? stow : sockets[0];
                Transform item = null;
                if (gear[i])
                {
                    CheckArt(gear[i], false);
                    log.Require(!gear[i].GetComponentsInChildren<Transform>(true).Any(t => Sockets.Contains(t.name)),
                        $"{key} içinde mükerrer soket var.");
                    var obj = Instance(gear[i]);
                    Mount(obj, parent);
                    obj.SetActive(false);
                    Record(obj);
                    item = obj.transform;
                    CheckVisual(item, i == 0, log);
                    log.Info($"{key} • {item.name} → {parent.name} • başlangıçta pasif");
                }
                else log.Warn($"{key} görseli seçilmedi.");
                Connect(rig, mount + ".handSocket", sockets[0]);
                Connect(rig, mount + ".stowSocket", stow);
                Connect(rig, mount + ".visual", item);
            }
        }

        internal static void AuditEquipment(GameObject candidate, Animator a, Report log)
        {
            var rig = Find(candidate, Rig);
            if (!rig || !rig.enabled) { log.Error("Kökte aktif WeaponSocketRig yok."); return; }
            var nodes = candidate.GetComponentsInChildren<Transform>(true);
            foreach (var name in Sockets)
            {
                int count = nodes.Count(t => t.name == name);
                if (count > 1) log.Error($"Mükerrer soket • {name}");
                if (count == 0) log.Warn($"Hazır soket yok • {name}");
            }
            var model = Reference(rig, "modelRoot") as Transform;
            if (!model || !a.transform.IsChildOf(model)) log.Warn("WeaponSocketRig.modelRoot ve Animator eşleşmesini doğrulayın.");
            if (nodes.Any(t => t.name is "WeaponPivot" or "Stand-in pistol"))
                log.Warn("Mevcut geçici tabanca ile WeaponFeedback çift görünüm riski.");
            var visuals = new System.Collections.Generic.List<Transform>();
            foreach (string label in IntegrationWindow.Items)
            {
                string key = label.ToLowerInvariant();
                var item = Reference(rig, key + ".visual") as Transform;
                if (!item) log.Warn($"{key} • Geçici görünümü kontrol edin.");
                else
                {
                    if (visuals.Any(t => t.IsChildOf(item) || item.IsChildOf(t)))
                        log.Error($"{key} • Ortak veya iç içe görsel.");
                    visuals.Add(item);
                    CheckVisual(item, key == "pistol", log);
                }
                var hand = Reference(rig, key + ".handSocket") as Transform;
                var stow = Reference(rig, key + ".stowSocket") as Transform;
                if (!hand || !hand.IsChildOf(a.transform) || hand.name != Sockets[0])
                    log.Warn($"{key} • El soketini ve ShowsInHand sonucunu kontrol edin.");
                if (key is "medkit" or "bottle")
                {
                    if (stow || !HideWhenStowed(rig, key)) log.Error($"{key} • Elde değilken gizlenmeli.");
                }
                else if (!stow || hand == stow || !stow.IsChildOf(a.transform) || stow.name != Sockets[key == "pistol" ? 1 : 2])
                    log.Warn($"{key} • Taşıma soketini doğrulayın.");
            }
        }

        static bool HideWhenStowed(MonoBehaviour rig, string mount)
        {
            using var data = new SerializedObject(rig);
            return data.FindProperty(mount + ".hideWhenStowSocketMissing")?.boolValue == true;
        }

        void VerifyEquipment(GameObject candidate, Animator a, GameObject[] gear)
        {
            var rig = Find(candidate, Rig);
            log.Require(rig && rig.enabled && Reference(rig, "modelRoot") == a.transform, "WeaponSocketRig modelRoot hatalı.");
            var nodes = a.GetComponentsInChildren<Transform>(true);
            var hand = nodes.Single(t => t.name == Sockets[0]);
            for (int i = 0; i < gear.Length; i++)
            {
                var socket = i < 2 ? nodes.Single(t => t.name == Sockets[i + 1]) : null;
                var mount = IntegrationWindow.Items[i].ToLowerInvariant();
                var item = Reference(rig, mount + ".visual") as Transform;
                log.Require(Reference(rig, mount + ".handSocket") == hand &&
                    Reference(rig, mount + ".stowSocket") == socket &&
                    (socket || HideWhenStowed(rig, mount)) &&
                    (gear[i] ? item && item.parent == (socket ? socket : hand) && !item.gameObject.activeSelf : !item),
                    $"{mount} bağlantıları doğrulanamadı.");
            }
        }
    }
}
