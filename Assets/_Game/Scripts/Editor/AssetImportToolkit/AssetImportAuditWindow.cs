using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TheLastSignal.EditorTools.AssetImportToolkit
{
    internal enum Profile { Environment, Player, Runner, Listener }

    internal sealed class AssetImportAuditWindow : EditorWindow
    {
        [MenuItem("The Last Signal/Asset Import Audit")]
        private static void Open() => GetWindow<AssetImportAuditWindow>("Asset Import Audit");

        private Profile profile;
        private readonly List<string> lines = new();
        private readonly List<string> issues = new();
        private Vector2 scroll;
        private int page;
        private bool issuesOnly;
        [NonSerialized] private string summary;
        private const int PageSize = 60;

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Project penceresinde asset veya klasör seçin. Alt klasörler dahildir. " +
                "Aynı profil tüm seçime uygulanır. Tarama salt okunurdur.", MessageType.Info);
            profile = (Profile)EditorGUILayout.EnumPopup("Profil", profile);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode ||
                                              EditorApplication.isCompiling || EditorApplication.isUpdating))
                if (GUILayout.Button("Seçimi denetle")) Scan();

            if (summary == null) return;
            EditorGUILayout.LabelField(summary, EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("Tüm raporu kopyala"))
                EditorGUIUtility.systemCopyBuffer = summary + "\n" + string.Join("\n", lines);

            bool filter = EditorGUILayout.ToggleLeft("PASS satırlarını gizle", issuesOnly);
            if (filter != issuesOnly) { issuesOnly = filter; page = 0; scroll = default; }
            var rows = issuesOnly ? issues : lines;
            int pages = Mathf.Max(1, (rows.Count + PageSize - 1) / PageSize);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Önceki") && page > 0) { page--; scroll = default; }
            GUILayout.Label($"{page + 1} / {pages}");
            if (GUILayout.Button("Sonraki") && page + 1 < pages) { page++; scroll = default; }
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (string line in rows.Skip(page * PageSize).Take(PageSize))
                GUILayout.Label(line, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        private void Scan()
        {
            lines.Clear();
            issues.Clear();
            page = 0;
            scroll = default;
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            int scanned = 0, skipped = 0, visited = 0;
            try
            {
                foreach (Object item in Selection.objects)
                {
                    string path = AssetDatabase.GetAssetPath(item);
                    if (!EditorUtility.IsPersistent(item) || string.IsNullOrEmpty(path) ||
                        !(path == "Assets" || path.StartsWith("Assets/")))
                    {
                        lines.Add($"[NOT VERIFIED] {item.name} • Assets dışındaki seçim atlandı.");
                        continue;
                    }
                    if (!AssetDatabase.IsValidFolder(path)) paths.Add(path);
                    else
                        foreach (string id in AssetDatabase.FindAssets("", new[] { path }))
                        {
                            string child = AssetDatabase.GUIDToAssetPath(id);
                            if (!AssetDatabase.IsValidFolder(child)) paths.Add(child);
                        }
                }

                foreach (string path in paths)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Asset Import Audit", path, (float)visited / paths.Count))
                    {
                        lines.Add($"[NOT VERIFIED] Tarama iptal edildi. Kalan dosya sayısı {paths.Count - visited}.");
                        break;
                    }
                    visited++;
                    try
                    {
                        Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
                        if (type == null) { lines.Add($"[NOT VERIFIED] {path} • Tür okunamadı."); continue; }
                        if (!AssetAudit.Supports(type)) { skipped++; continue; }
                        scanned++;
                        new AssetAudit(profile, path, lines).Inspect(AssetDatabase.LoadMainAssetAtPath(path));
                    }
                    catch (Exception ex) { lines.Add($"[NOT VERIFIED] {path} • Eksik tarama • {ex.Message}"); }
                }
            }
            catch (Exception ex) { lines.Add($"[NOT VERIFIED] Tarama kesildi • {ex.Message}"); }
            finally { EditorUtility.ClearProgressBar(); }
            if (scanned == 0) lines.Add("[NOT VERIFIED] Seçimde denetlenebilen asset yok.");
            if (skipped > 0) lines.Add($"[NOT VERIFIED] Desteklenmeyen türlerden {skipped} dosya atlandı.");
            issues.AddRange(lines.Where(x => !x.StartsWith("[PASS]")));
            int Count(string label) => lines.Count(x => x.StartsWith($"[{label}]"));
            summary = $"{profile} • {scanned} asset • PASS {Count("PASS")}   WARNING {Count("WARNING")}   " +
                      $"FAIL {Count("FAIL")}   NOT VERIFIED {Count("NOT VERIFIED")}";
        }
    }

    internal sealed partial class AssetAudit
    {
        private readonly Profile profile;
        private readonly string path;
        private readonly List<string> lines;
        private bool Character => profile != Profile.Environment;
        private bool Player => profile == Profile.Player;

        internal AssetAudit(Profile profile, string path, List<string> lines)
        {
            this.profile = profile;
            this.path = path;
            this.lines = lines;
        }

        private void Pass(string text) => lines.Add($"[PASS] {path} • {text}");
        private void Warn(string text) => lines.Add($"[WARNING] {path} • {text}");
        private void Fail(string text) => lines.Add($"[FAIL] {path} • {text}");
        private void Unknown(string text) => lines.Add($"[NOT VERIFIED] {path} • {text}");

        internal static bool Supports(Type type) => type == typeof(GameObject) || type == typeof(Material) ||
            type == typeof(Mesh) || type == typeof(Avatar) || type == typeof(AnimationClip) ||
            typeof(Texture).IsAssignableFrom(type) || typeof(RuntimeAnimatorController).IsAssignableFrom(type);

        internal void Inspect(Object asset)
        {
            switch (asset)
            {
                case GameObject root:
                    InspectPrefab(root);
                    if (Character) InspectCharacter(root);
                    break;
                case RuntimeAnimatorController controller when Character:
                    InspectController(controller, null);
                    Unknown("Tek başına controller • Avatar, Animator, root motion ve soketler için prefab seçin.");
                    break;
                case RuntimeAnimatorController _:
                    Unknown("Controller için karakter profili seçin.");
                    break;
                case Avatar avatar: InspectAvatar(avatar); break;
                case AnimationClip clip: InspectClip(clip); break;
                case Material material: InspectMaterial(material); break;
                case Texture texture: InspectTexture(texture); break;
                case Mesh mesh: InspectMesh(mesh); break;
                default: Unknown("Ana asset yüklenemedi."); break;
            }
        }
    }
}
