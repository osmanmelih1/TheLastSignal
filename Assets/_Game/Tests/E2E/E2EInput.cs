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
                        $"forward={distance:F2} m, speed={speed:F2} m/s, sprint={bot.Motor.IsSprinting}");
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
        public IEnumerator Weapon(Pickup pickup)
        {
            int ammo = bot.Inventory.Ammo;
            holdStarted = false;
            holdDuration = 0;
            yield return Tap(Key.E);
            report.Check(holdStarted && !performed.Contains("Interact") && pickup.isActiveAndEnabled &&
                         !bot.Inventory.HasWeapon, "short E refused", pickup.name, E2EEvidence.VirtualAction);
            performed.Clear();
            Keys(Key.E);
            // Hold uses Input System time, independent of captureFramerate.
            float start = Time.realtimeSinceStartup;
            while (!performed.Contains("Interact") && Time.realtimeSinceStartup - start < 3f)
                yield return null;
            Keys();
            yield return null;
            Check("Interact", holdDuration >= InputSystem.settings.defaultHoldTime - 0.01 && bot.Inventory.HasWeapon && !pickup.gameObject.activeSelf &&
                  bot.Inventory.Ammo == ammo + pickup.Config.AmmoAmount, $"Hold E {holdDuration:F2}s, ammo={ammo}->{bot.Inventory.Ammo}");
            ammo = bot.Inventory.Ammo;
            performed.Clear();
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            if (ammo > 0 && bot.Inventory.Ammo == ammo - 1) bot.Shots++;
            Check("Attack", ammo > 0 && bot.Inventory.Ammo == ammo - 1, $"LMB ammo={ammo}->{bot.Inventory.Ammo}");
        }

        /// <summary>One left click on the virtual mouse (Player/Attack).</summary>
        public IEnumerator Click()
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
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
            bot.Camera.SetLook(bot.Camera.CameraTarget.eulerAngles.y, 0);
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
