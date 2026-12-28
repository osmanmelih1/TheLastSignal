using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    internal sealed class IntegrationWindow : EditorWindow
    {
        internal static readonly string[] Items = { "Pistol", "Axe", "Medkit", "Bottle" };
        readonly GameObject[] gear = new GameObject[Items.Length];
        readonly Dictionary<string, AnimationClip> clips = new();
        Role role;
        GameObject source, model;
        AnimatorController controller;
        DefaultAsset folder;
        Vector3 offset;
        float scale = 1, yaw;
        int page;
        bool hide, pistolReviewed;
        string preview, report = "";
        AlignmentPreview alignment;
        Vector2 inputs, results;

        [MenuItem("The Last Signal/Animation Integration")]
        static void Open()
        {
            var window = GetWindow<IntegrationWindow>("Animation Integration");
            window.minSize = new Vector2(490, 540);
        }

        static T Pick<T>(string label, T value) where T : Object =>
            (T)EditorGUILayout.ObjectField(label, value, typeof(T), false);

        void OnGUI()
        {
            bool busy = EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating;
            using (new EditorGUI.DisabledScope(busy))
            {
                EditorGUI.BeginChangeCheck();
                var next = (Role)EditorGUILayout.EnumPopup("Profil", role);
                if (next != role)
                {
                    role = next;
                    source = model = null;
                    controller = null;
                    offset = Vector3.zero;
                    yaw = 0;
                    scale = 1;
                    clips.Clear();
                    Array.Clear(gear, 0, gear.Length);
                    hide = false;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    source = Pick("Gameplay prefabı", source);
                    if (GUILayout.Button("Yerel prefab", GUILayout.Width(105)))
                    {
                        string dir = role == Role.Player ? "Player" : "Enemies";
                        source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Prefabs/{dir}/{role}.prefab");
                        GUI.changed = true;
                    }
                }
                folder = Pick("Yeni çıktı klasörü", folder);
                controller = Pick("Controller", controller);
                page = GUILayout.Toolbar(page, new[] { "1   Controller", "2   Prefab ve soketler", "3   Denetim" });
                inputs = EditorGUILayout.BeginScrollView(inputs, GUILayout.Height(position.height * 0.4f));
                if (page == 0)
                {
                    EditorGUILayout.HelpBox("Gerçek Humanoid klipleri seçin. * isteğe bağlı. Prefab boşsa yerel varsayılanlar kullanılır.", MessageType.Info);
                    var schema = new AnimationProfile(role, null, new Report());
                    foreach (var key in schema.Slots)
                    {
                        clips.TryGetValue(key, out var clip);
                        clips[key] = Pick(key + (AnimationProfile.Optional(key) ? " *" : ""), clip);
                    }
                }
                else if (page == 1)
                {
                    EditorGUILayout.HelpBox("Önizleme yalnız geçici sahnede çalışır. Yeni varyant için ayrı onay gerekir.", MessageType.Info);
                    model = Pick("Humanoid model", model);
                    offset = EditorGUILayout.Vector3Field("Köke göre konum (m)", offset);
                    scale = EditorGUILayout.FloatField("Ölçek çarpanı", scale);
                    yaw = EditorGUILayout.FloatField("Ek Y dönüşü (°)", yaw);
                    hide = EditorGUILayout.ToggleLeft("Varyantta tanınan geçici gövde Renderer'larını kapat", hide);
                    if (role == Role.Player)
                    {
                        for (int i = 0; i < Items.Length; i++) gear[i] = Pick(Items[i] + " (isteğe bağlı)", gear[i]);
                        EditorGUILayout.HelpBox("Dört görseli WeaponSocketRig yönetir. Medkit ve Bottle yalnız elde görünür. Pistol için Muzzle ve tek tabanca kontrolü gerekli.", MessageType.Info);
                    }
                }
                else EditorGUILayout.HelpBox("Seçili controller'ı veya gameplay alanına koyduğunuz entegre prefabın kendi Animator'ını denetleyin. Tek katmanlı araç şeması beklenir.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                if (EditorGUI.EndChangeCheck())
                {
                    preview = null;
                    pistolReviewed = false;
                    report = "";
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (page == 0)
                    {
                        if (GUILayout.Button("Controller önizle")) Run(p => Build(p, false));
                        using (new EditorGUI.DisabledScope(preview == null))
                            if (GUILayout.Button("Yeni controller…")) Run(p => Build(p, true));
                    }
                    else if (page == 1)
                    {
                        if (GUILayout.Button("Önizle")) Run(p => Assemble(p, false));
                        if (gear[0]) pistolReviewed = GUILayout.Toggle(pistolReviewed, "Çift silah riskini okudum");
                        using (new EditorGUI.DisabledScope(preview == null || (gear[0] && !pistolReviewed)))
                            if (GUILayout.Button("Yeni varyant…")) Run(p => Assemble(p, true));
                    }
                    else
                    {
                        if (GUILayout.Button("Controller denetle")) Run(p => new ControllerGraph(p).Validate(controller));
                        if (GUILayout.Button("Bağlı prefabı denetle")) Run(AuditPrefab);
                    }
                }
            }
            if (busy) EditorGUILayout.HelpBox("Edit Mode ve boşta Editor gerekli.", MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(preview != null ? "Önizleme • kayıt yapılmadı" : "Entegrasyon raporu", EditorStyles.boldLabel);
                if (GUILayout.Button("Raporu kopyala", GUILayout.Width(130))) EditorGUIUtility.systemCopyBuffer = report;
            }
            results = EditorGUILayout.BeginScrollView(results);
            if (preview != null && page == 1) alignment?.Draw();
            GUILayout.Label(report, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        void Run(Action<AnimationProfile> work)
        {
            var log = new Report();
            try
            {
                var profile = new AnimationProfile(role, source, log);
                work(profile);
            }
            catch (Exception ex)
            {
                log.Error(ex.Message);
                log.Warn("Hedef oluşturulduysa inceleyin. Araç dosya silmez veya üzerine yazmaz.");
            }
            if (log.Errors > 0) preview = null;
            report = $"Hata sayısı • {log.Errors}\n" + log;
            results = Vector2.zero;
        }

        void Build(AnimationProfile p, bool save)
        {
            string approved = preview;
            preview = null;
            foreach (var key in p.Slots)
            {
                var clip = clips[key];
                p.CheckClip(key, clip);
                if (!clip) continue;
                p.Log.Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long id),
                    $"{key} klip kimliği okunamadı.");
                p.Log.Info($"{guid}/{id} • {AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(clip))}");
            }
            if (p.Player && p.Parameters.Values.Any(v => v.name == "RescueClimb"))
                p.Log.Error("RescueClimb adı RescueShot için ayrılmıştır.");
            if (p.Log.Errors != 0) return;
            string path = Destination(".controller");
            RequireVacant(path);
            p.Log.Info($"Controller • {path} • Locomotion / Any State → Death (ilk ve terminal)");
            if (source) p.Log.Info($"Kaynak • {AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(source))}");
            if (p.Player)
                p.Log.Info($"Crouch Walk eşiği {p.CrouchSpeed:F4} • Heal Trigger • RescueClimb Bool {(clips["RescueClimb"] ? "var" : "yok")}");
            if (!save) { preview = p.Log.ToString(); return; }
            p.Log.Require(approved != null && approved == p.Log.ToString(), "Controller önizlemesini yenileyin.");
            if (!Confirm(path)) { p.Log.Info("İptal edildi."); return; }
            var created = new ControllerGraph(p).Create(path, clips);
            if (!created) return;
            controller = created;
            new ControllerGraph(p).Validate(created);
            if (p.Log.Errors == 0) p.Log.Info("Yeni controller grafiği doğrulandı.");
        }

        void Assemble(AnimationProfile p, bool save)
        {
            string approved = preview;
            preview = null;
            string path = Destination(".prefab");
            RequireVacant(path);
            if (save && (approved == null || !Confirm(path))) { p.Log.Info("İptal edildi."); return; }
            p.Log.Info($"Yerleşim • {offset:F5} × {scale:R} • Y {yaw:R}° • geçici gövdeyi gizle {hide}");
            if (controller)
            {
                string file = AssetDatabase.GetAssetPath(controller);
                p.Log.Info($"{file} • {AssetDatabase.GetAssetDependencyHash(file)}");
            }
            var plan = new CharacterPlan(p, controller);
            plan.Run(source, model, offset, scale, yaw, hide, gear, path, save ? approved : null);
            alignment = plan.Preview;
            if (!save && p.Log.Errors == 0) preview = p.Log.ToString();
        }

        string Destination(string suffix)
        {
            string dir = AssetDatabase.GetAssetPath(folder);
            if (string.IsNullOrEmpty(dir) || !(dir == "Assets" || dir.StartsWith("Assets/", StringComparison.Ordinal)) ||
                !AssetDatabase.IsValidFolder(dir) || dir.Split('/').Any(s => s.Equals("Editor", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Assets altında, Editor dışındaki mevcut bir çıktı klasörünü seçin.");
            return $"{dir}/TLS_{role}{suffix}";
        }

        internal static void RequireVacant(string path)
        {
            if (File.Exists(path) || File.Exists(path + ".meta") || Directory.Exists(path) ||
                !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
                throw new IOException($"Hedef dolu. Üzerine yazılmadı • {path}");
        }

        static bool Confirm(string path) => EditorUtility.DisplayDialog("Yeni asset oluştur",
            $"Osman bu yeni dosyayı onayladı mı?\n{path}\nKaynak assetler korunur.", "Onayla ve oluştur", "İptal");

        void AuditPrefab(AnimationProfile p)
        {
            var log = p.Log;
            log.Require(source, "Gameplay alanına entegre prefabı koyun.");
            var driver = AnimationProfile.Find(source, p.Driver);
            var all = source.GetComponentsInChildren<Animator>(true);
            log.Require(driver && all.Length == 1, "Tek Animator ve kökte sürücü gerekli. NPC Topple durumunu kontrol edin.");
            var a = all[0];
            var assigned = AnimationProfile.Reference(driver, "animator");
            if (!assigned) log.Warn("Sürücü ilk aktif Animator'ı arayacak. Açık referans önerilir.");
            if ((assigned && assigned != a) || !driver.enabled || !a.enabled ||
                a.GetComponentsInParent<Transform>(true).Any(t => !t.gameObject.activeSelf))
                log.Error("Sürücü veya Animator bağı geçersiz. NPC ölümünde Topple riski.");
            var visual = AnimationProfile.Reference(AnimationProfile.Find(source, p.Owner), "visual") as Transform;
            if (!visual || visual == source.transform || !a.transform.IsChildOf(visual)) log.Error("Animator Visual altında olmalı.");
            if (a.applyRootMotion) log.Error("Apply Root Motion açık.");
            if (!a.avatar || !a.avatar.isHuman || !a.avatar.isValid) log.Error("Geçersiz Humanoid Avatar.");
            if (a.transform.lossyScale != Vector3.one) log.Warn($"Retarget ölçeği • {a.transform.lossyScale}");
            if (p.Player) CharacterPlan.AuditEquipment(source, a, log);
            if (a.runtimeAnimatorController is AnimatorController bound) new ControllerGraph(p).Validate(bound);
            else log.Error("Standart AnimatorController gerekli. NPC Death ve Topple doğrulanamadı.");
        }
    }
}
