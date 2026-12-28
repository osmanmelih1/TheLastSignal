#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace TheLastSignal.Tests.E2E
{
    // Queue events for the normal input update. Never enable missing actions or perform them by hand.
    internal sealed class E2EInput : IDisposable
    {
        private readonly E2EReport report;
        private readonly E2EPlayerBot bot;
        private readonly InputActionMap map;
        private readonly UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>? originalDevices;
        private readonly HashSet<string> performed = new();
        private Keyboard keyboard;
        private Mouse mouse;
        private float walkSpeed;
        private bool holdStarted;
        private double holdDuration;
        public readonly HashSet<string> Tutorials = new();

        public E2EInput(E2EReport report, E2EPlayerBot bot)
        {
            this.report = report;
            this.bot = bot;
            map = InputSystem.actions.FindActionMap("Player", true);
            originalDevices = map.devices;
        }

        public void Connect()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            map.devices = new InputDevice[] { keyboard, mouse };
            map.actionTriggered += Record;
            report.Info($"VirtualAction: Player map on keyboard #{keyboard.deviceId}, mouse #{mouse.deviceId}. " +
                        "VirtualKey: Keyboard.current without action binding. Route steering and aim use InputBypass.");
        }

        private void Record(InputAction.CallbackContext context)
        {
            if (context.control.device != keyboard && context.control.device != mouse) return;
            if (context.performed) performed.Add(context.action.name);
            if (context.action.name == "Interact" && context.interaction is UnityEngine.InputSystem.Interactions.HoldInteraction)
            {
                if (context.started) holdStarted = true;
                if (context.performed) holdDuration = context.duration;
            }
        }

        public void Dispose()
        {
            map.actionTriggered -= Record;
            map.devices = originalDevices;
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        }

        /// <summary>Holds exactly these keys until the next call. No arguments release everything.</summary>
        public void Hold(params Key[] keys) => Keys(keys);

        /// <summary>One mouse event: movement for the view or the wheel, and which buttons are down.</summary>
        public void MoveMouse(Vector2 delta, bool left = false) =>
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer, delta = delta, buttons = (ushort)(left ? 1 : 0) });

        /// <summary>Presses or releases the right button and nothing else.</summary>
        public void HoldAim(bool hold) => InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(hold ? 2 : 0) });

        private Vector2 pointer;

        /// <summary>Presses the left button at one screen point, moves in steps and releases it at another.</summary>
        public IEnumerator Drag(Vector2 from, Vector2 to, int steps = 14)
        {
            pointer = from;
            MoveMouse(Vector2.zero);
            yield return null;
            MoveMouse(Vector2.zero, true);
            yield return null;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 next = Vector2.Lerp(from, to, i / (float)steps), delta = next - pointer;
                pointer = next;
                MoveMouse(delta, true);
                yield return null;
            }
            MoveMouse(Vector2.zero);
            yield return null;
        }

        /// <summary>Presses and releases the left button on one point of the screen.</summary>
        public IEnumerator ClickAt(Vector2 point) => Drag(point, point, 1);

        private void Keys(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

        public IEnumerator Tap(Key key)
        {
            performed.Clear();
            Keys(key);
            yield return null;
            if (Keyboard.current != keyboard || !keyboard[key].wasPressedThisFrame)
                report.Fail("virtual key", $"{key} press not received on test keyboard");
            Keys();
            yield return null;
        }

        private void Check(string action, bool effect, string detail)
        {
            report.Check(performed.Contains(action) && effect, "Player/" + action,
                $"performed={performed.Contains(action)}, {detail}", E2EEvidence.VirtualAction);
        }

        // What stands in the first metres of the run, for the report only.
        private string Ahead(Vector3 start, Vector3 forward)
        {
            foreach (RaycastHit hit in Physics.SphereCastAll(start + Vector3.up * 0.9f, 0.45f, forward, 4f,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(bot.Player.transform))
                    return $", from {start:F1} towards {forward:F1}, {hit.collider.name} stands {hit.distance:F1} m ahead";
            return "";
        }

        public IEnumerator Tutorial(string step)
        {
            Tutorials.Add(step);
            bot.Stop();
            for (int i = 0; i < 18; i++) yield return null;
            bot.Motor.ScriptedMove = null;
            performed.Clear();
            Vector3 start = bot.Position;
            switch (step)
            {
                case "fc_tut_move":
                case "fc_tut_run":
                    bool run = step == "fc_tut_run";
                    Vector3 forward = Vector3.ProjectOnPlane(bot.Camera.CameraTarget.forward, Vector3.up).normalized;
                    // The fight before the run may end beside a parked car. Run where four metres are free, as a person would.
                    for (int turn = 1; turn < 12 && Ahead(start, forward) != ""; turn++)
                    {
                        float heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg + (turn % 2 == 0 ? -30f : 30f) * turn;
                        bot.Look(heading, 0f);
                        yield return null;
                        yield return null;
                        forward = Vector3.ProjectOnPlane(bot.Camera.CameraTarget.forward, Vector3.up).normalized;
                    }
                    if (run) Keys(Key.W, Key.LeftShift);
                    else Keys(Key.W);
                    for (int i = 0; i < 28; i++) yield return null;
                    float speed = bot.Motor.PlanarSpeed;
                    float distance = Vector3.Dot(bot.Position - start, forward);
                    float expected = run ? bot.Motor.SprintSpeed : bot.Motor.WalkSpeed;
                    if (!run) walkSpeed = speed;
                    Check(run ? "Sprint" : "Move", performed.Contains("Move") && bot.Motor.IsSprinting == run &&
                          distance > (run ? 1.8f : 1f) && Mathf.Abs(speed - expected) < 0.35f &&
                          (!run || walkSpeed > 0 && speed > walkSpeed + 1f),
                        $"forward={distance:F2} m, speed={speed:F2} m/s, sprint={bot.Motor.IsSprinting}{Ahead(start, forward)}");
                    Keys();
                    for (int i = 0; i < 20; i++) yield return null;
                    report.Check(speed > 1 && distance > 1 && bot.Motor.PlanarSpeed < 0.1f && !bot.Motor.IsSprinting, "release stops movement",
                        $"{bot.Motor.PlanarSpeed:F2} m/s", E2EEvidence.VirtualAction);
                    break;
                case "fc_tut_jump":
                    bool grounded = bot.Motor.IsGrounded;
                    yield return Tap(Key.Space);
                    float rise = 0;
                    bool airborne = false;
                    for (int i = 0; i < 70; i++)
                    {
                        rise = Mathf.Max(rise, bot.Position.y - start.y);
                        airborne |= !bot.Motor.IsGrounded;
                        if (airborne && bot.Motor.IsGrounded) break;
                        yield return null;
                    }
                    Check("Jump", grounded && airborne && rise > 0.8f && bot.Motor.IsGrounded &&
                          Mathf.Abs(bot.Position.y - start.y) < 0.2f,
                        $"grounded={grounded}, airborne={airborne}, rise={rise:F2} m, landed={bot.Motor.IsGrounded}");
                    break;
                case "fc_tut_crouch":
                    yield return Tap(Key.C);
                    Check("Crouch", bot.Motor.IsCrouching, "crouch on open ground");
                    yield return Tap(Key.C);
                    Check("Crouch", !bot.Motor.IsCrouching, "stand on open ground");
                    break;
                case "fc_tut_look":
                    Transform target = bot.Camera.CameraTarget;
                    Transform view = Camera.main.transform;
                    Vector3 angles = target.eulerAngles;
                    Vector3 rendered = view.eulerAngles;
                    InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(120, -60) });
                    for (int i = 0; i < 12; i++) yield return null;
                    float yaw = Mathf.DeltaAngle(angles.y, target.eulerAngles.y);
                    float pitch = Mathf.DeltaAngle(angles.x, target.eulerAngles.x);
                    float cameraYaw = Mathf.DeltaAngle(rendered.y, view.eulerAngles.y);
                    float cameraPitch = Mathf.DeltaAngle(rendered.x, view.eulerAngles.x);
                    Check("Look", yaw > 5 && pitch > 2 && cameraYaw > 5 && cameraPitch > 2,
                        $"target yaw/pitch={yaw:F1}/{pitch:F1}, main camera={cameraYaw:F1}/{cameraPitch:F1}, " +
                        $"focus={Application.isFocused}, ready={bot.Camera.GameplayInputReady}");
                    break;
                default:
                    report.Fail("unknown tutorial", step);
                    break;
            }
            bot.Stop();
        }

        // Targeting is scripted. The actual interaction and shot must come through PlayerActions.
        /// <summary>Takes the axe with a real Hold E, then swings once at nothing with a real left click.</summary>
        public IEnumerator Axe(Pickup pickup)
        {
            int ammo = bot.Inventory.Ammo;
            WeaponSlot before = bot.Inventory.Equipped;
            yield return HoldTake(pickup);
            Check("Interact", holdDuration >= InputSystem.settings.defaultHoldTime - 0.01 && bot.Inventory.HasAxe &&
                  bot.Inventory.Equipped == WeaponSlot.Axe && !pickup.gameObject.activeSelf && bot.Inventory.Ammo == ammo,
                $"Hold E {holdDuration:F2}s, {before}->{bot.Inventory.Equipped}");
            var axe = bot.Player.GetComponent<Combat.AxeMelee>();
            int swings = 0;
            void Count() => swings++;
            axe.SwingStarted += Count;
            performed.Clear();
            yield return Click();
            axe.SwingStarted -= Count;
            Check("Attack", swings == 1 && axe.IsWindingUp && bot.Inventory.Ammo == ammo, $"LMB swings={swings}");
            for (float t = 0f; t < axe.Cooldown; t += Time.deltaTime) yield return null;
        }

        /// <summary>A short E must be refused; then holds E for the real interaction time. Results are in holdDuration.</summary>
        private IEnumerator HoldTake(Pickup pickup)
        {
            holdStarted = false;
            holdDuration = 0;
            yield return Tap(Key.E);
            report.Check(holdStarted && !performed.Contains("Interact") && pickup.isActiveAndEnabled &&
                         !pickup.Config.IsOwnedBy(bot.Inventory), "short E refused", pickup.name, E2EEvidence.VirtualAction);
            performed.Clear();
            // HoldInteraction uses the input clock. With capture enabled, an uncapped
            // player could simulate many enemy attacks during a single 0.4 s press.
            float previousCapture = Time.captureDeltaTime;
            float start = Time.realtimeSinceStartup;
            float gameplayStart = Time.time;
            int healthBefore = bot.Health.Current;
            try
            {
                Time.captureDeltaTime = 0f;
                Keys(Key.E);
                while (!performed.Contains("Interact") && Time.realtimeSinceStartup - start < 3f)
                {
                    if (pickup.isActiveAndEnabled)
                        bot.AimAt(pickup.GetComponent<Collider>().bounds.center);
                    yield return null;
                }
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
                Keys();
            }
            report.Info($"Hold timing real={Time.realtimeSinceStartup - start:F3}s, game={Time.time - gameplayStart:F3}s, " +
                $"HP={healthBefore}->{bot.Health.Current}");
            yield return null;
        }

        public IEnumerator Weapon(Pickup pickup)
        {
            int ammo = bot.Inventory.Ammo;
            yield return HoldTake(pickup);
            Check("Interact", holdDuration >= InputSystem.settings.defaultHoldTime - 0.01 && bot.Inventory.HasWeapon && !pickup.gameObject.activeSelf &&
                  bot.Inventory.Ammo == ammo + pickup.Config.AmmoAmount, $"Hold E {holdDuration:F2}s, ammo={ammo}->{bot.Inventory.Ammo}");
            ammo = bot.Inventory.Ammo;
            int loaded = bot.Inventory.Loaded;
            int reserve = bot.Inventory.Reserve;
            report.Check(bot.Inventory.HasWeapon && ammo > 0 &&
                         loaded == Mathf.Min(ammo, bot.Inventory.MagazineCapacity) && reserve == ammo - loaded,
                "first magazine", $"{loaded} + {reserve} = {ammo}");
            performed.Clear();
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            if (ammo > 0 && bot.Inventory.Ammo == ammo - 1) bot.Shots++;
            Check("Attack", ammo > 0 && bot.Inventory.Ammo == ammo - 1 && bot.Inventory.Loaded == loaded - 1 &&
                bot.Inventory.Reserve == reserve, $"LMB ammo={ammo}->{bot.Inventory.Ammo}, loaded={loaded}->{bot.Inventory.Loaded}");
        }

        /// <summary>Taps E, which must do nothing, then holds it until the Interact action fires.</summary>
        private IEnumerator HoldInteract(Collider target, Func<bool> untouched, string label)
        {
            yield return Tap(Key.E);
            report.Check(untouched() && !performed.Contains("Interact"), label + " rejects a tap", target.name, E2EEvidence.VirtualAction);
            performed.Clear();
            holdDuration = 0;
            float capture = Time.captureDeltaTime;
            float start = Time.realtimeSinceStartup;
            try
            {
                Time.captureDeltaTime = 0f;
                Keys(Key.E);
                while (!performed.Contains("Interact") && Time.realtimeSinceStartup - start < 3f)
                {
                    if (target.gameObject.activeInHierarchy) bot.AimAt(target.bounds.center);
                    yield return null;
                }
            }
            finally
            {
                Keys();
                Time.captureDeltaTime = capture;
            }
            yield return null;
        }

        public IEnumerator Board(RescuePoint point)
        {
            yield return HoldInteract(point.GetComponent<Collider>(), () => point.isActiveAndEnabled, "ladder");
            Check("Interact", holdDuration >= InputSystem.settings.defaultHoldTime - 0.01 && !point.gameObject.activeSelf,
                $"ladder Hold E {holdDuration:F2}s");
        }

        public IEnumerator OpenTerminal(SignalTerminal terminal)
        {
            yield return HoldInteract(terminal.GetComponent<Collider>(), () => !terminal.IsOpen, "terminal");
            Check("Interact", holdDuration >= InputSystem.settings.defaultHoldTime - 0.01 && terminal.IsOpen,
                $"terminal Hold E {holdDuration:F2}s");
        }

        public IEnumerator Shoulder(bool hold)
        {
            performed.Clear();
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(hold ? 2 : 0) });
            for (int i = 0; i < 15; i++) yield return null;
            if (hold) Check("Aim", bot.Camera.AimWeight == 1f, $"weight={bot.Camera.AimWeight}");
            else report.Check(bot.Camera.AimWeight == 0f, "release RMB", $"weight={bot.Camera.AimWeight}", E2EEvidence.VirtualAction);
        }

        public IEnumerator Reload()
        {
            yield return Tap(Key.R);
            Check("Reload", bot.Weapon.IsReloading, $"loaded={bot.Inventory.Loaded}, reserve={bot.Inventory.Reserve}");
        }

        /// <summary>One left click on the virtual mouse (Player/Attack).</summary>
        public IEnumerator Click(bool aiming = false)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(aiming ? 3 : 1) });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(aiming ? 2 : 0) });
            yield return null;
        }

        public IEnumerator Bottle()
        {
            var thrower = bot.Player.GetComponent<BottleThrower>();
            int before = bot.Inventory.Bottles;
            if (!thrower || before < 2)
            {
                report.Fail("bottle prerequisites", $"thrower={thrower}, bottles={before}, need two for cooldown");
                yield break;
            }
            report.Intervention(E2EEvidence.InputBypass, "set bottle aim before virtual G");
            bot.Look(bot.Camera.CameraTarget.eulerAngles.y, 0);
            for (int i = 0; i < 8; i++) yield return null;
            int throws = 0, impacts = 0, noises = 0;
            ThrownProjectile projectile = null;
            GameObject source = null;
            Vector3 origin = default, contact = default;
            SoundEvent noise = default;
            bool validLaunch = false, validImpact = false;
            void OnThrown(ThrownProjectile value)
            {
                if (++throws != 1) return;
                projectile = value;
                source = value.gameObject;
                origin = value.transform.position;
                value.Impacted += OnImpact;
                var rigid = value.GetComponent<Rigidbody>();
                validLaunch = value.Thrower == bot.Player.transform && source.layer == LayerMask.NameToLayer("Projectile") &&
                              rigid && !rigid.isKinematic && rigid.useGravity && rigid.linearVelocity.magnitude > 1 &&
                              rigid.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic &&
                              Physics.GetIgnoreCollision(value.GetComponent<Collider>(), bot.Player.GetComponent<CharacterController>());
            }
            void OnImpact(ThrownProjectile value, Vector3 point)
            {
                impacts++;
                contact = point;
                validImpact = value == projectile && value.HasImpacted && value.ImpactPoint == point;
            }
            void OnSound(SoundEvent sound)
            {
                if (sound.Kind != SoundKind.BottleImpact) return;
                noises++;
                noise = sound;
            }
            thrower.OnThrown += OnThrown;
            SoundBus.Subscribe(OnSound);
            try
            {
                yield return Tap(Key.G);
                Check("Throw", throws == 1 && validLaunch && bot.Inventory.Bottles == before - 1,
                    $"throws={throws}, projectile/physics={validLaunch}, bottles={before}->{bot.Inventory.Bottles}");
                if (throws == 0) yield break;
                yield return Tap(Key.G);
                Check("Throw", throws == 1 && bot.Inventory.Bottles == before - 1, "G during cooldown refused");
                float travel = 0;
                for (int i = 0; i < 450 && projectile && impacts == 0; i++)
                {
                    travel = Mathf.Max(travel, Vector3.Distance(projectile.transform.position, origin));
                    yield return null;
                }
                for (int i = 0; i < 15; i++) yield return null;
                report.Check(travel > 0.5f && validImpact && impacts == 1 && !projectile,
                    "projectile flight, contact and destruction", $"travel={travel:F2} m, impacts={impacts}");
                report.Check(noises == 1 && ReferenceEquals(noise.Source, source) && validImpact &&
                             Vector3.Distance(noise.Position, contact) < 0.01f && Mathf.Approximately(noise.Radius, 15f),
                    "single BottleImpact at contact", $"events={noises}, radius={noise.Radius}, point={contact:F2}");
            }
            finally
            {
                thrower.OnThrown -= OnThrown;
                if (!ReferenceEquals(projectile, null)) projectile.Impacted -= OnImpact;
                SoundBus.Unsubscribe(OnSound);
            }
        }
    }
}
#endif
