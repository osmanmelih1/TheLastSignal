using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Mode = UnityEditor.Animations.AnimatorConditionMode;

namespace TheLastSignal.EditorTools.AnimationIntegration
{
    // The same rules drive creation and strict validation of this toolkit's single base layer.
    internal sealed class ControllerGraph
    {
        const string Move = "Locomotion";
        const string Any = "Any State";
        readonly AnimationProfile profile;
        readonly Report log;
        readonly Dictionary<string, AnimatorState> states = new();
        AnimatorStateMachine machine;

        public ControllerGraph(AnimationProfile profile)
        {
            this.profile = profile;
            log = profile.Log;
        }

        public AnimatorController Create(string path, Dictionary<string, AnimationClip> clips)
        {
            if (log.Errors != 0) return null;
            IntegrationWindow.RequireVacant(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            log.Require(controller, $"Controller oluşturulamadı • {path}");
            log.Info($"Yeni controller • {path}");
            foreach (var item in profile.Parameters)
                controller.AddParameter(new AnimatorControllerParameter
                {
                    name = item.Value.name, type = item.Value.type, defaultBool = item.Key == "Grounded"
                });
            if (profile.Player && clips["RescueClimb"])
                controller.AddParameter("RescueClimb", AnimatorControllerParameterType.Bool);
            machine = controller.layers[0].stateMachine;
            AnimatorState State(string key, Motion motion, Vector3 position)
            {
                var state = machine.AddState(key, position);
                state.motion = motion;
                states.Add(key, state);
                return state;
            }

            BlendTree Blend(string name, string[] keys, float[] thresholds)
            {
                var tree = new BlendTree { name = name, hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(tree, controller);
                tree.blendType = BlendTreeType.Simple1D;
                tree.blendParameter = profile.Name("Speed");
                tree.useAutomaticThresholds = false;
                for (int i = 0; i < keys.Length; i++) tree.AddChild(clips[keys[i]], thresholds[i]);
                EditorUtility.SetDirty(tree);
                return tree;
            }

            machine.defaultState = State(Move, Blend("Speed", new[] { "Idle", "Walk", "Run" },
                new[] { 0f, profile.Walk, 1f }), new Vector3(310, 80));
            int index = 0;
            foreach (string key in profile.Slots.Skip(3))
            {
                if (key == "CrouchWalk" || !clips[key]) continue;
                Motion motion = clips[key];
                if (key == "Crouch" && clips["CrouchWalk"])
                    motion = Blend("Crouch", new[] { "Crouch", "CrouchWalk" }, new[] { 0f, profile.CrouchSpeed });
                State(key, motion, new Vector3(80 + index % 3 * 250, 230 + index / 3 * 110));
                index++;
            }
            Routes(true);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        public void Validate(AnimatorController controller)
        {
            log.Require(controller, "AnimatorController seçin.");
            if (!profile.Player)
                log.Info("NPC • Topple koruması aktif Animator, Dead Bool ve tanınan ölüm klibi gerektirir.");
            foreach (var expected in profile.Parameters.Values)
            {
                var matches = controller.parameters.Where(p => p.name == expected.name).ToArray();
                if (profile.Role == Role.Runner && expected.name == profile.Name("IsListening") && matches.Length == 0)
                    continue;
                if (matches.Length != 1 || matches[0].type != expected.type)
                    log.Error($"Eksik, mükerrer veya yanlış tür • {expected.name} ({expected.type})");
                else if (expected.name == profile.Name("Dead") && matches[0].defaultBool)
                    log.Error("Dead başlangıçta false olmalı.");
                else if (profile.Player && expected.name == profile.Name("Armed") && matches[0].defaultInt is < 0 or > 4)
                    log.Error("Armed başlangıç değeri 0–4 olmalı.");
            }
            log.Require(controller.layers.Length > 0, "Controller katmanı yok.");
            machine = controller.layers[0].stateMachine;
            log.Require(machine, "Base Layer state machine eksik.");
            if (controller.layers.Length > 1 || machine.stateMachines.Length > 0)
                log.Warn("Ek katman ve iç state machine kapsam dışında. Ölüm pozunun ezilmediğini inceleyin.");
            foreach (var child in machine.states)
            {
                var s = child.state;
                if (!s || !states.TryAdd(s.name, s)) log.Error("Kayıp veya mükerrer state.");
                else if (!s.motion || s.speed <= 0) log.Error($"{s.name} • Motion eksik veya oynatma hızı geçersiz.");
            }
            if (!states.TryGetValue(Move, out var move) || !move || machine.defaultState != move)
                log.Error("Locomotion başlangıç state'i eksik veya yanlış.");
            CheckTree(move ? move.motion : null, new[] { "Idle", "Walk", "Run" }, new[] { 0f, profile.Walk, 1f });
            foreach (string key in profile.Slots.Skip(3))
            {
                if (key == "CrouchWalk") continue;
                if (!states.TryGetValue(key, out var state))
                {
                    if (!AnimationProfile.Optional(key)) log.Error($"{key} state'i eksik.");
                    profile.CheckClip(key, null);
                    continue;
                }
                if (key == "Crouch" && state.motion is BlendTree)
                    CheckTree(state.motion, new[] { "Crouch", "CrouchWalk" }, new[] { 0f, profile.CrouchSpeed });
                else
                {
                    profile.CheckClip(key, state.motion as AnimationClip);
                    if (key == "Crouch") profile.CheckClip("CrouchWalk", null);
                }
            }
            if (profile.Player)
            {
                var climb = controller.parameters.Where(p => p.name == "RescueClimb").ToArray();
                if (climb.Length > 1 || climb.Any(p => p.type != AnimatorControllerParameterType.Bool || p.defaultBool) ||
                    (states.ContainsKey("RescueClimb") && climb.Length == 0))
                    log.Error("RescueShot için RescueClimb başlangıçta false olan tek bir Bool olmalı.");
            }
            Routes(false);
            if (states.TryGetValue("Death", out var death) && death.transitions.Length != 0)
                log.Error("Death terminal olmalı.");
            var any = machine.anyStateTransitions;
            if (any.Length == 0 || !any[0] || !any[0].destinationState || any[0].destinationState.name != "Death" ||
                any.Count(t => t && t.destinationState && t.destinationState.name == "Death") != 1)
                log.Error("Death, Any State sıralamasında ilk olmalı.");
            foreach (var t in any)
                if (!t || !t.destinationState || (t.destinationState.name != "Death" &&
                    !t.conditions.Any(c => c.parameter == profile.Name("Dead") && c.mode == Mode.IfNot)))
                    log.Error("Any State geçişi ölüm pozunu bozabilir.");
        }

        void CheckTree(Motion motion, string[] slots, float[] thresholds)
        {
            var tree = motion as BlendTree;
            if (!tree || tree.blendType != BlendTreeType.Simple1D ||
                tree.blendParameter != profile.Name("Speed") || tree.useAutomaticThresholds ||
                tree.children.Length != slots.Length)
                log.Error($"{slots[0]} • Manuel Speed 1D Blend Tree ve {slots.Length} klip gerekli.");
            var children = tree ? tree.children : Array.Empty<ChildMotion>();
            for (int i = 0; i < slots.Length; i++)
            {
                if (i >= children.Length || !Mathf.Approximately(children[i].threshold, thresholds[i]))
                    log.Error($"{slots[i]} eşiği {thresholds[i]:F4} olmalı.");
                if (i < children.Length && (!(children[i].motion is AnimationClip) || children[i].timeScale <= 0))
                    log.Error($"{slots[i]} • Blend Tree klibi veya oynatma hızı geçersiz.");
                profile.CheckClip(slots[i], i < children.Length ? children[i].motion as AnimationClip : null);
            }
        }

        void Routes(bool create)
        {
            AnimatorCondition When(string key, Mode mode = Mode.If, float threshold = 0) =>
                new() { parameter = profile.Name(key), mode = mode, threshold = threshold };
            var alive = When("Dead", Mode.IfNot);
            void Route(string from, string to, params AnimatorCondition[] conditions)
            {
                bool exit = conditions.Length == 0;
                if (!states.TryGetValue(to, out var destination) || (from != Any && !states.ContainsKey(from)))
                {
                    log.Error($"Geçiş kurulamaz • {from} → {to}");
                    return;
                }
                if (create)
                {
                    var t = from == Any ? machine.AddAnyStateTransition(destination) : states[from].AddTransition(destination);
                    t.canTransitionToSelf = false;
                    t.hasExitTime = exit;
                    t.exitTime = exit ? 0.92f : 0f;
                    t.hasFixedDuration = true;
                    t.duration = 0.06f;
                    t.conditions = conditions;
                    return;
                }
                var edges = from == Any ? machine.anyStateTransitions : states[from].transitions;
                if (!edges.Any(t => t && !t.mute && t.destinationState == destination && t.hasExitTime == exit &&
                    (!exit || (t.exitTime > 0 && t.exitTime <= 1)) && (from != Any || !t.canTransitionToSelf) &&
                    t.conditions.Length == conditions.Length && conditions.All(expected => t.conditions.Any(c =>
                        c.parameter == expected.parameter && c.mode == expected.mode &&
                        Mathf.Approximately(c.threshold, expected.threshold)))))
                    log.Error($"Geçiş eksik veya koşulu yanlış • {from} → {to}");
            }

            Route(Any, "Death", When("Dead"));
            foreach (string key in profile.Triggers)
            {
                if (AnimationProfile.Optional(key) && !states.ContainsKey(key)) continue;
                Route(Any, key, When(key), alive);
                Route(key, Move);
            }
            if (profile.Role == Role.Listener)
            {
                Route(Move, "Listen", When("IsListening"), alive);
                Route("Listen", Move, When("IsListening", Mode.IfNot));
            }
            if (!profile.Player) return;
            if (states.ContainsKey("RescueClimb"))
            {
                // RescueShot owns this optional bool independently of PlayerAnimationDriver.
                Route(Any, "RescueClimb", new AnimatorCondition { parameter = "RescueClimb", mode = Mode.If }, alive);
                Route("RescueClimb", Move, new AnimatorCondition { parameter = "RescueClimb", mode = Mode.IfNot });
            }
            Route(Move, "Reload", When("Reload"), alive);
            Route("Reload", Move, When("Reload", Mode.IfNot));
            Route(Move, "Crouch", When("Crouch"), When("Reload", Mode.IfNot), alive);
            Route("Crouch", Move, When("Crouch", Mode.IfNot));
            Route("Crouch", "Reload", When("Reload"), alive);
            if (states.ContainsKey("Jump"))
            {
                Route(Move, "Jump", When("Grounded", Mode.IfNot), alive);
                Route("Jump", Move, When("Grounded"));
            }
            if (states.ContainsKey("Aim"))
            {
                Route(Move, "Aim", When("Aim", Mode.Greater, 0.5f), When("Speed", Mode.Less, 0.05f),
                    When("Grounded"), When("Reload", Mode.IfNot), When("Crouch", Mode.IfNot), alive);
                Route("Aim", Move, When("Aim", Mode.Less, 0.45f));
                Route("Aim", Move, When("Speed", Mode.Greater, 0.05f));
                Route("Aim", Move, When("Grounded", Mode.IfNot));
                Route("Aim", Move, When("Crouch"));
                Route("Aim", Move, When("Reload"));
            }
        }
    }
}
