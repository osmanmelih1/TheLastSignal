#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// GAMEPLAY-QUALITY-03: weapon keys, the equipment wheel, weapon models in the hand, closable storage and the cable
    /// panel of the generator. Keys, clicks and drags come from virtual devices through the project's own input.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private static string PictureFolder
        {
            get
            {
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "E2E"));
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        /// <summary>The finished screen with its interface, as the player sees it.</summary>
        private IEnumerator Picture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(PictureFolder, $"{name}-{Screen.width}x{Screen.height}.png"));
            yield return WaitFrames(3);
        }

        // ================================================================ scenario "equipment"

        private IEnumerator EquipmentScenario()
        {
            report.Info($"=== scenario equipment: keys 1, 2, Q, wheel and weapon models at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            if (!bot.Bind() || !bot.Player.TryGetComponent(out EquipmentSelector wheel))
            {
                Abort("equipment setup", "no player or wheel in LastSignal");
                yield break;
            }
            yield return WaitForTitle();
            bot.CombatEnabled = false;
            yield return WeaponKeys();
            yield return WheelChecks(wheel);
            yield return ItemsInHand(wheel);
            yield return WeaponModels();
            yield return DeliveredModels();
            yield return WheelInterrupted(wheel);
        }

        private void Carry(bool pistol, bool axe, WeaponSlot inHand)
        {
            bot.Inventory.RestoreState(20, 5, 1, 2, pistol, null, axe, inHand);
            // RestoreState is silent by design; the interface hears about an ordinary change.
            bot.Inventory.TryUseKit(bot.Health);
        }

        private IEnumerator WeaponKeys()
        {
            const WeaponSlot N = WeaponSlot.None, P = WeaponSlot.Pistol, A = WeaponSlot.Axe;
            var wrong = new List<string>();
            int tried = 0;
            foreach ((bool pistol, bool axe) in new[] { (true, true), (true, false), (false, true), (false, false) })
            foreach (WeaponSlot start in new[] { N, P, A })
            {
                if (start == P && !pistol || start == A && !axe) continue;
                foreach (Key key in new[] { Key.Digit1, Key.Digit2 })
                {
                    Carry(pistol, axe, start);
                    WeaponSlot target = key == Key.Digit1 ? A : P;
                    bool owned = target == A ? axe : pistol;
                    WeaponSlot expected = !owned ? start : start == target ? N : target;
                    yield return input.Tap(key);
                    tried++;
                    if (bot.Inventory.Equipped != expected)
                        wrong.Add($"pistol={pistol} axe={axe} {start}+{key}: {bot.Inventory.Equipped}, expected {expected}");
                }
            }
            report.Check(wrong.Count == 0, "1 and 2 in every combination of owned and held weapons",
                wrong.Count == 0 ? $"{tried} combinations" : string.Join("; ", wrong), E2EEvidence.VirtualAction);

            Carry(true, true, N);
            yield return input.Tap(Key.Digit1);
            yield return input.Tap(Key.Digit2);
            yield return input.Tap(Key.Q);
            bool back = bot.Inventory.Equipped == A;
            yield return input.Tap(Key.Q);
            bool again = bot.Inventory.Equipped == P;
            yield return input.Tap(Key.Digit2);
            yield return input.Tap(Key.Q);
            bool drawn = bot.Inventory.Equipped == P;
            report.Check(back && again && drawn, "Q returns to the weapon used before, also from empty hands",
                $"back={back} again={again} from empty hands={drawn}", E2EEvidence.VirtualAction);
            Carry(true, false, P);
            yield return input.Tap(Key.Q);
            WeaponSlot single = bot.Inventory.Equipped;
            Carry(false, false, N);
            yield return input.Tap(Key.Q);
            report.Check(single != A && bot.Inventory.Equipped == N, "Q never picks a weapon the player does not own", $"{single}", E2EEvidence.VirtualAction);

            // A reload ends with the switch and must not finish in the background.
            Carry(true, true, P);
            yield return input.Reload();
            yield return input.Tap(Key.Digit1);
            yield return WaitSeconds(2.2f);
            report.Check(bot.Inventory.Equipped == A && bot.Inventory.Loaded == 5 && !bot.Weapon.IsReloading,
                "a switch stops the reload", $"loaded {bot.Inventory.Loaded}", E2EEvidence.VirtualAction);
        }

        private IEnumerator OpenWheel(EquipmentSelector wheel)
        {
            yield return WaitReal(() => bot.Camera.GameplayInputReady, 3f);
            input.Hold(Key.Tab);
            // The wheel eases in real time, while the test clock runs faster.
            yield return WaitReal(() => wheel.IsOpen && Time.timeScale < 0.21f, 1f);
        }

        // Pushes the pointer from the centre toward a slice, as a mouse would.
        private IEnumerator Push(EquipmentSelector wheel, EquipmentSlice slice)
        {
            float angle = (int)slice * EquipmentSelector.SlicePitch * Mathf.Deg2Rad;
            for (int i = 0; i < 12; i++)
            {
                input.MoveMouse(new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 60f);
                yield return null;
            }
            yield return WaitFrames(2);
        }

        private IEnumerator ReleaseWheel()
        {
            input.Hold();
            yield return WaitFrames(3);
            yield return WaitReal(() => Time.timeScale == 1f, 1f);
        }

        private IEnumerator WheelChecks(EquipmentSelector wheel)
        {
            var hud = FindFirstObjectByType<SandboxHud>();
            Inventory bag = bot.Inventory;
            Carry(true, true, WeaponSlot.Axe);
            int shots = 0, swings = 0;
            void Shot() => shots++;
            void Swing() => swings++;
            bot.Weapon.OnFired += Shot;
            var axe = bot.Player.GetComponent<AxeMelee>();
            axe.SwingStarted += Swing;
            yield return OpenWheel(wheel);
            float yaw = bot.Camera.Yaw, pitch = bot.Camera.Pitch;
            report.Check(wheel.IsOpen && hud.Wheel.Visible && Time.timeScale < 0.3f && Time.timeScale > 0f &&
                Cursor.lockState == CursorLockMode.Locked, "Tab opens the wheel and slows time", $"time {Time.timeScale:F2}", E2EEvidence.VirtualAction);
            foreach (EquipmentSlice slice in Enum.GetValues(typeof(EquipmentSlice)))
            {
                if (slice == EquipmentSlice.None) continue;
                yield return Push(wheel, slice);
                report.Check(wheel.Hovered == slice && hud.Wheel.TitleText == EquipmentWheelView.NameOf(slice) && hud.Wheel.UsageText.Length > 0,
                    "pointer direction chooses the slice", $"{slice}: hovered {wheel.Hovered}, '{hud.Wheel.TitleText}', '{hud.Wheel.UsageText.Replace("\n", " ")}'");
                yield return WaitFrames(5);
                yield return Picture("wheel-" + slice);
            }
            report.Check(FitsScreen(hud.Wheel.Wheel) && FitsScreen(hud.Gear) && InsideParents(hud.Wheel.Wheel), "wheel and equipment block fit the screen",
                $"{Screen.width}x{Screen.height}");
            input.MoveMouse(Vector2.zero, true);
            yield return null;
            input.MoveMouse(Vector2.zero);
            yield return WaitFrames(3);
            report.Check(shots == 0 && swings == 0 && Mathf.Approximately(yaw, bot.Camera.Yaw) && Mathf.Approximately(pitch, bot.Camera.Pitch),
                "no attack and no camera turn while the wheel is open", $"shots {shots}, swings {swings}", E2EEvidence.VirtualAction);
            string before = hud.Wheel.AmountOf(EquipmentSlice.Pistol);
            bag.TryAddAmmo(3);
            yield return WaitFrames(2);
            report.Check(hud.Wheel.AmountOf(EquipmentSlice.Pistol) != before && hud.Wheel.AmountOf(EquipmentSlice.Pistol) == $"{bag.Loaded} / {bag.Reserve}",
                "amounts change while the wheel is open", $"{before} -> {hud.Wheel.AmountOf(EquipmentSlice.Pistol)}");
            yield return Push(wheel, EquipmentSlice.Pistol);
            yield return ReleaseWheel();
            report.Check(!wheel.IsOpen && bag.PistolEquipped && Time.timeScale == 1f && Cursor.lockState == CursorLockMode.Locked && shots == 0,
                "releasing Tab draws the chosen weapon", $"{bag.Equipped}, time {Time.timeScale:F2}", E2EEvidence.VirtualAction);
            yield return Picture("hud-pistol");

            yield return OpenWheel(wheel);
            input.MoveMouse(new Vector2(10f, 14f));
            yield return WaitFrames(3);
            bool neutral = wheel.Hovered == EquipmentSlice.None;
            yield return ReleaseWheel();
            report.Check(neutral && bag.PistolEquipped, "release in the dead zone keeps the weapon", bag.Equipped.ToString(), E2EEvidence.VirtualAction);

            foreach (EquipmentSlice item in new[] { EquipmentSlice.Medkit, EquipmentSlice.Bottle })
            {
                bag.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Pistol);
                yield return OpenWheel(wheel);
                yield return Push(wheel, item);
                yield return ReleaseWheel();
                report.Check(bag.Equipped == EquipmentSelector.SlotOf(item) && bag.HealthKits == 1 && bag.Bottles == 2 && shots == 0 && swings == 0,
                    "releasing Tab takes the item into the hand and spends nothing",
                    $"{item}: in hand {bag.Equipped}, kits {bag.HealthKits}, bottles {bag.Bottles}", E2EEvidence.VirtualAction);
                yield return Picture("hud-hand-" + item);
            }
            bot.Health.ApplyDamage(40);
            int hurt = bot.Health.Current;
            yield return input.Tap(Key.H);
            yield return input.Tap(Key.G);
            yield return WaitFrames(3);
            report.Check(bag.HealthKits == 0 && bot.Health.Current > hurt && bag.Bottles == 1 && bag.Equipped == WeaponSlot.Bottle,
                "H and G still use the items", $"kits {bag.HealthKits}, bottles {bag.Bottles}, in hand {bag.Equipped}", E2EEvidence.VirtualKey);

            bag.RestoreState(0, 0, 0, 0, false, null, true, WeaponSlot.None);
            bag.TryEquip(WeaponSlot.Axe); // the change everybody hears about
            foreach (EquipmentSlice missing in new[] { EquipmentSlice.Pistol, EquipmentSlice.Medkit, EquipmentSlice.Bottle })
            {
                yield return OpenWheel(wheel);
                yield return Push(wheel, missing);
                if (missing == EquipmentSlice.Pistol) yield return Picture("wheel-not-carried");
                yield return ReleaseWheel();
                report.Check(bag.Equipped == WeaponSlot.Axe, "a missing item cannot be chosen", missing.ToString(), E2EEvidence.VirtualAction);
            }
            yield return Picture("hud-axe-only");
            bot.Weapon.OnFired -= Shot;
            axe.SwingStarted -= Swing;
        }

        // Medkit and bottle in the hand: the attack button uses them, one press spends one, and the keys H and G in the
        // same frame do not spend another.
        private IEnumerator ItemsInHand(EquipmentSelector wheel)
        {
            Inventory bag = bot.Inventory;
            var thrower = bot.Player.GetComponent<BottleThrower>();
            int shots = 0, throws = 0, impacts = 0, refused = 0;
            void Shot() => shots++;
            void Thrown(ThrownProjectile projectile) => throws++;
            void Refused() => refused++;
            void Heard(SoundEvent sound) { if (sound.Kind == SoundKind.BottleImpact) impacts++; }
            bot.Weapon.OnFired += Shot;
            thrower.OnThrown += Thrown;
            bag.OnKitRefused += Refused;
            SoundBus.Subscribe(Heard);
            try
            {
                bot.Health.Heal(bot.Health.Maximum);
                bag.RestoreState(20, 5, bag.KitCapacity, 2, true, null, true, WeaponSlot.Pistol);
                yield return OpenWheel(wheel);
                yield return Push(wheel, EquipmentSlice.Medkit);
                yield return ReleaseWheel();
                yield return WaitReal(() => bot.Camera.GameplayInputReady, 3f);
                yield return input.Click();
                yield return WaitFrames(2);
                report.Check(refused == 1 && bag.HealthKits == bag.KitCapacity && bag.Equipped == WeaponSlot.Medkit,
                    "a medkit is not used up at full health", $"kits {bag.HealthKits}, refused {refused}", E2EEvidence.VirtualAction);

                bot.Health.ApplyDamage(bot.Health.Maximum - 10);
                int hurt = bot.Health.Current;
                input.Hold(Key.H); // reaches the game in the same input update as the click
                yield return input.Click();
                input.Hold();
                yield return WaitFrames(3);
                report.Check(bag.HealthKits == bag.KitCapacity - 1 && bot.Health.Current > hurt && bag.Equipped == WeaponSlot.Medkit && shots == 0,
                    "LMB and H in one frame use one medkit", $"kits {bag.HealthKits}, health {hurt} -> {bot.Health.Current}", E2EEvidence.VirtualAction);

                bag.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Pistol);
                bag.TryEquip(WeaponSlot.Medkit);
                bot.Health.ApplyDamage(5);
                yield return WaitSeconds(0.5f);
                yield return input.Click();
                bool back = bag.HealthKits == 0 && bag.PistolEquipped;
                yield return input.Click();
                yield return WaitFrames(2);
                bool quiet = shots == 0 && bag.Loaded == 5;
                yield return WaitSeconds(0.5f);
                yield return input.Click();
                yield return WaitFrames(2);
                report.Check(back && quiet && shots == 1, "the last medkit gives the pistol back and a quick second click does not fire it",
                    $"kits {bag.HealthKits}, in hand {bag.Equipped}, quiet={quiet}, shots after the pause {shots}", E2EEvidence.VirtualAction);

                bot.Health.Heal(bot.Health.Maximum);
                bag.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Axe);
                yield return OpenWheel(wheel);
                yield return Push(wheel, EquipmentSlice.Bottle);
                yield return ReleaseWheel();
                yield return WaitReal(() => bot.Camera.GameplayInputReady, 3f);
                yield return WaitSeconds(1.5f); // past the cooldown of an earlier throw
                input.Hold(Key.G);
                yield return input.Click();
                input.Hold();
                yield return WaitFrames(3);
                bool one = throws == 1 && bag.Bottles == 1 && bag.Equipped == WeaponSlot.Bottle;
                for (int i = 0; i < 450 && impacts == 0; i++) yield return null;
                yield return WaitSeconds(1.5f);
                report.Check(one && impacts == 1, "LMB and G in one frame throw one bottle, which makes one noise",
                    $"throws {throws}, bottles {bag.Bottles}, impact sounds {impacts}", E2EEvidence.VirtualAction);
                yield return input.Click();
                yield return WaitFrames(2);
                report.Check(throws == 2 && bag.Bottles == 0 && bag.Equipped == WeaponSlot.Axe, "the last bottle gives the axe back",
                    $"throws {throws}, bottles {bag.Bottles}, in hand {bag.Equipped}", E2EEvidence.VirtualAction);
            }
            finally
            {
                bot.Weapon.OnFired -= Shot;
                thrower.OnThrown -= Thrown;
                bag.OnKitRefused -= Refused;
                SoundBus.Unsubscribe(Heard);
            }
        }

        private static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private static bool FitsScreen(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return corners.All(c => c.x > -0.5f && c.y > -0.5f && c.x < Screen.width + 0.5f && c.y < Screen.height + 0.5f);
        }

        // Every visible text must lie inside the area its designer gave it, measured with the real font.
        private bool InsideParents(RectTransform root)
        {
            bool fits = true;
            foreach (Text text in root.GetComponentsInChildren<Text>())
            {
                if (text.preferredHeight <= text.rectTransform.rect.height + 1f &&
                    (text.horizontalOverflow == HorizontalWrapMode.Wrap || text.preferredWidth <= text.rectTransform.rect.width + 1f)) continue;
                fits = false;
                report.Info($"text overflow: {text.name} '{text.text.Replace("\n", "|")}' {text.preferredWidth:F0}x{text.preferredHeight:F0} in {text.rectTransform.rect.size}");
            }
            return fits;
        }

        private IEnumerator WheelInterrupted(EquipmentSelector wheel)
        {
            var session = FindFirstObjectByType<GameSession>();
            bot.Inventory.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Axe);
            yield return OpenWheel(wheel);
            yield return Push(wheel, EquipmentSlice.Pistol);
            yield return input.Tap(Key.Escape);
            report.Check(session.State == GameState.Paused && !wheel.IsOpen && Time.timeScale == 0f && Cursor.lockState != CursorLockMode.Locked &&
                bot.Inventory.Equipped == WeaponSlot.Axe, "pause closes the wheel without a choice", $"{session.State}, time {Time.timeScale:F2}", E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(5);
            report.Check(session.IsPlaying && Time.timeScale == 1f && Cursor.lockState == CursorLockMode.Locked && !wheel.IsOpen,
                "resume returns normal speed and the cursor", $"time {Time.timeScale:F2}, {Cursor.lockState}", E2EEvidence.VirtualKey);
            yield return OpenWheel(wheel);
            bot.Health.ApplyDamage(bot.Health.Maximum);
            yield return WaitFrames(3);
            report.Check(session.State == GameState.Lost && !wheel.IsOpen && Time.timeScale == 0f, "death closes the wheel", $"time {Time.timeScale:F2}");
            input.Hold();
            int before = sceneLoads;
            session.Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++) yield return null;
            yield return WaitFrames(10);
            bool bound = bot.Bind();
            bot.CombatEnabled = false;
            yield return WaitReal(() => ScreenFader.Alpha <= 0f && bot.Camera.GameplayInputReady, 10f);
            report.Check(bound && Time.timeScale == 1f && Cursor.lockState == CursorLockMode.Locked &&
                bot.Player.TryGetComponent(out EquipmentSelector fresh) && !fresh.IsOpen && bot.Camera.GameplayInputReady,
                "restart after death in the wheel leaves nothing behind", $"time {Time.timeScale:F2}, {Cursor.lockState}");
        }

        // ================================================================ one weapon in one hand

        private sealed class HandModel
        {
            public WeaponSocketRig Rig;
            public Transform Root, Hand, Holster, Back, Pistol, Axe, Medkit, Bottle, Muzzle;
            public readonly Dictionary<string, object> Before = new();
        }

        private static readonly string[] Mounts = { "pistol", "axe", "medkit", "bottle" };
        private static readonly string[] MountFields = { "visual", "handSocket", "stowSocket" };

        /// <summary>The model that is wired for a thing on the player's rig, or null while only a stand-in exists.</summary>
        private Transform WiredVisual(string mount) =>
            bot.Player.TryGetComponent(out WeaponSocketRig rig) && Get(Get(rig, mount), "visual") is Transform real && real ? real : null;

        private bool WiredInHand(string mount)
        {
            Transform real = WiredVisual(mount);
            return real && Drawn(real) && Get(Get(bot.Player.GetComponent<WeaponSocketRig>(), mount), "handSocket") is Transform hand &&
                hand && real.parent == hand;
        }

        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(target, value);

        private static object Get(object target, string field) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(target);

        /// <summary>A stand-in for the character that art will deliver: sockets plus one model for each thing the player can hold.</summary>
        private HandModel BuildModel()
        {
            var model = new HandModel { Root = new GameObject("Test character").transform };
            Transform Child(string name, Transform parent, Vector3 at)
            {
                Transform t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.localPosition = at;
                return t;
            }
            Transform Shape(string name, Transform parent, Vector3 size)
            {
                Transform t = Child(name, parent, Vector3.zero);
                GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(t, false);
                part.transform.localScale = size;
                return t;
            }
            if (!bot.Player.TryGetComponent(out model.Rig)) model.Rig = bot.Player.AddComponent<WeaponSocketRig>();
            // Models that art has already wired step aside for the test shapes and come back in RemoveModel.
            model.Before["modelRoot"] = Get(model.Rig, "modelRoot");
            foreach (string mount in Mounts)
            {
                object part = Get(model.Rig, mount);
                foreach (string field in MountFields) model.Before[mount + field] = Get(part, field);
                if (Get(part, "visual") is Transform real && real) real.gameObject.SetActive(false);
            }
            model.Root.SetParent(bot.Player.transform, false);
            model.Hand = Child(WeaponSocketRig.HandSocketName, model.Root, new Vector3(0.4f, 1.2f, 0.4f));
            model.Holster = Child(WeaponSocketRig.HolsterSocketName, model.Root, new Vector3(0.3f, 0.9f, 0f));
            model.Back = Child(WeaponSocketRig.BackSocketName, model.Root, new Vector3(0f, 1.3f, -0.2f));
            model.Pistol = Shape("Real pistol", model.Root, new Vector3(0.05f, 0.1f, 0.25f));
            model.Muzzle = Child(WeaponSocketRig.MuzzleName, model.Pistol, new Vector3(0f, 0.04f, 0.2f));
            model.Axe = Shape("Real axe", model.Root, new Vector3(0.05f, 0.6f, 0.1f));
            model.Medkit = Shape("Real medkit", model.Root, new Vector3(0.25f, 0.17f, 0.1f));
            model.Bottle = Shape("Real bottle", model.Root, new Vector3(0.08f, 0.3f, 0.08f));
            Set(model.Rig, "modelRoot", model.Root);
            foreach ((string mount, Transform visual) in new[]
                     { ("pistol", model.Pistol), ("axe", model.Axe), ("medkit", model.Medkit), ("bottle", model.Bottle) })
            {
                object part = Get(model.Rig, mount);
                Set(part, "visual", visual);
                Set(part, "handSocket", null);
                Set(part, "stowSocket", null);
            }
            typeof(WeaponSocketRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(model.Rig, null);
            return model;
        }

        /// <summary>Takes the test shapes away and gives the rig back exactly what was wired before.</summary>
        private void RemoveModel(HandModel model)
        {
            Set(model.Rig, "modelRoot", model.Before["modelRoot"]);
            foreach (string mount in Mounts)
            {
                object part = Get(model.Rig, mount);
                foreach (string field in MountFields) Set(part, field, model.Before[mount + field]);
                Set(part, "initialized", false);
                Set(part, "currentParent", null);
            }
            typeof(WeaponSocketRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(model.Rig, null);
            Destroy(model.Root.gameObject);
        }

        private static bool Drawn(Transform t) =>
            t && t.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.gameObject.activeInHierarchy);

        /// <summary>How many visible copies of each thing are in the hand, indexed by <see cref="WeaponSlot"/>.</summary>
        private string InHand(HandModel model, out int[] shown)
        {
            var feedback = bot.Player.GetComponent<WeaponFeedback>();
            Transform standPistol = feedback.WeaponPivot.Find("Stand-in pistol");
            Transform standAxe = bot.Camera.CameraTarget.Find("AxePivot");
            Transform standMedkit = bot.Camera.CameraTarget.Find("MedkitPivot");
            Transform standBottle = bot.Camera.CameraTarget.Find("BottlePivot");
            // Without test shapes the models that art has wired count, if there are any.
            bool Real(Transform part, string mount) => model == null ? WiredInHand(mount) : Drawn(part) && part.parent == model.Hand;
            bool realPistol = Real(model?.Pistol, "pistol"), realAxe = Real(model?.Axe, "axe");
            bool realMedkit = Real(model?.Medkit, "medkit"), realBottle = Real(model?.Bottle, "bottle");
            shown = new int[5];
            shown[(int)WeaponSlot.Pistol] = (Drawn(standPistol) ? 1 : 0) + (realPistol ? 1 : 0);
            shown[(int)WeaponSlot.Axe] = (Drawn(standAxe) ? 1 : 0) + (realAxe ? 1 : 0);
            shown[(int)WeaponSlot.Medkit] = (Drawn(standMedkit) ? 1 : 0) + (realMedkit ? 1 : 0);
            shown[(int)WeaponSlot.Bottle] = (Drawn(standBottle) ? 1 : 0) + (realBottle ? 1 : 0);
            return $"pistol real={realPistol} stand-in={Drawn(standPistol)}, axe real={realAxe} stand-in={Drawn(standAxe)}, " +
                $"medkit real={realMedkit} stand-in={Drawn(standMedkit)}, bottle real={realBottle} stand-in={Drawn(standBottle)}";
        }

        private IEnumerator WeaponModels()
        {
            report.Intervention(E2EEvidence.ApiProbe, "attach test weapon models to the player's sockets; real art NOT RUN");
            bot.Inventory.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.None);
            var wrong = new List<string>();
            int frames = 0;
            HandModel model = null;

            // Both sides are compared after every single frame: a double or missing weapon for one frame is a fault too.
            IEnumerator Watch(string label, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    WeaponSlot held = bot.Inventory.Equipped;
                    yield return null;
                    if (bot.Inventory.Equipped != held) continue;
                    frames++;
                    string state = InHand(model, out int[] shown);
                    bool exact = true;
                    for (int slot = 1; slot < shown.Length; slot++) exact &= shown[slot] == ((int)held == slot ? 1 : 0);
                    if (!exact)
                        wrong.Add($"{label} {held}: {state}");
                }
            }
            IEnumerator Round(string label)
            {
                foreach (WeaponSlot slot in new[]
                         {
                             WeaponSlot.Pistol, WeaponSlot.Axe, WeaponSlot.None, WeaponSlot.Axe, WeaponSlot.Pistol, WeaponSlot.None,
                             WeaponSlot.Medkit, WeaponSlot.Pistol, WeaponSlot.Bottle, WeaponSlot.Axe, WeaponSlot.Medkit,
                             WeaponSlot.Bottle, WeaponSlot.None
                         })
                {
                    bot.Inventory.TryEquip(slot);
                    yield return Watch(label, 4);
                }
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                bot.Weapon.TryReload();
                yield return Watch(label + " reload", 6);
                bot.Inventory.TryEquip(WeaponSlot.Axe);
                yield return Watch(label + " switch in reload", 4);
                bot.Player.GetComponent<AxeMelee>().TryAttack();
                yield return Watch(label + " swing", 30);
            }

            string wired = string.Join(", ", Mounts.Where(m => WiredVisual(m)));
            report.Info($"weapon models wired on the player: {(wired.Length > 0 ? wired : "none, stand-ins only")}");
            yield return Round(wired.Length > 0 ? "as delivered" : "no model");
            model = BuildModel();
            yield return WaitFrames(2);
            yield return Round("model");
            bot.Inventory.TryEquip(WeaponSlot.Axe);
            yield return WaitFrames(2);
            bool stowed = Drawn(model.Pistol) && model.Pistol.parent == model.Holster;
            bot.Inventory.TryEquip(WeaponSlot.Pistol);
            yield return WaitFrames(2);
            stowed &= Drawn(model.Axe) && model.Axe.parent == model.Back;
            report.Check(stowed && !Drawn(model.Medkit) && !Drawn(model.Bottle),
                "the other weapon waits in its holster, medkit and bottle are hidden", InHand(model, out _));

            // A shot from the hip flashes when the hand has come up: measured in the frame the flash is first lit.
            var flash = new FlashRecord();
            LateLook late = WatchFlash(flash, model.Muzzle);
            yield return WaitSeconds(0.5f);
            bot.Weapon.TryFire();
            for (float t = 0f; t < 0.3f && flash.After < 0f; t += Time.deltaTime) yield return null;
            Destroy(late.gameObject);
            report.Check(flash.After >= 0f && flash.After <= 0.18f && flash.Gap < 0.02f, "shot effects start at the muzzle of the model",
                $"{flash.Gap:F3} m, {flash.After:F2} s after the shot, barrel {flash.Off:F0} deg beside the view, raised {bot.Motor.ShotWeight:F2}, input {bot.Motor.enabled}");
            yield return WaitFrames(3);

            object pistol = Get(model.Rig, "pistol");
            Set(pistol, "handSocket", null);
            yield return Round("no hand socket");
            Set(pistol, "handSocket", model.Hand);
            Renderer shape = model.Pistol.GetComponentInChildren<Renderer>(true);
            shape.enabled = false;
            yield return Round("model without a picture");
            shape.enabled = true;
            model.Rig.enabled = false;
            yield return Round("rig off");
            model.Rig.enabled = true;
            yield return WaitFrames(1);
            yield return Round("rig on again");
            report.Check(wrong.Count == 0, "exactly one weapon in the hand on every frame",
                wrong.Count == 0 ? $"{frames} frames in 6 setups" : $"{wrong.Count} of {frames}: " + string.Join("; ", wrong.Distinct().Take(6)));

            RemoveModel(model);
            yield return WaitFrames(2);
        }

        /// <summary>
        /// The same checks on a player whose weapons are already wired, as after the art delivery, and proof that they leave
        /// that wiring as it was. The delivered models are test shapes here too.
        /// </summary>
        private IEnumerator DeliveredModels()
        {
            HandModel delivered = BuildModel();
            yield return WaitFrames(2);
            yield return WeaponModels();
            bool kept = Get(delivered.Rig, "modelRoot") as Transform == delivered.Root &&
                WiredVisual("pistol") == delivered.Pistol && WiredVisual("axe") == delivered.Axe &&
                WiredVisual("medkit") == delivered.Medkit && WiredVisual("bottle") == delivered.Bottle;
            bot.Inventory.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.Axe);
            yield return WaitFrames(2);
            kept &= WiredInHand("axe") && Drawn(delivered.Pistol) && delivered.Pistol.parent == delivered.Holster;
            report.Check(kept, "the weapon checks leave wired models as they found them", InHand(null, out _));
            RemoveModel(delivered);
            yield return WaitFrames(2);
        }

        // ================================================================ scenario "storage"

        private IEnumerator StorageScenario()
        {
            report.Info("=== scenario storage: open, close with loot inside, open again, take, close");
            foreach (string chapter in new[] { "ForgottenCity", "SilentHospital" })
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind())
                {
                    Abort("player present", chapter);
                    yield break;
                }
                bot.CombatEnabled = false;
                yield return WaitFrames(3);
                npcs.RemoveEnemies("this scenario tests the player's hands");
                yield return WaitReal(() => ScreenFader.Alpha <= 0f, 10f);
                var interactor = bot.Player.GetComponent<Interactor>();
                OpenableContainer[] boxes = FindObjectsByType<OpenableContainer>(FindObjectsSortMode.None).OrderBy(b => PathOf(b)).ToArray();
                report.Intervention(E2EEvidence.ApiProbe, $"{chapter}: enemies off, stand in front of each of the {boxes.Length} storage parts, interact through the Interactor");
                foreach (OpenableContainer box in boxes)
                    yield return StoragePartChecks(box, interactor);
            }
        }

        private IEnumerator LookAt(Vector3 point)
        {
            for (int i = 0; i < 12; i++)
            {
                bot.AimAt(point);
                yield return null;
            }
        }

        // Why the interactor does not offer a pickup, for the report only.
        private string Explain(Pickup loot)
        {
            Vector3 eye = bot.Camera.CameraTarget.position, at = loot.GetComponent<Collider>().bounds.center;
            Transform cam = Camera.main.transform;
            bool clear = bot.Player.GetComponent<PlayerAim>().TryGetHit(Camera.main, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide, out RaycastHit hit, out RaycastHit block);
            return $"clear {clear}, hit {(hit.collider ? hit.collider.name : "-")} {Vector3.Distance(eye, hit.point):F2} m from the eye, blocked by {(block.collider ? block.collider.name : "-")}, " +
                   $"loot {Vector3.Distance(eye, at):F2} m from the eye, {Vector3.Cross(cam.forward, at - cam.position).magnitude:F2} m beside the line, ahead {Vector3.Dot(at - eye, cam.forward):F2}, eye {eye:F2}, loot {at:F2}, cam {cam.position:F2}";
        }

        private IEnumerator StoragePartChecks(OpenableContainer box, Interactor interactor)
        {
            string name = $"{box.transform.parent.name}/{box.name}";
            Pickup loot = FindObjectsByType<Pickup>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(p => box.Owns(p));
            bot.Inventory.RestoreState(2, 2, 0, 0, true, null, true, WeaponSlot.None);
            Transform unit = box.transform.parent;
            bot.Motor.Teleport(unit.position + unit.forward * 1.25f, unit.eulerAngles.y + 180f);
            yield return WaitFrames(6);
            Collider face = StorageFace(box);
            IEnumerator Finish() { for (int i = 0; i < 100 && (i < 2 || box.IsMoving); i++) yield return null; }

            yield return LookAt(face.bounds.center);
            bool opened = ReferenceEquals(interactor.GetTarget(), box) && box.Prompt == "Open" && interactor.TryInteract();
            yield return Finish();
            yield return LookAt(face.bounds.center);
            interactor.GetTarget();
            string closePrompt = box.Prompt;
            if (closePrompt != "Close")
            {
                Transform cam = Camera.main.transform;
                RaycastHit[] line = Physics.RaycastAll(cam.position, cam.forward, 8f).OrderBy(h => h.distance).Take(4).ToArray();
                report.Info($"aim at the open front of {name}: target {interactor.Aimed.collider}, camera {cam.position:F2} pitch {cam.eulerAngles.x:F0}, " +
                    $"eye {bot.Camera.CameraTarget.position:F2}, face {face.bounds.center:F2}, line " + string.Join(" > ", line.Select(h => $"{h.collider.name} {h.point:F2} n{h.normal:F1}")));
            }
            bool had = box.HasLoot;
            Vector3 lootAt = loot ? loot.transform.localPosition : Vector3.zero;
            bool closed = opened && box.IsOpen && closePrompt == "Close" && interactor.TryInteract();
            yield return Finish();
            bool safe = !loot || !box.IsOpen && loot.gameObject.activeSelf && !loot.GetComponent<Collider>().enabled && loot.transform.localPosition == lootAt;
            int ammo = bot.Inventory.Ammo, kits = bot.Inventory.HealthKits, bottles = bot.Inventory.Bottles;

            yield return LookAt(face.bounds.center);
            bool reopened = interactor.GetTarget() != null && interactor.TryInteract();
            yield return Finish();
            bool taken = !had;
            string takeInfo = "empty part";
            if (loot && had)
            {
                // Wherever a person may stand to look inside, not only at the ideal distance.
                var blocked = new List<string>();
                Vector3 good = bot.Position;
                Vector3 across = Vector3.ProjectOnPlane(box.transform.position - unit.position, unit.forward);
                across.y = 0f;
                foreach (float distance in new[] { 0.6f, 0.8f, 1f, 1.25f, 1.6f })
                foreach (float side in new[] { -0.4f, 0f, 0.4f })
                {
                    bot.Motor.Teleport(unit.position + across + unit.forward * distance + unit.right * side, unit.eulerAngles.y + 180f);
                    yield return WaitFrames(8);
                    yield return LookAt(loot.GetComponent<Collider>().bounds.center);
                    if (ReferenceEquals(interactor.GetTarget(), loot) || ReferenceEquals(interactor.GetTarget(), box) && box.Prompt == loot.Prompt)
                    {
                        good = bot.Position;
                        continue;
                    }
                    Transform cam = Camera.main.transform;
                    var line = Physics.RaycastAll(cam.position, cam.forward, 9f).OrderBy(h => h.distance).Take(3).Select(h => $"{h.collider.name} {h.distance:F2}");
                    blocked.Add($"{distance:F2}/{side:F1} at {Vector3.Dot(bot.Position - unit.position, unit.forward):F2} -> {(interactor.GetTarget() as Component)?.name ?? "nothing"} (cam-eye {Vector3.Distance(cam.position, bot.Camera.CameraTarget.position):F2}: {string.Join(" > ", line)}; {Explain(loot)})");
                }
                report.Info($"loot of {name} in reach from {15 - blocked.Count} of 15 places. " + string.Join("; ", blocked));
                report.Check(blocked.Count <= 6, "loot in an open part can be taken from most places in front of it", $"{name}: {15 - blocked.Count} of 15");
                // The closed neighbour may hide it from one place or another, so take it from a place that works.
                bot.Motor.Teleport(good, unit.eulerAngles.y + 180f);
                yield return WaitFrames(20);
                yield return LookAt(loot.GetComponent<Collider>().bounds.center);
                IInteractable target = interactor.GetTarget();
                takeInfo = $"aim at loot finds {(target as Component ? ((Component)target).name : "nothing")} '{target?.Prompt}'";
                interactor.TryInteract();
                yield return null;
                int gained = bot.Inventory.Ammo - ammo + bot.Inventory.HealthKits - kits + bot.Inventory.Bottles - bottles;
                int grant = loot.Config.ItemKind == Config.PickupConfig.Kind.Ammo ? loot.Config.AmmoAmount : 1;
                taken = !loot.gameObject.activeSelf && !box.HasLoot && (gained == grant || loot.Config.ItemKind == Config.PickupConfig.Kind.QuestItem);
                takeInfo += $", gained {gained}/{grant}";
            }
            // Closed and opened once more: what was taken must not come back.
            yield return LookAt(face.bounds.center);
            interactor.TryInteract();
            yield return Finish();
            bool shut = !box.IsOpen;
            yield return LookAt(face.bounds.center);
            interactor.TryInteract();
            yield return Finish();
            bool empty = box.IsOpen && !box.HasLoot && (!loot || !had || !loot.gameObject.activeSelf);
            // Left shut, or an open upper drawer would hide the lower one from the next check.
            yield return LookAt(face.bounds.center);
            interactor.TryInteract();
            yield return Finish();
            report.Check(opened && closed && safe && reopened && taken && shut && empty, "storage closes with its loot and gives it once",
                $"{name}: opened {opened}, '{closePrompt}' {closed}, loot safe {safe}, reopened {reopened}, taken {taken} ({takeInfo}), closed again {shut}, stays empty {empty}",
                E2EEvidence.InputBypass);
        }

        // ================================================================ cables of the generator

        /// <summary>Direct rule calls, for scenarios that only need a running generator.</summary>
        private IEnumerator StartGenerator(ObjectiveSwitch generator)
        {
            report.Intervention(E2EEvidence.ApiProbe, "cables of the generator connected by rule calls, mouse skipped");
            bool answered = false;
            // A hit closes the panel, also in the short moment between the last cable and the start.
            for (int attempt = 0; attempt < 5 && !generator.IsActivated && bot.Alive; attempt++)
            {
                answered |= generator.TryInteract(bot.Inventory);
                if (!generator.TryGetComponent(out WirePuzzle puzzle) || !puzzle.IsOpen) continue;
                for (int wire = 0; wire < WirePuzzle.WireCount; wire++) puzzle.Connect(wire, puzzle.SocketOf(wire));
                yield return WaitReal(() => generator.IsActivated || !puzzle.IsOpen, 5f);
                yield return null;
            }
            if (!answered) report.Fail("generator answers", generator.Prompt);
        }

        /// <summary>Drags every loose cable to its terminal with the mouse, at a calm human pace.</summary>
        private IEnumerator ConnectCables(WirePuzzle puzzle)
        {
            yield return WaitFrames(8);
            for (int wire = 0; wire < WirePuzzle.WireCount && puzzle.IsOpen; wire++)
            {
                WirePuzzleView view = WirePuzzleView.Current;
                if (!view || puzzle.IsConnected(wire)) continue;
                yield return input.Drag(view.PlugPoint(wire), view.SocketPoint(puzzle.SocketOf(wire)), 30);
                yield return WaitFrames(12);
            }
        }

        private IEnumerator WiresScenario()
        {
            report.Info($"=== scenario wires: cable panel of the generator at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("Awakening");
            var generator = FindFirstObjectByType<ObjectiveSwitch>();
            if (!bot.Bind() || !generator || !generator.TryGetComponent(out WirePuzzle puzzle))
            {
                Abort("cable panel setup", "player, generator or panel missing");
                yield break;
            }
            yield return WaitForTitle();
            yield return WaitReal(() => Sound && Sound.SfxReady, AudioTimeout);
            bot.CombatEnabled = false;
            npcs.RemoveEnemies("this scenario tests the player's hands");
            var session = FindFirstObjectByType<GameSession>();
            var objectives = FindFirstObjectByType<ObjectiveSystem>();
            var wave = FindFirstObjectByType<EnemyWaveSpawner>();
            int raised = 0, alarms = 0;
            void Raised() => raised++;
            void Heard(SoundEvent sound) { if (sound.Kind == SoundKind.Alarm && sound.Source == generator.gameObject) alarms++; }
            generator.Activated += Raised;
            SoundBus.Published += Heard;
            report.Check(!generator.TryInteract(bot.Inventory) && !puzzle.IsOpen, "panel stays shut before its step", generator.Prompt, E2EEvidence.ApiProbe);
            report.Intervention(E2EEvidence.ApiProbe, "enemies off, complete the steps before the generator and stand in front of it");
            while (objectives.Current is { } step && step.Id != generator.EventId)
                if (step.Kind == Config.ObjectiveSequence.Kind.CollectItem) bot.Inventory.TryAddQuestItem(step.Id);
                else objectives.Report(step.Id);

            var result = new E2EResult();
            yield return bot.Interact(generator, generator.GetComponent<Collider>(), result);
            yield return WaitFrames(12);
            WirePuzzleView view = WirePuzzleView.Current;
            report.Check(result.Ok && puzzle.IsOpen && view && !generator.IsActivated && raised == 0 && !wave.HasStarted,
                "generator opens the panel and does not start", $"{result.Reason} open={puzzle.IsOpen}", E2EEvidence.InputBypass);
            if (!view) yield break;
            report.Check(Cursor.lockState != CursorLockMode.Locked && !bot.Camera.GameplayInputReady && session.IsPlaying && Time.timeScale == 1f,
                "cursor free, no gameplay input, game goes on", $"{Cursor.lockState}");
            report.Check(FitsScreen(view.Panel) && InsideParents(view.Panel), "panel fits the screen", $"{Screen.width}x{Screen.height}");
            Rect box = ScreenRect(view.Panel), goal = ScreenRect(FindFirstObjectByType<SessionHud>().ObjectiveArea);
            report.Check(!box.Overlaps(goal), "panel leaves the objective text free", $"panel {box}, objective {goal}");
            yield return Picture("wires-open");
            bool crossed = Enumerable.Range(0, WirePuzzle.WireCount).All(w => puzzle.SocketOf(w) != w && puzzle.SocketOf(w) >= 0);
            report.Check(crossed, "every cable has one terminal, none straight across",
                string.Join(" ", Enumerable.Range(0, WirePuzzle.WireCount).Select(w => $"{WirePuzzleView.PhaseNames[w]}>{puzzle.SocketOf(w) + 1}")));

            // Nothing else reacts meanwhile.
            Vector3 stand = bot.Position;
            float yaw = bot.Camera.Yaw;
            WeaponSlot held = bot.Inventory.Equipped;
            bot.Motor.ScriptedMove = null;
            input.Hold(Key.W, Key.Tab, Key.Digit1);
            for (int i = 0; i < 25; i++)
            {
                input.MoveMouse(new Vector2(12f, 5f));
                yield return null;
            }
            input.Hold();
            yield return WaitFrames(3);
            report.Check(Vector3.Distance(stand, bot.Position) < 0.05f && Mathf.Approximately(yaw, bot.Camera.Yaw) && bot.Inventory.Equipped == held &&
                Time.timeScale == 1f && puzzle.IsOpen, "no walking, turning or weapon change behind the panel",
                $"moved {Vector3.Distance(stand, bot.Position):F2} m", E2EEvidence.VirtualAction);

            int rejects = Sound.Played(SoundCue.WireReject), connects = Sound.Played(SoundCue.WireConnect);
            int wrongSocket = Enumerable.Range(0, WirePuzzle.WireCount).First(s => puzzle.WireAt(s) != 0);
            yield return input.Drag(view.PlugPoint(0), view.SocketPoint(wrongSocket));
            yield return WaitFrames(4);
            report.Check(puzzle.ConnectedCount == 0 && !puzzle.IsConnected(0) && Sound.Played(SoundCue.WireReject) == rejects + 1 &&
                Sound.Played(SoundCue.WireConnect) == connects && view.StatusText == "WRONG TERMINAL", "wrong terminal is refused with a sound",
                $"'{view.StatusText}'", E2EEvidence.VirtualAction);
            yield return Picture("wires-wrong");
            yield return WaitSeconds(0.6f);
            yield return input.Drag(view.PlugPoint(0), view.PlugPoint(0) + new Vector2(60f, 5f) * (Screen.height / 1080f));
            yield return WaitFrames(3);
            report.Check(puzzle.ConnectedCount == 0 && view.Held < 0, "a cable dropped between the terminals springs back", $"{puzzle.ConnectedCount}", E2EEvidence.VirtualAction);
            yield return WaitSeconds(0.5f);
            yield return input.Drag(view.PlugPoint(0), view.SocketPoint(puzzle.SocketOf(0)));
            yield return WaitFrames(4);
            report.Check(puzzle.IsConnected(0) && puzzle.ConnectedCount == 1 && Sound.Played(SoundCue.WireConnect) == connects + 1 && !generator.IsActivated,
                "right terminal takes the cable", $"{puzzle.ConnectedCount}/4", E2EEvidence.VirtualAction);
            yield return WaitSeconds(0.4f);
            yield return Picture("wires-one");

            yield return input.Tap(Key.Escape);
            yield return WaitFrames(12);
            report.Check(!puzzle.IsOpen && !WirePuzzleView.Current && session.IsPlaying && Cursor.lockState == CursorLockMode.Locked &&
                bot.Camera.GameplayInputReady && !generator.IsActivated && raised == 0, "Escape steps away without pausing",
                $"{session.State}, {Cursor.lockState}", E2EEvidence.VirtualKey);
            stand = bot.Position;
            bot.Motor.ScriptedMove = new Vector2(0f, -1f);
            yield return WaitSeconds(0.5f);
            bot.Stop();
            report.Check(Vector3.Distance(stand, bot.Position) > 0.4f, "the player walks again", $"{Vector3.Distance(stand, bot.Position):F2} m");
            yield return input.Tap(Key.Escape);
            bool paused = session.State == GameState.Paused;
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(4);
            report.Check(paused && session.IsPlaying, "the next Escape pauses as always", "", E2EEvidence.VirtualKey);

            IEnumerator Reopen()
            {
                yield return bot.Interact(generator, generator.GetComponent<Collider>(), result);
                yield return WaitFrames(12);
            }
            yield return Reopen();
            report.Check(puzzle.IsOpen && puzzle.ConnectedCount == 1, "opened again with the connected cable in place", $"{puzzle.ConnectedCount}/4");
            session.Pause();
            yield return WaitFrames(3);
            bool shut = !puzzle.IsOpen && Time.timeScale == 0f;
            session.Resume();
            yield return WaitFrames(5);
            report.Check(shut && Cursor.lockState == CursorLockMode.Locked && bot.Camera.GameplayInputReady && Time.timeScale == 1f, "pause closes the panel, resume plays on",
                $"{Cursor.lockState}, time {Time.timeScale:F1}", E2EEvidence.ApiProbe);
            yield return Reopen();
            bot.Health.ApplyDamage(15);
            yield return WaitFrames(5);
            report.Check(!puzzle.IsOpen && bot.Camera.GameplayInputReady && Cursor.lockState == CursorLockMode.Locked, "a hit throws the player out of the panel", $"hp {bot.Health.Current}");

            // Death with the panel open, then a fresh attempt.
            yield return Reopen();
            bot.Health.ApplyDamage(bot.Health.Maximum);
            yield return WaitFrames(5);
            report.Check(session.State == GameState.Lost && !puzzle.IsOpen && !WirePuzzle.HoldsEscape, "death closes the panel", session.State.ToString());
            generator.Activated -= Raised;
            int before = sceneLoads;
            session.Restart();
            for (int i = 0; i < 900 && sceneLoads == before; i++) yield return null;
            yield return WaitFrames(10);
            bot.Bind();
            bot.CombatEnabled = false;
            yield return WaitReal(() => ScreenFader.Alpha <= 0f && bot.Camera.GameplayInputReady, 10f);
            generator = FindFirstObjectByType<ObjectiveSwitch>();
            puzzle = generator.GetComponent<WirePuzzle>();
            objectives = FindFirstObjectByType<ObjectiveSystem>();
            wave = FindFirstObjectByType<EnemyWaveSpawner>();
            session = FindFirstObjectByType<GameSession>();
            report.Check(!puzzle.IsOpen && puzzle.ConnectedCount == 0 && !generator.IsActivated && Cursor.lockState == CursorLockMode.Locked && Time.timeScale == 1f,
                "restart brings back the untouched panel", $"{puzzle.ConnectedCount}/4");

            npcs.RemoveEnemies("this scenario tests the player's hands");
            while (objectives.Current is { } step && step.Id != generator.EventId)
                if (step.Kind == Config.ObjectiveSequence.Kind.CollectItem) bot.Inventory.TryAddQuestItem(step.Id);
                else objectives.Report(step.Id);
            raised = alarms = 0;
            generator.Activated += Raised;
            yield return Reopen();
            float started = Time.time;
            yield return ConnectCables(puzzle);
            float solved = Time.time - started;
            bool waits = puzzle.IsSolved && !generator.IsActivated;
            yield return Picture("wires-done");
            yield return WaitReal(() => generator.IsActivated, 5f);
            yield return WaitSeconds(1f);
            report.Check(waits && generator.IsActivated && raised == 1 && alarms == 1 && wave.HasStarted && objectives.Current?.Id != generator.EventId &&
                !puzzle.IsOpen && Cursor.lockState == CursorLockMode.Locked, "all four cables start the generator once",
                $"raised {raised}, alarms {alarms}, wave {wave.HasStarted}, step {objectives.Current?.Id}", E2EEvidence.VirtualAction);
            report.Info($"cables connected by the scripted mouse in {solved:F1} s of game time. Time for a person: NOT RUN");
            bool again = generator.TryInteract(bot.Inventory);
            yield return WaitSeconds(3f);
            report.Check(!again && !puzzle.IsOpen && raised == 1 && alarms == 1, "a running generator does not open the panel again", generator.Prompt, E2EEvidence.ApiProbe);
            var door = FindObjectsByType<Door>(FindObjectsSortMode.None).First(d => d.EventId == "aw_stairwell_door");
            report.Check(door.TryInteract(bot.Inventory), "stair door opens after the power is back", door.Prompt, E2EEvidence.ApiProbe);
            generator.Activated -= Raised;
            SoundBus.Published -= Heard;
        }
    }
}
#endif
