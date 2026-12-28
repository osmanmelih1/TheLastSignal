using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Param = UnityEngine.AnimatorControllerParameterType;
using Object = UnityEngine.Object;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    internal enum Role { Player, Runner, Listener }

    internal sealed class Report
    {
        readonly StringBuilder lines = new();
        public int Errors { get; private set; }
        public void Info(string text) => lines.AppendLine(text);
        public void Warn(string text) => Info("UYARI • " + text);
        public void Error(string text) { Errors++; Info("HATA • " + text); }
        public void Require(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException(text);
        }
        public override string ToString() => lines.ToString();
    }

    // Keys remain stable even when a prefab customizes the driver's serialized parameter names.
    internal sealed class AnimationProfile
    {
        public readonly Role Role;
        public bool Player => Role == Role.Player;
        public string Driver => Player ? "TheLastSignal.Player.PlayerAnimationDriver" : "TheLastSignal.AI.AgentAnimationDriver";
        public string Owner => Player ? "TheLastSignal.Player.PlayerMotor" : $"TheLastSignal.AI.{Role}Brain";
        public readonly Dictionary<string, (string name, Param type)> Parameters = new();
        public readonly List<string> Slots = new() { "Idle", "Walk", "Run", "Death", "Hit" };
        public readonly List<string> Triggers = new() { "Hit" };
        public readonly float Walk, CrouchSpeed;
        public readonly Report Log;
        public string Name(string key) => Parameters[key].name;
        public static bool Optional(string slot) => slot is "Aim" or "Jump" or "CrouchWalk" or "Heal" or "RescueClimb";
        public static bool Loops(string slot) => slot is "Idle" or "Walk" or "Run" or "Listen" or "Aim" or "Crouch" or "CrouchWalk";

        public AnimationProfile(Role role, GameObject root, Report log)
        {
            Role = role;
            Log = log;
            var component = root ? Find(root, Driver) : null;
            using var driver = component ? new SerializedObject(component) : null;
            var names = new HashSet<int>();
            void Bind(string field, string key, Param type)
            {
                var prop = driver?.FindProperty(field);
                if (driver != null && prop?.propertyType != SerializedPropertyType.String)
                    log.Error($"{Driver}.{field} sözleşmesi değişmiş.");
                string name = prop?.stringValue ?? key;
                if (string.IsNullOrWhiteSpace(name) || !names.Add(Animator.StringToHash(name)))
                    log.Error($"{field} boş veya çakışan parametre • {name}");
                Parameters.Add(key, (name, type));
                log.Info($"{field} → {name} ({type})");
            }

            log.Info($"{role} • {(component ? "Prefab sürücüsü" : "Yerel varsayılanlar")}");
            Bind(Player ? "speedFloat" : "speedParameter", "Speed", Param.Float);
            Bind("deadBool", "Dead", Param.Bool);
            Bind("hitTrigger", "Hit", Param.Trigger);
            if (Player)
            {
                Bind("moveXFloat", "MoveX", Param.Float);
                Bind("moveYFloat", "MoveY", Param.Float);
                Bind("aimFloat", "Aim", Param.Float);
                Bind("groundedBool", "Grounded", Param.Bool);
                Bind("crouchBool", "Crouch", Param.Bool);
                Bind("reloadBool", "Reload", Param.Bool);
                Bind("armedInt", "Armed", Param.Int);
                Bind("fireTrigger", "Fire", Param.Trigger);
                Bind("meleeTrigger", "Melee", Param.Trigger);
                Bind("throwTrigger", "Throw", Param.Trigger);
                Bind("healTrigger", "Heal", Param.Trigger);
                log.Info("Armed • 0 boş / 1 Pistol / 2 Axe / 3 Medkit / 4 Bottle");
                Triggers.AddRange(new[] { "Fire", "Melee", "Throw", "Heal" });
                Slots.AddRange(new[] { "Fire", "Melee", "Throw", "Reload", "Crouch", "CrouchWalk", "Aim", "Jump", "Heal", "RescueClimb" });
            }
            else
            {
                Bind("attackTrigger", "Attack", Param.Trigger);
                Bind("listeningBool", "IsListening", Param.Bool);
                Triggers.Add("Attack");
                Slots.Add("Attack");
                if (role == Role.Listener) Slots.Add("Listen");
            }

            Walk = Player ? 3.5f / 6f : role == Role.Runner ? 2f / 6.5f : 1.4f / 4.5f;
            CrouchSpeed = 1.65f / 6f;
            if (root)
            {
                var owner = Find(root, Owner);
                log.Require(owner, $"{Owner} kökte yok. Profili doğrulayın.");
                Object source = Player ? owner : Reference(owner, "config");
                log.Require(source, "NPC config yok.");
                float max = Number(source, Player ? "sprintSpeed" : "chaseSpeed");
                Walk = Number(source, Player ? "walkSpeed" : "patrolSpeed") / max;
                if (Player) CrouchSpeed = Number(source, "crouchSpeed") / max;
                if (!(max > 0 && Walk > 0 && Walk < 1 && CrouchSpeed > 0 && CrouchSpeed <= 1))
                    log.Error("Hız oranları geçersiz. Hareket yapılandırmasını doğrulayın.");
            }
            log.Info($"Speed • Idle 0 / Walk {Walk:F4} / Run 1");
        }

        public static MonoBehaviour Find(GameObject root, string type) =>
            root.GetComponents<MonoBehaviour>().SingleOrDefault(c => c && c.GetType().FullName == type);

        public static Object Reference(Object target, string field)
        {
            using var data = new SerializedObject(target);
            var prop = data.FindProperty(field);
            if (prop?.propertyType != SerializedPropertyType.ObjectReference)
                throw new InvalidOperationException($"{target.name}.{field} referans alanı bulunamadı.");
            return prop.objectReferenceValue;
        }

        public static float Number(Object target, string field)
        {
            using var data = new SerializedObject(target);
            var prop = data.FindProperty(field);
            if (prop?.propertyType != SerializedPropertyType.Float)
                throw new InvalidOperationException($"{target.name}.{field} sayısal alanı bulunamadı.");
            return prop.floatValue;
        }

        public void CheckClip(string slot, AnimationClip clip)
        {
            if (!clip)
            {
                if (Optional(slot)) Log.Warn($"{slot} klibi eksik. İsteğe bağlı.");
                else Log.Error($"{slot} klibi eksik.");
                return;
            }
            Log.Info($"{slot} → {clip.name} • {clip.length:F2} sn • {AssetDatabase.GetAssetPath(clip)}");
            if (!Player && slot == "Death" && (clip.length <= 0.1f ||
                !new[] { "death", "dead", "die", "dying" }.Any(token => clip.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)))
                Log.Error("NPC Death klibi 0,1 sn'den uzun olmalı ve adı death/dead/die/dying içermeli. Aksi halde Topple çalışabilir.");
            if (!AssetDatabase.Contains(clip) || clip.empty || clip.length <= 0 || clip.legacy ||
                !clip.humanMotion || clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                Log.Error($"{slot} • Kaydedilmiş, dolu Humanoid klip gerekli. Retarget uyumsuzluğu olabilir.");
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (settings.loopTime != Loops(slot)) Log.Error($"{slot} • Loop Time = {Loops(slot)} bekleniyor.");
            if (clip.hasRootCurves && !settings.loopBlendPositionXZ)
            {
                var speed = clip.averageSpeed;
                if (new Vector2(speed.x, speed.z).magnitude > 0.01f)
                    Log.Error($"{slot} • Ortalama XZ kök hızı sıfırdan farklı ({speed:F3}). In-place klip seçin.");
                else Log.Warn($"{slot} • XZ kök eğrileri var. In-place hareketi ve ayak kaymasını kontrol edin.");
            }
            foreach (var evt in AnimationUtility.GetAnimationEvents(clip))
            {
                string name = evt.functionName ?? "";
                string detail = $"{slot} • Event {name} ({evt.time:F3} sn)";
                if (new[] { "damage", "attack", "strike", "hit", "fire", "melee", "throw", "heal", "usekit" }
                    .Any(part => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0))
                    Log.Error($"{detail} • Olası ikinci oynanış çağrısı. Zamanlamayı oyun kodu yönetir.");
                else Log.Warn($"{detail} • Alıcıyı ve yan etkileri onay öncesinde inceleyin.");
            }
        }
    }
}
