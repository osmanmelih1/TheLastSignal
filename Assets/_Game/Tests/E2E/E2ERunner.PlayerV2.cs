#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// The delivered player animations (Player v2.0, ten layers) in the real game: which state plays for what the player
    /// does, what is in the hand while an item is used, and that nothing of it outlives a switch, death or a restart.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static readonly string[][] LayerStates =
        {
            new[] { "Idle_Unarmed", "Idle_Pistol", "Idle_Axe", "Move_Unarmed", "Move_Pistol", "Move_Axe", "CrouchIdle_Unarmed", "CrouchIdle_Pistol", "CrouchIdle_Axe",
                "CrouchMove_Unarmed", "CrouchMove_Pistol", "CrouchMove_Axe", "JumpStart", "JumpAir", "JumpLand", "Death", "Rescue_Mount", "Rescue_Climb", "Cabin_Idle",
                "Player_Ladder_Mount", "Player_Ladder_Climb", "Player_Ladder_TopOut", "Player_Cabin_Enter", "Player_Cabin_Move", "Player_Cabin_SitDown", "Player_Cabin_Seated" },
            new[] { "Open", "Pistol", "Axe", "Medkit", "Bottle" },
            new[] { "Empty", "Medkit", "Medkit_Low", "Bottle", "Bottle_Low" },
            new[] { "Hold_None", "Hold_Pistol", "Hold_Axe", "Hold_Medkit", "Hold_Bottle", "Pistol_Draw", "Medkit_Take", "Bottle_Take" },
            new[] { "Empty", "Heal_LeftHand", "Throw_LeftHand" },
            new[] { "Empty", "Heal", "Heal_Crouch", "Melee_Attack", "Melee_Attack_Crouch", "Melee_Slash", "Melee_Slash_Crouch", "Reload", "Throw" }
        };
        private const int BaseLayer = 0, GripLayer = 1, LeftLayer = 4, UpperLayer = 5, HitLayer = 9;

        private Animator PlayerModel => bot.Player.transform.Find("Visual").GetComponentInChildren<Animator>();

        /// <summary>The state a layer is in, or already on its way to.</summary>
        private static string StateOf(Animator model, int layer)
        {
            AnimatorStateInfo info = model.IsInTransition(layer) ? model.GetNextAnimatorStateInfo(layer) : model.GetCurrentAnimatorStateInfo(layer);
            return LayerStates[layer].FirstOrDefault(info.IsName) ?? $"#{info.shortNameHash}";
        }

        private sealed class StateLog
        {
            public readonly List<string> Order = new();
            public int Frames, Airborne, LongestAir, Jumping;
            private int air;

            public void Add(string state, bool grounded)
            {
                Frames++;
                if (Order.Count == 0 || Order[^1] != state) Order.Add(state);
                if (state.StartsWith("Jump")) Jumping++;
                air = grounded ? 0 : air + 1;
                if (air > 0) Airborne++;
                LongestAir = Mathf.Max(LongestAir, air);
            }

            public override string ToString() => $"{string.Join(" > ", Order.Take(14))}{(Order.Count > 14 ? $" ... ({Order.Count})" : "")}; {Frames} frames, off the ground {Airborne} (longest {LongestAir}), jump poses {Jumping}";
        }

        // Height above the player's feet and speed over the ground of both ankles and both toes, one line a frame.
        private sealed class FootLog
        {
            public readonly List<string> Lines = new();
            private readonly List<(float height, float speed)> toes = new();

            /// <summary>Speed over the ground of the lower toe while it is within 3 cm of its lowest point.</summary>
            public float PlantedToe
            {
                get
                {
                    if (toes.Count == 0) return 99f;
                    float ground = toes.Min(t => t.height) + 0.03f;
                    float[] speeds = toes.Where(t => t.height <= ground).Select(t => t.speed).OrderBy(s => s).ToArray();
                    return speeds[speeds.Length / 2];
                }
            }
            private readonly Transform[] points; private readonly Vector3[] last; private readonly Transform root;

            public FootLog(Animator model)
            {
                root = model.transform;
                points = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }.Select(model.GetBoneTransform).ToArray();
                last = points.Select(p => p ? p.position : Vector3.zero).ToArray();
            }

            public void Add()
            {
                string line = ""; (float height, float speed) lower = (9f, 0f);
                for (int i = 0; i < points.Length; i++)
                {
                    if (!points[i]) { line += "none\t"; continue; }
                    Vector3 step = points[i].position - last[i]; step.y = 0f; last[i] = points[i].position;
                    float height = points[i].position.y - root.position.y, speed = step.magnitude / Mathf.Max(0.0001f, Time.deltaTime);
                    if (i % 2 == 1 && height < lower.height) lower = (height, speed);
                    line += string.Format(CultureInfo.InvariantCulture, "{0:F3} {1:F2}\t", height, speed);
                }
                if (lower.height < 9f) toes.Add(lower);
                Lines.Add(line);
            }
        }

        private IEnumerator LogStates(Animator model, StateLog log, float seconds, System.Action each = null)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                yield return null;
                log.Add(StateOf(model, BaseLayer), bot.Motor.IsGrounded);
                each?.Invoke();
            }
        }

        private IEnumerator PlayerV2Scenario()
        {
            report.Info($"=== scenario player-v2: the delivered player animations at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.RemoveEnemies("this scenario watches the player's body");
            yield return WaitForTitle();
            Vector3 open = new(4f, 5f, -84f);
            if (Physics.Raycast(open + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 8f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore)) open = floor.point + Vector3.up * 0.05f;

            yield return ContractChecks(open);
            yield return MoveChecks(open);
            yield return ActionChecks(open);
            yield return UsedItemChecks(open);
            yield return StairChecks();
            yield return DeathChecks();
            yield return ClimbChecks();
            if (sideCamera) Destroy(sideCamera.gameObject);
        }

        // ---------- what the controller promises

        private IEnumerator ContractChecks(Vector3 open)
        {
            Animator model = PlayerModel;
            var wanted = new Dictionary<string, AnimatorControllerParameterType>
            {
                ["Speed"] = AnimatorControllerParameterType.Float, ["MoveX"] = AnimatorControllerParameterType.Float, ["MoveY"] = AnimatorControllerParameterType.Float,
                ["Aim"] = AnimatorControllerParameterType.Float, ["Grounded"] = AnimatorControllerParameterType.Bool, ["Crouch"] = AnimatorControllerParameterType.Bool,
                ["Reload"] = AnimatorControllerParameterType.Bool, ["Dead"] = AnimatorControllerParameterType.Bool, ["RescueClimb"] = AnimatorControllerParameterType.Bool,
                ["Armed"] = AnimatorControllerParameterType.Int, ["Fire"] = AnimatorControllerParameterType.Trigger, ["Melee"] = AnimatorControllerParameterType.Trigger,
                ["Throw"] = AnimatorControllerParameterType.Trigger, ["Heal"] = AnimatorControllerParameterType.Trigger, ["Hit"] = AnimatorControllerParameterType.Trigger
            };
            string[] missing = wanted.Where(w => !model.parameters.Any(p => p.name == w.Key && p.type == w.Value)).Select(w => w.Key).ToArray();
            report.Check(model.runtimeAnimatorController.name == "AC_TLS_Player" && model.layerCount == 10 && missing.Length == 0 && model.parameterCount == wanted.Count,
                "the delivered controller with its ten layers and fifteen parameters", $"{model.runtimeAnimatorController.name}, {model.layerCount} layers, {model.parameterCount} parameters, missing {string.Join(",", missing)}");
            report.Check(!model.applyRootMotion && model.isHuman && model.avatar.isValid, "humanoid avatar, root motion off", model.avatar.name);
            Put(open);
            bot.Camera.SetLook(0f, 4f);
            bot.Inventory.RestoreState(20, 5, 2, 2, true, null, true, WeaponSlot.None);
            yield return WaitSeconds(0.8f);
            foreach (WeaponSlot slot in new[] { WeaponSlot.Pistol, WeaponSlot.Axe, WeaponSlot.Medkit, WeaponSlot.Bottle, WeaponSlot.None })
            {
                bot.Inventory.TryEquip(slot);
                yield return WaitSeconds(0.9f);
                string grip = slot == WeaponSlot.None ? "Open" : slot.ToString(), stand = slot is WeaponSlot.Pistol or WeaponSlot.Axe ? "Idle_" + slot : "Idle_Unarmed";
                report.Check(model.GetInteger("Armed") == (int)slot && StateOf(model, GripLayer) == grip && StateOf(model, BaseLayer) == stand, $"{slot}: Armed, grip and stance agree",
                    $"Armed {model.GetInteger("Armed")}, {StateOf(model, GripLayer)}, {StateOf(model, BaseLayer)}");
            }
        }

        // ---------- moving

        private IEnumerator MoveChecks(Vector3 open)
        {
            Animator model = PlayerModel;
            Transform visual = bot.Player.transform.Find("Visual"), head = model.GetBoneTransform(HumanBodyBones.Head);
            foreach ((string name, WeaponSlot slot, Vector2 way, bool sprint, bool crouch, bool aim, string state) in new[]
                     {
                         ("walk", WeaponSlot.None, Vector2.up, false, false, false, "Move_Unarmed"), ("sprint", WeaponSlot.None, Vector2.up, true, false, false, "Move_Unarmed"),
                         ("pistol-walk", WeaponSlot.Pistol, Vector2.up, false, false, false, "Move_Pistol"), ("pistol-sprint", WeaponSlot.Pistol, Vector2.up, true, false, false, "Move_Pistol"),
                         ("axe-walk", WeaponSlot.Axe, Vector2.up, false, false, false, "Move_Axe"), ("axe-sprint", WeaponSlot.Axe, Vector2.up, true, false, false, "Move_Axe"),
                         ("aim-back", WeaponSlot.Pistol, Vector2.down, false, false, true, "Move_Pistol"), ("aim-left", WeaponSlot.Pistol, Vector2.left, false, false, true, "Move_Pistol"),
                         ("aim-right", WeaponSlot.Pistol, Vector2.right, false, false, true, "Move_Pistol"), ("aim-diagonal", WeaponSlot.Pistol, new Vector2(0.7f, 0.7f), false, false, true, "Move_Pistol"),
                         ("crouch", WeaponSlot.None, Vector2.up, false, true, false, "CrouchMove_Unarmed"), ("crouch-aim-left", WeaponSlot.Pistol, Vector2.left, false, true, true, "CrouchMove_Pistol"),
                         ("crouch-axe", WeaponSlot.Axe, Vector2.up, false, true, false, "CrouchMove_Axe")
                     })
            {
                Put(open);
                bot.Camera.SetLook(way.y < 0f ? 180f : 0f, 4f); // always towards the open end of the street
                bot.Inventory.TryEquip(slot);
                yield return WaitSeconds(0.7f);
                if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.3f); }
                input.HoldAim(aim);
                yield return WaitSeconds(0.3f);
                bot.Motor.ScriptedMove = way; bot.Motor.ScriptedSprint = sprint;
                yield return WaitSeconds(0.5f);
                var log = new StateLog(); var slide = new List<float>(); float high = 0f, speed = 0f; int n = 0;
                var steps = new FootLog(model);
                yield return Track(model, 1f, slide, () => { steps.Add(); log.Add(StateOf(model, BaseLayer), bot.Motor.IsGrounded); high += head.position.y - bot.Position.y; n++; speed = Mathf.Max(speed, bot.Motor.PlanarSpeed); });
                yield return Picture($"v2-{name}");
                yield return Side($"v2-{name}-side", visual, 75f);
                report.Info(string.Format(CultureInfo.InvariantCulture, "MOVE\t{0}\tspeed {1:F2}\tSpeed {2:F2}\tMoveX {3:F2}\tMoveY {4:F2}\thead {5:F2}\t{6}", name, speed, model.GetFloat("Speed"), model.GetFloat("MoveX"), model.GetFloat("MoveY"), high / n, log));
                bot.Motor.ScriptedMove = null; bot.Motor.ScriptedSprint = false;
                report.Check(log.Order.Count == 1 && log.Order[0] == state, $"{name}: one steady state", log.ToString());
                if (sprint) foreach (string line in steps.Lines) report.Info("FOOT\t" + name + "\t" + line);
                CheckSlide(name, slide, speed);
                if (sprint) report.Check(steps.PlantedToe < 0.6f, $"{name}: the toe that carries the body stands still", $"middle of the steps {steps.PlantedToe:F2} m/s");
                input.HoldAim(false);
                yield return WaitSeconds(0.4f);
                if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.3f); }
            }
            Put(open);
            bot.Inventory.TryEquip(WeaponSlot.None);
            yield return WaitSeconds(0.6f);
            foreach (bool running in new[] { false, true })
            {
                bot.Motor.ScriptedMove = running ? Vector2.up : null;
                yield return WaitSeconds(0.5f);
                var log = new StateLog();
                bot.Motor.RequestScriptedJump();
                yield return LogStates(model, log, 0.3f);
                yield return Side($"v2-jump-{(running ? "run" : "stand")}", visual, 75f);
                yield return LogStates(model, log, 1.6f);
                bot.Motor.ScriptedMove = null;
                string order = string.Join(">", log.Order);
                report.Check(order.Contains("JumpStart>JumpAir") && log.Order[^1] == (running ? "Move_Unarmed" : "Idle_Unarmed"), $"a jump {(running ? "while walking" : "on the spot")} rises, floats, lands and ends in the stance before", log.ToString());
                yield return WaitSeconds(0.5f);
            }
        }

        // ---------- fire, reload, axe, hit

        private IEnumerator ActionChecks(Vector3 open)
        {
            Animator model = PlayerModel;
            Transform visual = bot.Player.transform.Find("Visual");
            Put(open);
            bot.Inventory.RestoreState(20, 5, 2, 2, true, null, true, WeaponSlot.Pistol);
            bot.Camera.SetLook(0f, 2f);
            foreach (bool crouch in new[] { false, true })
            {
                string how = crouch ? "crouching" : "standing";
                if (crouch) { yield return input.Tap(Key.C); }
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                yield return WaitSeconds(0.8f);
                input.HoldAim(true);
                yield return WaitSeconds(0.6f);
                Transform pistol = WiredVisual("pistol");
                float off = Vector3.Angle(pistol.forward, bot.Camera.CameraTarget.forward);
                yield return Picture($"v2-aim-{how}");
                yield return Side($"v2-aim-{how}-side", visual, 60f);
                report.Check(off < 4f && WiredInHand("pistol"), $"{how}: the aimed pistol points where the view points", $"{off:F1} deg");
                int loaded = bot.Inventory.Loaded;
                yield return input.Click(true);
                report.Check(bot.Inventory.Loaded == loaded - 1, $"{how}: one shot", $"{loaded} -> {bot.Inventory.Loaded}", E2EEvidence.VirtualAction);
                yield return Picture($"v2-fire-{how}");
                input.HoldAim(false);
                yield return WaitSeconds(0.4f);
                yield return input.Tap(Key.R);
                yield return WaitSeconds(0.1f);
                bool started = bot.Weapon.IsReloading && StateOf(model, UpperLayer) == "Reload";
                float near = 9f, lowest = 9f; int shown = 0, count = 0;
                Transform left = model.GetBoneTransform(HumanBodyBones.LeftHand);
                bool pictured = false; int views = 0;
                for (int i = 0; i < 150 && bot.Weapon.IsReloading; i++)
                {
                    yield return null;
                    count++; if (WiredInHand("pistol")) shown++;
                    near = Mathf.Min(near, Vector3.Distance(left.position, pistol.position));
                    lowest = Mathf.Min(lowest, bot.Camera.CameraTarget.InverseTransformPoint(pistol.position).y);
                    // The same reload as the player sees it, without waiting for the file.
                    if (views < 6 && bot.Weapon.ReloadProgress > 0.1f + views * 0.15f)
                        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(PictureFolder, $"v2-reload-{how}-view-{views++}.png"));
                    if (!pictured && bot.Weapon.ReloadProgress > 0.45f) { pictured = true; yield return Side($"v2-reload-{how}-side", visual, 60f); }
                }
                report.Check(started && near < 0.2f && shown == count, $"{how}: the reload plays, the left hand reaches the pistol and the pistol stays in the hand", $"hand {near:F2} m, drawn {shown}/{count} frames, pistol at the lowest {lowest:F2} m from the eye");
                yield return WaitSeconds(0.4f);

                bot.Inventory.TryEquip(WeaponSlot.Axe);
                yield return WaitSeconds(0.8f);
                var axe = bot.Player.GetComponent<AxeMelee>();
                yield return input.Click();
                var seen = new HashSet<string>(); int frame = 0; bool struck = false;
                for (; frame < 45; frame++)
                {
                    seen.Add(StateOf(model, UpperLayer));
                    if (frame == 6) yield return Side($"v2-axe-{how}-up", visual, 60f);
                    if (!struck && !axe.IsWindingUp) { struck = true; yield return Side($"v2-axe-{how}-hit", visual, 60f); yield return Picture($"v2-axe-{how}-view"); }
                    yield return null;
                }
                report.Check(struck && seen.Contains(crouch ? "Melee_Attack_Crouch" : "Melee_Attack") && WiredInHand("axe"), $"{how}: the axe swing plays with the axe in the hand", string.Join(", ", seen), E2EEvidence.VirtualAction);
                yield return WaitSeconds(0.6f);
                report.Check(StateOf(model, UpperLayer) == "Empty", $"{how}: the arms are free again after the swing", StateOf(model, UpperLayer));

                bot.Health.ApplyDamage(5);
                yield return WaitFrames(3);
                bool hurt = model.GetCurrentAnimatorStateInfo(HitLayer).IsName("Hit") || model.GetNextAnimatorStateInfo(HitLayer).IsName("Hit");
                report.Check(hurt, $"{how}: a hit shows on the body", $"health {bot.Health.Current}");
                yield return WaitSeconds(0.6f);
                bot.Health.Heal(bot.Health.Maximum);
            }
            yield return input.Tap(Key.C);
            yield return WaitSeconds(0.4f);
        }

        // ---------- the used up kit and the thrown bottle

        // One look at the hand: what is drawn, compared with what the inventory says.
        private string Hand() => string.Join("+", Mounts.Where(WiredInHand));

        private IEnumerator UsedItemChecks(Vector3 open)
        {
            Animator model = PlayerModel;
            Transform visual = bot.Player.transform.Find("Visual");
            Inventory bag = bot.Inventory;
            var thrower = bot.Player.GetComponent<BottleThrower>();
            int used = 0, throws = 0, shots = 0;
            void Used() => used++;
            void Thrown(ThrownProjectile projectile) => throws++;
            void Shot() => shots++;
            bag.OnKitUsed += Used; thrower.OnThrown += Thrown; bot.Weapon.OnFired += Shot;
            try
            {
                foreach (bool crouch in new[] { false, true })
                {
                    string how = crouch ? "crouching" : "standing";
                    Put(open);
                    bot.Camera.SetLook(0f, 4f);
                    if (crouch) yield return input.Tap(Key.C);
                    foreach (int kits in new[] { 2, 1 })
                    {
                        bag.RestoreState(20, 5, kits, 2, true, null, true, WeaponSlot.Pistol);
                        bag.TryEquip(WeaponSlot.Medkit);
                        bot.Health.Heal(bot.Health.Maximum); bot.Health.ApplyDamage(60);
                        yield return WaitSeconds(0.9f);
                        int health = bot.Health.Current; used = 0;
                        yield return input.Click();
                        string heal = crouch ? "Heal_Crouch" : "Heal", next = kits == 1 ? "pistol" : "medkit";
                        bool rule = bag.HealthKits == kits - 1 && used == 1 && bot.Health.Current == health + 35 && bag.Equipped == (kits == 1 ? WeaponSlot.Pistol : WeaponSlot.Medkit);
                        int right = 0, frames = 0; string wrong = ""; bool plays = false;
                        for (float start = Time.time - 0.04f, t = 0.04f; t < 0.8f; t = Time.time - start) // pictures take time as well
                        {
                            yield return null;
                            frames++; plays |= StateOf(model, UpperLayer) == heal;
                            if (Hand() == "medkit") right++; else wrong = $"{Hand()} at {t:F2} s";
                            if (frames == 14) { yield return Picture($"v2-heal-{how}-{kits}"); yield return Side($"v2-heal-{how}-{kits}-side", visual, 60f); }
                        }
                        report.Check(rule, $"{how}, {kits} kit(s): one click spends one kit and heals once", $"kits {bag.HealthKits}, uses {used}, health {health} -> {bot.Health.Current}, in hand by rule {bag.Equipped}", E2EEvidence.VirtualAction);
                        report.Check(plays && right == frames, $"{how}, {kits} kit(s): the kit is in the hand for the whole healing movement", $"{right} of {frames} frames, {wrong}");
                        yield return WaitSeconds(0.3f);
                        report.Check(Hand() == next, $"{how}, {kits} kit(s): then the hand holds what the inventory says", Hand());
                        report.Check(used == 1 && bag.HealthKits == kits - 1, $"{how}, {kits} kit(s): nothing was used twice", $"uses {used}, kits {bag.HealthKits}");
                    }
                    bot.Health.Heal(bot.Health.Maximum);
                    foreach (int bottles in new[] { 2, 1 })
                    {
                        bag.RestoreState(20, 5, 0, bottles, true, null, true, WeaponSlot.Pistol);
                        bag.TryEquip(WeaponSlot.Bottle);
                        yield return WaitSeconds(1f);
                        bool before = Hand() == "bottle"; throws = 0;
                        yield return input.Click();
                        bool rule = throws == 1 && bag.Bottles == bottles - 1 && FindObjectsByType<ThrownProjectile>(FindObjectsSortMode.None).Length == 1;
                        int empty = 0, frames = 0; string wrong = ""; bool plays = false;
                        for (float start = Time.time - 0.04f, t = 0.04f; t < 0.66f; t = Time.time - start)
                        {
                            yield return null;
                            frames++; plays |= StateOf(model, UpperLayer) == "Throw";
                            if (Hand() == "") empty++; else wrong = $"{Hand()} at {t:F2} s";
                            if (frames == 5) { yield return Picture($"v2-throw-{how}-{bottles}"); yield return Side($"v2-throw-{how}-{bottles}-side", visual, 60f); }
                        }
                        report.Check(before && rule, $"{how}, {bottles} bottle(s): one click throws one bottle", $"throws {throws}, bottles {bag.Bottles}", E2EEvidence.VirtualAction);
                        report.Check(plays && empty == frames, $"{how}, {bottles} bottle(s): the thrown bottle is not in the hand as well", $"{empty} of {frames} frames empty, {wrong}");
                        yield return WaitSeconds(0.4f);
                        report.Check(Hand() == (bottles == 1 ? "pistol" : "bottle"), $"{how}, {bottles} bottle(s): then the hand holds what the inventory says", Hand());
                        yield return WaitSeconds(1.2f);
                    }
                    if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.4f); }
                }

                // The weapon does not wait for the picture.
                foreach (bool bottle in new[] { false, true })
                {
                    string what = bottle ? "bottle" : "kit";
                    bag.RestoreState(20, 5, bottle ? 0 : 1, bottle ? 1 : 0, true, null, true, WeaponSlot.Pistol);
                    bag.TryEquip(bottle ? WeaponSlot.Bottle : WeaponSlot.Medkit);
                    bot.Health.ApplyDamage(10);
                    yield return WaitSeconds(0.9f);
                    yield return input.Click();
                    yield return WaitSeconds(0.45f);
                    bool still = Hand() != "pistol"; shots = 0;
                    Vector3 muzzle = Vector3.zero;
                    void Note() => muzzle = bot.Player.GetComponent<WeaponSocketRig>().MuzzleInHand is { } m ? m.position : Vector3.zero;
                    bot.Weapon.OnFired += Note;
                    yield return input.Click();
                    bot.Weapon.OnFired -= Note;
                    yield return null;
                    report.Check(still && shots == 1 && Hand() == "pistol" && muzzle != Vector3.zero, $"a shot right after the last {what} fires at once, with the pistol in the hand", $"before {still}, shots {shots}, hand {Hand()}, muzzle {muzzle != Vector3.zero}", E2EEvidence.VirtualAction);
                    yield return WaitSeconds(0.8f);

                    bag.RestoreState(20, 5, bottle ? 0 : 1, bottle ? 2 : 0, true, null, true, WeaponSlot.Pistol);
                    bag.TryEquip(bottle ? WeaponSlot.Bottle : WeaponSlot.Medkit);
                    bot.Health.ApplyDamage(10);
                    yield return WaitSeconds(0.9f);
                    yield return input.Click();
                    yield return WaitSeconds(0.1f);
                    yield return input.Tap(Key.Digit1);
                    yield return WaitFrames(2);
                    report.Check(bag.Equipped == WeaponSlot.Axe && Hand() == "axe", $"changing to the axe right after a {what} shows the axe and nothing else", Hand(), E2EEvidence.VirtualKey);
                    yield return WaitSeconds(1f);
                    report.Check(Hand() == "axe", $"and it stays the axe", Hand());
                    yield return WaitSeconds(0.6f);
                }
                bot.Health.Heal(bot.Health.Maximum);
                // Aiming through the throw: the hand is empty during the throw although the pistol is already aimed by rule.
                bag.RestoreState(20, 5, 0, 1, true, null, true, WeaponSlot.Pistol);
                bag.TryEquip(WeaponSlot.Bottle);
                yield return WaitSeconds(0.8f);
                input.HoldAim(true);
                yield return WaitSeconds(0.5f);
                yield return input.Click(true);
                yield return WaitSeconds(0.3f);
                bool gone = Hand() == "";
                float worst = 0f;
                Quaternion last = model.GetBoneTransform(HumanBodyBones.Chest).rotation;
                for (float t = 0f; t < 1.4f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    Quaternion now = model.GetBoneTransform(HumanBodyBones.Chest).rotation;
                    worst = Mathf.Max(worst, Quaternion.Angle(last, now)); last = now;
                }
                float aimed = Vector3.Angle(WiredVisual("pistol").forward, bot.Camera.CameraTarget.forward);
                report.Check(gone && Hand() == "pistol" && aimed < 4f && worst < 12f, "aiming on through the last throw ends with the pistol aimed, without a jerk of the back", $"empty {gone}, hand {Hand()}, {aimed:F1} deg off, largest step {worst:F1} deg");
                input.HoldAim(false);
                yield return WaitSeconds(0.5f);
            }
            finally
            {
                bag.OnKitUsed -= Used; thrower.OnThrown -= Thrown; bot.Weapon.OnFired -= Shot;
            }
        }

        // ---------- stairs

        private IEnumerator StairChecks()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("SilentHospital");
            if (!bot.Bind()) { Abort("player present", "SilentHospital"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.RemoveEnemies("this scenario watches the player's body");
            yield return WaitForTitle();
            GameObject low = GameObject.Find("Marker_Wander_Listener_01_Corridor"), high = GameObject.Find("Marker_Wander_Listener_03_Office");
            if (!low || !high) { report.Fail("stairs in the hospital", "no markers"); yield break; }
            bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.Pistol);
            Animator model = PlayerModel;
            var result = new E2EResult();
            foreach ((bool sprint, bool up) in new[] { (false, true), (false, false), (true, true), (true, false) })
            {
                Vector3 from = (up ? low : high).transform.position, to = (up ? high : low).transform.position;
                if (NavMesh.SamplePosition(from, out NavMeshHit spot, 2f, NavMesh.AllAreas)) from = spot.position;
                Put(from + Vector3.up * 0.05f);
                yield return WaitSeconds(0.6f);
                var log = new StateLog();
                IEnumerator walk = bot.MoveTo(to, 1.5f, 60f, sprint, result);
                string label = $"{(sprint ? "running" : "walking")} {(up ? "up" : "down")} the hospital stairs";
                bool pictured = false;
                float rise = Mathf.Abs(to.y - from.y);
                while (walk.MoveNext())
                {
                    yield return walk.Current;
                    log.Add(StateOf(model, BaseLayer), bot.Motor.IsGrounded);
                    if (!pictured && Mathf.Abs(bot.Position.y - from.y) > rise * 0.4f) { pictured = true; yield return Picture($"v2-stairs-{(sprint ? "run" : "walk")}-{(up ? "up" : "down")}"); }
                }
                bot.Stop();
                report.Info($"STAIRS\t{label}\t{log}");
                report.Check(result.Ok && rise > 2f && log.Jumping == 0, $"{label}: no jump pose", $"{result.Reason} rise {rise:F1} m, {log}");
            }
        }

        // ---------- the helicopter ladder

        /// <summary>Climbs the real ladder, measures how far hands and feet are from the rungs, and lets go again.</summary>
        private IEnumerator ClimbChecks()
        {
            yield return RoofWithoutEnemies("this part watches the climb");
            if (aborted) yield break;
            var finale = FindFirstObjectByType<RescueFinale>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            report.Intervention(E2EEvidence.ApiProbe, "straight to the last objective, without the call and the defence");
            typeof(ObjectiveSystem).GetMethod("BeginStep", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(objectives, new object[] { objectives.StepCount - 1 });
            for (float end = Time.time + 40f; Time.time < end && finale.Phase != RescuePhase.Ready;) yield return null;
            if (finale.Phase != RescuePhase.Ready) { report.Fail("ladder for the climb", finale.Phase.ToString()); yield break; }
            RescuePoint point = finale.Point;
            Animator model = PlayerModel;
            Transform visual = bot.Player.transform.Find("Visual");
            Bounds[] rungs = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.name.IndexOf("rung", System.StringComparison.OrdinalIgnoreCase) >= 0 && r.enabled).Select(r => r.bounds).ToArray();
            var result = new E2EResult();
            yield return bot.Interact(point, point.GetComponent<Collider>(), result, false, () => input.Board(point));
            if (!result.Ok || finale.Phase != RescuePhase.Climbing) { report.Fail("board the ladder", $"{result.Reason} {finale.Phase}"); yield break; }
            HumanBodyBones[] parts = { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.LeftToes, HumanBodyBones.RightToes };
            var gaps = parts.Select(_ => new List<float>()).ToArray();
            var states = new HashSet<string>(); int picture = 0;
            float[] moments = { 0.12f, 0.35f, 0.5f, 0.65f, 0.8f };
            float bodyLow = float.MaxValue, bodyHigh = float.MinValue, climbStart = 0f, climbEnd = 0f;
            while (finale.Phase == RescuePhase.Climbing && finale.Progress < 0.93f)
            {
                yield return new WaitForEndOfFrame();
                states.Add(StateOf(model, BaseLayer));
                if (StateOf(model, BaseLayer) == "Player_Ladder_Climb" && !model.IsInTransition(BaseLayer))
                {
                    if (climbStart == 0f) climbStart = Time.time;
                    climbEnd = Time.time; bodyLow = Mathf.Min(bodyLow, bot.Position.y); bodyHigh = Mathf.Max(bodyHigh, bot.Position.y);
                    for (int i = 0; i < parts.Length && rungs.Length > 0; i++)
                    {
                        Vector3 at = model.GetBoneTransform(parts[i]).position;
                        gaps[i].Add(rungs.Min(r => new Vector2(r.center.y - at.y, r.center.z - at.z).magnitude));
                    }
                }
                if (picture < moments.Length && finale.Progress >= moments[picture]) { yield return Side($"v2-climb-{picture}", visual, picture % 2 == 0 ? 90f : 140f); picture++; }
            }
            report.Info(string.Format(CultureInfo.InvariantCulture, "LADDER\trungs {0}\tbody {1:F2} m in {2:F2} s of climbing\t{3}", rungs.Length, bodyHigh - bodyLow, climbEnd - climbStart,
                string.Join("\t", parts.Select((p, i) => gaps[i].Count == 0 ? $"{p} none" : string.Format(CultureInfo.InvariantCulture, "{0} nearest {1:F3} middle {2:F3} farthest {3:F3} m", p, gaps[i].Min(), gaps[i].OrderBy(g => g).ElementAt(gaps[i].Count / 2), gaps[i].Max())))));
            // He is let go before he sits down here. "rescue-ladder" watches both down to their seats.
            string[] climb = { "Player_Ladder_Mount", "Player_Ladder_Climb", "Player_Ladder_TopOut", "Player_Cabin_Enter", "Player_Cabin_Move" };
            report.Check(climb.All(states.Contains) && Hand() == "", "the climb plays all five clips from the first rung into the cabin, with empty hands", string.Join(", ", states));
            yield return input.Tap(Key.Backspace);
            yield return WaitSeconds(0.6f);
            report.Check(finale.Phase == RescuePhase.Ready && StateOf(model, BaseLayer).StartsWith("Idle") && !model.GetBool("RescueClimb"), "letting go of the ladder puts the player back on both feet",
                $"{finale.Phase}, {StateOf(model, BaseLayer)}", E2EEvidence.VirtualKey);
        }

        // ---------- death and restart

        private IEnumerator DeathChecks()
        {
            Animator model = PlayerModel;
            bot.Inventory.RestoreState(20, 5, 1, 0, true, null, true, WeaponSlot.Pistol);
            bot.Inventory.TryEquip(WeaponSlot.Medkit);
            bot.Health.ApplyDamage(20);
            yield return WaitSeconds(0.9f);
            yield return input.Click();
            yield return WaitSeconds(0.1f);
            bool showing = Hand() == "medkit";
            bot.Health.ApplyDamage(9999);
            yield return WaitFrames(3);
            report.Check(showing && Hand() != "medkit", "death ends the picture of the used up kit", $"before {showing}, after {Hand()}");
            for (float end = Time.unscaledTime + 2.2f; Time.unscaledTime < end;) yield return null; // the game time stands still
            Vector3 at = bot.Position;
            bot.Motor.ScriptedMove = Vector2.up;
            for (int i = 0; i < 30; i++) yield return null;
            bot.Motor.ScriptedMove = null;
            float hips = model.GetBoneTransform(HumanBodyBones.Hips).position.y - bot.Position.y;
            report.Check(StateOf(model, BaseLayer) == "Death" && hips < 0.35f && Vector3.Distance(at, bot.Position) < 0.01f, "the dead player lies still and cannot move", $"{StateOf(model, BaseLayer)}, hips {hips:F2} m, moved {Vector3.Distance(at, bot.Position):F2} m");
            yield return Side("v2-death-side", bot.Player.transform.Find("Visual"), 80f);
            yield return RestartChapter("SilentHospital");
            yield return WaitReal(() => bot.Camera.GameplayInputReady, 10f);
            Animator again = PlayerModel;
            yield return WaitSeconds(0.3f);
            Vector3 start = bot.Position;
            bool stands = StateOf(again, BaseLayer).StartsWith("Idle") && !again.GetBool("Dead") && again.updateMode == AnimatorUpdateMode.Normal;
            string stance = StateOf(again, BaseLayer);
            bot.Motor.ScriptedMove = Vector2.up;
            yield return WaitSeconds(0.6f);
            string walks = StateOf(again, BaseLayer);
            bot.Motor.ScriptedMove = null;
            report.Check(again != model && stands && walks.StartsWith("Move") && Vector3.Distance(start, bot.Position) > 0.5f && !bot.Health.IsDead, "after the restart the player stands up new and walks", $"new model {again != model}, {stance}, then {walks}, {Vector3.Distance(start, bot.Position):F1} m");
        }
    }
}
#endif
