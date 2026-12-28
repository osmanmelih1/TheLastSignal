// The Last Signal: Player, Runner ve Listener modellerini mevcut gameplay prefablarina baglayan editor araci.
// Yalniz su dosyalari degistirir: Player.prefab, Runner.prefab, Listener.prefab. Koda, sahneye, collider'a, NavMesh'e dokunmaz.
// Her islemden once prefabin kopyasi proje kokundeki C2_Yedek klasorune yazilir. Tekrar calistirmak zararsizdir.
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools.C2
{
    public static class TLSKarakterBagla
    {
        const string Menu = "The Last Signal/Karakterleri Bagla/";
        const string Art = "Assets/_Game/Art/";
        const string Holder = "TLS_Model";
        static readonly string[] Stand = { "Visual", "Body", "Face", "Ear_L", "Ear_R" };

        [MenuItem(Menu + "1 Runner'i bagla")] public static void Runner() => Npc("Assets/_Game/Prefabs/Enemies/Runner.prefab", "TLS_Runner");
        [MenuItem(Menu + "2 Player'i bagla")] public static void Player() => PlayerAt("Assets/_Game/Prefabs/Player/Player.prefab");
        [MenuItem(Menu + "3 Listener'i bagla")] public static void Listener() => Npc("Assets/_Game/Prefabs/Enemies/Listener.prefab", "TLS_ListenerB");
        [MenuItem(Menu + "Geri al (kapsullere don)")]
        public static void Undo()
        {
            foreach (var p in new[] { "Assets/_Game/Prefabs/Enemies/Runner.prefab", "Assets/_Game/Prefabs/Player/Player.prefab", "Assets/_Game/Prefabs/Enemies/Listener.prefab" })
                Edit(p, null, (root, log) =>
                {
                    var holder = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Holder);
                    if (!holder) { log.AppendLine("bagli model yok"); return false; }
                    UnityEngine.Object.DestroyImmediate(holder.gameObject); Placeholders(root, true, log);
                    Set(root, "PlayerAnimationDriver", "animator", null, log); Set(root, "PlayerAnimationDriver", "facing", null, log); Set(root, "AgentAnimationDriver", "animator", null, log); Set(root, "WeaponSocketRig", "modelRoot", null, log);
                    foreach (var m in new[] { "pistol", "axe", "medkit", "bottle" }) Set(root, "WeaponSocketRig", m + ".visual", null, log);
                    return true;
                });
        }

        static void Npc(string prefab, string model) => Edit(prefab, model, (root, log) =>
        {
            var an = Attach(root, model, Vector3.zero, Vector3.one, log); if (!an) return false;
            return Set(root, "AgentAnimationDriver", "animator", an, log);
        });

        static void PlayerAt(string prefab) => Edit(prefab, "TLS_Player", (root, log) =>
        {
            var visual = root.transform.Find("Visual"); if (!visual) { log.AppendLine("HATA: Visual yok"); return false; }
            Vector3 s = visual.localScale, p = visual.localPosition;     // tasiyici, Visual'in olcegini ve yuksekligini geri alir
            var an = Attach(root, "TLS_Player", new Vector3(-p.x / s.x, -p.y / s.y, -p.z / s.z), new Vector3(1 / s.x, 1 / s.y, 1 / s.z), log); if (!an) return false;
            bool ok = Set(root, "PlayerAnimationDriver", "animator", an, log) & Set(root, "PlayerAnimationDriver", "facing", visual, log) & Set(root, "WeaponSocketRig", "modelRoot", an.transform, log);
            foreach (var (field, path) in new[] { ("pistol", Art + "Weapons/WPN_Pistol_Modern/WPN_Pistol_Modern.prefab"), ("axe", Art + "Weapons/WPN_Axe_Wooden/WPN_Axe_Wooden.prefab"), ("medkit", Art + "HeldItems/ITEM_Medkit_Hand.prefab"), ("bottle", Art + "HeldItems/ITEM_Bottle_Hand.prefab") })
            {
                var item = AssetDatabase.LoadAssetAtPath<GameObject>(path); if (!item) { log.AppendLine($"not: {path} projede yok, {field} gorseli bos kaldi"); continue; }
                Set(root, "WeaponSocketRig", field + ".visual", item.transform, log, true);
            }
            return ok;
        });

        static Animator Attach(GameObject root, string model, Vector3 pos, Vector3 scale, StringBuilder log)
        {
            var visual = root.transform.Find("Visual"); var art = AssetDatabase.LoadAssetAtPath<GameObject>($"{Art}Characters/{model}/{model}.prefab");
            if (!visual || !art) { log.AppendLine($"HATA: {(visual ? model + ".prefab projede yok, once model paketini ac" : "Visual yok")}"); return null; }
            var old = visual.Find(Holder); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var ctl = art.GetComponentInChildren<Animator>(true).runtimeAnimatorController as UnityEditor.Animations.AnimatorController; int empty = ctl ? ctl.layers.Sum(l => Empty(l.stateMachine)) : -1;
            if (empty != 0) { log.AppendLine(empty < 0 ? "HATA: modelin controller'i projede yok" : $"HATA: controller'da {empty} klip referansi bos. Once klip paketini ice aktar"); return null; }
            var other = root.GetComponentsInChildren<Animator>(true).FirstOrDefault();
            if (other)
            {
                // model elle ya da gecici bir controller ile baglanmis: ayni model ise yerinde kalir, yalniz controller degisir
                if (other.avatar != art.GetComponentInChildren<Animator>(true).avatar) { log.AppendLine($"HATA: '{other.name}' uzerinde baska bir modelin Animator'u var, dokunulmadi"); return null; }
                log.AppendLine($"model zaten bagli: '{other.name}', eski controller {(other.runtimeAnimatorController ? other.runtimeAnimatorController.name : "yok")} -> {ctl.name}"); other.runtimeAnimatorController = ctl; other.applyRootMotion = false; Placeholders(root, false, log); return other;
            }
            var holder = new GameObject(Holder).transform; holder.SetParent(visual, false); holder.localPosition = pos; holder.localScale = scale;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(art, holder); g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity;
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.layer;
            var an = g.GetComponent<Animator>(); an.applyRootMotion = false; Placeholders(root, false, log);
            log.AppendLine($"model: {model}, avatar {(an.avatar && an.avatar.isValid && an.avatar.isHuman ? "gecerli" : "GECERSIZ")}, controller {(an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "YOK")}, klip {(an.runtimeAnimatorController ? an.runtimeAnimatorController.animationClips.Distinct().Count(c => c) : 0)}"); return an;
        }

        static int Empty(UnityEditor.Animations.AnimatorStateMachine m) => m.states.Count(s => Hole(s.state.motion) && s.state.name != "Empty") + m.stateMachines.Sum(x => Empty(x.stateMachine));
        static bool Hole(Motion m) => !m || (m is UnityEditor.Animations.BlendTree t && (t.children.Length == 0 || t.children.Any(c => Hole(c.motion))));

        static void Placeholders(GameObject root, bool on, StringBuilder log)
        {
            var visual = root.transform.Find("Visual"); if (!visual) return;
            foreach (var r in visual.GetComponentsInChildren<MeshRenderer>(true)) { if (!Stand.Contains(r.name) || r.GetComponentsInParent<Transform>(true).Any(t => t.name == Holder)) continue; r.enabled = on; log.AppendLine($"kapsul parcasi {r.name}: {(on ? "acildi" : "gizlendi")}"); }
        }

        static bool Set(GameObject root, string type, string field, UnityEngine.Object value, StringBuilder log, bool keep = false)
        {
            var c = root.GetComponents<MonoBehaviour>().FirstOrDefault(x => x && x.GetType().Name == type); if (!c) return false;
            var so = new SerializedObject(c); var p = so.FindProperty(field); if (p == null || p.propertyType != SerializedPropertyType.ObjectReference) { log.AppendLine($"not: {type}.{field} alani yok"); return false; }
            if (keep && p.objectReferenceValue) { log.AppendLine($"{type}.{field}: dolu, dokunulmadi"); return true; }
            p.objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo(); bool ok = p.objectReferenceValue == value; log.AppendLine($"{type}.{field} = {(value ? value.name : "bos")}{(ok ? "" : "  HATA: atanamadi")}"); return ok;
        }

        static void Edit(string path, string model, Func<GameObject, StringBuilder, bool> work)
        {
            var log = new StringBuilder($"[Karakterleri Bagla] {path}\n"); if (!File.Exists(path)) { Debug.LogWarning(log.Append("prefab bulunamadi")); return; }
            var root = PrefabUtility.LoadPrefabContents(path); bool ok = false;
            try
            {
                ok = work(root, log);
                if (ok) { Directory.CreateDirectory("C2_Yedek"); File.Copy(path, $"C2_Yedek/{Path.GetFileNameWithoutExtension(path)}_{DateTime.Now:yyyyMMdd_HHmmss}.prefab", true); PrefabUtility.SaveAsPrefabAsset(root, path, out ok); }
            }
            catch (Exception e) { log.AppendLine("HATA: " + e.Message); ok = false; }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            log.AppendLine(ok ? "TAMAM, prefab kaydedildi" : "KAYDEDILMEDI, prefab degismedi"); if (ok) Debug.Log(log); else Debug.LogWarning(log);
        }
    }
}
