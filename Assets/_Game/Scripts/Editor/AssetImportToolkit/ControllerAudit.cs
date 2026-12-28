using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Param = UnityEngine.AnimatorControllerParameterType;

namespace TheLastSignal.EditorTools.AssetImportToolkit
{
    internal sealed partial class AssetAudit
    {
        private void InspectController(RuntimeAnimatorController controller, SerializedObject driver)
        {
            var overrides = new Dictionary<AnimationClip, AnimationClip>();
            if (controller is AnimatorOverrideController wrapper)
            {
                var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                wrapper.GetOverrides(pairs);
                foreach (var pair in pairs)
                    if (pair.Key && pair.Value) overrides[pair.Key] = pair.Value;
                controller = wrapper.runtimeAnimatorController;
            }
            if (!controller) { Fail("Animator Controller tabanı yok."); return; }
            if (controller is not AnimatorController ac) { Unknown("Controller yapısı çözümlenemedi."); return; }
            var parameters = ac.parameters;
            var used = new HashSet<string>();
            string Check(string field, string fallback, Param type)
            {
                var property = driver?.FindProperty(field);
                if (driver != null && property == null) Unknown($"Sürücüde {field} okunamadı. Varsayılan ad denetleniyor.");
                string name = property?.stringValue ?? fallback;
                var matches = parameters.Where(p => p.name == name).ToArray();
                string label = $"{ac.name} • {field} → '{name}' ({type})";
                if (matches.Length == 0 && field == "listeningBool" && profile == Profile.Runner) return name;
                if (string.IsNullOrEmpty(name) || !used.Add(name)) Fail(label + " • Boş veya tekrar eden bağ.");
                else if (matches.Length != 1) Fail($"{label} • Eşleşme sayısı {matches.Length}.");
                else if (matches[0].type != type) Fail($"{label} • Bulunan tür {matches[0].type}.");
                else if (field == "armedInt" && matches[0].defaultInt is < 0 or > 4) Fail(label + " • Armed 0–4 olmalı.");
                else if (field == "deadBool" && matches[0].defaultBool) Fail(label + " • Dead başlangıçta false olmalı.");
                else Pass(label);
                return name;
            }

            string speed = Check(Player ? "speedFloat" : "speedParameter", "Speed", Param.Float);
            Check("deadBool", "Dead", Param.Bool);
            Check("hitTrigger", "Hit", Param.Trigger);
            if (Player)
            {
                Check("moveXFloat", "MoveX", Param.Float);
                Check("moveYFloat", "MoveY", Param.Float);
                Check("aimFloat", "Aim", Param.Float);
                Check("groundedBool", "Grounded", Param.Bool);
                Check("crouchBool", "Crouch", Param.Bool);
                Check("reloadBool", "Reload", Param.Bool);
                Check("armedInt", "Armed", Param.Int);
                Check("fireTrigger", "Fire", Param.Trigger);
                Check("meleeTrigger", "Melee", Param.Trigger);
                Check("throwTrigger", "Throw", Param.Trigger);
                Check("healTrigger", "Heal", Param.Trigger);
                var climb = parameters.Where(p => p.name == "RescueClimb").ToArray();
                if (climb.Length > 1 || climb.Any(p => p.type != Param.Bool || p.defaultBool) || used.Contains("RescueClimb"))
                    Fail("İsteğe bağlı RescueClimb, RescueShot için ayrılmış tek bir Bool olmalı. Başlangıç değeri false.");
            }
            else
            {
                Check("attackTrigger", "Attack", Param.Trigger);
                Check("listeningBool", "IsListening", Param.Bool);
            }
            InspectMotions(ac, speed, overrides);
        }

        private void InspectClip(AnimationClip clip)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            string detail = $"{clip.name} • {clip.length:F2} sn, Humanoid {clip.humanMotion}, döngü {clip.isLooping}, " +
                            $"Bake Into Pose (rotasyon/Y/XZ) {settings.loopBlendOrientation}/{settings.loopBlendPositionY}/{settings.loopBlendPositionXZ}";
            if (clip.empty || clip.length <= 0) Fail(detail + " • Boş veya süresiz klip.");
            else if (clip.legacy || (Character && !clip.humanMotion)) Warn(detail + " • Rig uyumunu kontrol edin.");
            else Pass(detail);
            if (Character && clip.hasRootCurves && !settings.loopBlendPositionXZ)
                Warn($"{clip.name} • Kök eğrileri var, XZ pozu sabitlenmemiş. Yerinde oynatmayı doğrulayın.");
            if (Character)
                foreach (var evt in AnimationUtility.GetAnimationEvents(clip))
                    Warn($"{clip.name} • Event {evt.functionName} ({evt.time:F3} sn). Hasar ve aksiyon çağrılarını kontrol edin.");
        }

        private void InspectMotions(AnimatorController controller, string speed, Dictionary<AnimationClip, AnimationClip> overrides)
        {
            var machines = new HashSet<AnimatorStateMachine>();
            var stack = new HashSet<BlendTree>();
            var clips = new HashSet<AnimationClip>();
            bool hasSpeedTree = false, locomotion = false;
            foreach (var layer in controller.layers)
            {
                if (layer.syncedLayerIndex >= 0) { Unknown($"{layer.name} • Senkron katman motion override'larını inceleyin."); continue; }
                Visit(layer.stateMachine);
            }

            if (clips.Count == 0) Fail("Controller içinde erişilen klip yok.");
            if (!hasSpeedTree) Warn($"'{speed}' kullanan Blend Tree bulunamadı. Yönlü veya Direct ağacı elle inceleyin.");
            else if (!locomotion) Unknown("Aynı hız ağacında üç ayrı Idle / Walk / Run klibi isimlerle doğrulanamadı.");

            string[] actions = Player
                ? new[] { "fire|shoot", "reload", "throw", "melee|axe", "crouch" }
                : profile == Profile.Listener ? new[] { "attack", "listen" } : new[] { "attack" };
            var keys = clips.Where(c => !c.empty && c.length > 0).Select(Key).ToArray();
            foreach (string action in actions.Concat(new[] { "idle", "walk", "run|sprint", "hit|hurt", "death|die|dead|dying" }))
                if (!action.Split('|').Any(token => keys.Any(k => k.Contains(token))))
                    Unknown($"Klip adlarında '{action}' bulunmadı. State ve geçişi elle inceleyin.");
            if (!Player && !clips.Any(c => !c.empty && c.length > 0.1f && DeathName(c)))
                Fail("NPC ölüm klibi tanınmadı. AgentAnimationDriver Topple hareketini bastıramayabilir.");

            static bool DeathName(AnimationClip clip) => new[] { "death", "dead", "die", "dying" }
                .Any(part => clip.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0);

            void Visit(AnimatorStateMachine machine)
            {
                if (!machine) { Fail("State machine referansı yok."); return; }
                if (!machines.Add(machine)) return;
                foreach (var entry in machine.states)
                {
                    var state = entry.state;
                    if (!state) { Fail($"{machine.name} • State eksik."); continue; }
                    if (!state.motion) { Warn($"{machine.name}/{state.name} • Motion boş."); continue; }
                    if (state.name == "Death" && state.motion is AnimationClip death)
                    {
                        var effective = overrides.TryGetValue(death, out var mapped) ? mapped : death;
                        if (effective.isLooping || state.transitions.Length != 0)
                            Fail("Death terminal olmalı ve klibi döngüye girmemeli.");
                        if (!Player && (effective.length <= 0.1f || !DeathName(effective)))
                            Fail("Death klibi adı veya süresi Topple korumasına uymuyor.");
                    }
                    Collect(state.motion, new HashSet<AnimationClip>());
                }
                foreach (var child in machine.stateMachines) Visit(child.stateMachine);
            }

            void Collect(Motion motion, HashSet<AnimationClip> parent)
            {
                if (motion is AnimationClip original && original)
                {
                    var clip = overrides.TryGetValue(original, out var replacement) ? replacement : original;
                    if (clips.Add(clip)) InspectClip(clip);
                    parent.Add(clip);
                    return;
                }
                if (motion is not BlendTree tree || !tree) { Fail("Blend Tree içinde motion eksik."); return; }
                if (!stack.Add(tree)) { Fail($"{tree.name} • Döngüsel Blend Tree."); return; }
                var local = new HashSet<AnimationClip>();
                var children = tree.children;
                if (children.Length == 0) Fail($"{tree.name} • Boş Blend Tree.");
                foreach (var child in children) Collect(child.motion, local);
                stack.Remove(tree);
                parent.UnionWith(local);

                bool simple = tree.blendType == BlendTreeType.Simple1D;
                if (tree.blendType == BlendTreeType.Direct || string.IsNullOrEmpty(speed) ||
                    (tree.blendParameter != speed && (simple || tree.blendParameterY != speed))) return;
                hasSpeedTree = true;
                if (simple && (children.Any(c => c.threshold < 0f || c.threshold > 1f) ||
                               children.Select(c => c.threshold).Distinct().Count() < children.Length))
                    Warn($"{tree.name} • {speed} için yinelenen veya 0–1 aralığı dışında eşik var.");
                var names = local.Where(c => c.length > 0 && !c.empty).Select(Key)
                    .Where(n => !n.Contains("crouch")).ToArray();
                bool found = names.Any(n => n.Contains("idle") && !n.Contains("walk") && !Running(n)) &&
                             names.Any(n => n.Contains("walk") && !Running(n)) && names.Any(Running);
                if (found && children.Length >= 2 && children.All(c => c.motion))
                {
                    locomotion = true;
                    Pass($"{tree.name} • {speed} ağacında Idle / Walk / Run isim eşleşmesi ({tree.blendType}).");
                }
                else if (local.Count < 3) Warn($"{tree.name} • Yalnız {local.Count} farklı etkin klip var.");
            }
        }

        private static bool Running(string key) => key.Contains("run") || key.Contains("sprint");

        // Actor prefixes like Runner_Attack and Listener_Idle are not Run and Listen motions.
        private static string Key(AnimationClip clip) =>
            new string(clip.name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant()
                .Replace("runner", "").Replace("listener", "");
    }
}
