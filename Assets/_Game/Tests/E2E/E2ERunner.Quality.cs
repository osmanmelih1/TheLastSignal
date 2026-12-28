#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>GAMEPLAY-QUALITY-OVERNIGHT-05: the bottle aim, the texts of the HUD and the clue of the radio.</summary>
    public sealed partial class E2ERunner
    {
        // ================================================================ scenario "bottle-aim"

        private IEnumerator BottleAimScenario()
        {
            report.Info($"=== scenario bottle-aim: RMB preview, LMB and G throws, clean-up, camera at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            Random.InitState(5);
            yield return LoadScene("LastSignal");
            if (!bot.Bind() || !bot.Player.TryGetComponent(out EquipmentSelector wheel) || !bot.Player.TryGetComponent(out BottleThrower thrower))
            {
                Abort("bottle aim setup", "no player, wheel or thrower in LastSignal");
                yield break;
            }
            string entry = E2EPlayerBot.Describe(bot.Health, bot.Inventory);
            yield return WaitForTitle();
            bot.CombatEnabled = bot.UseKits = false;
            yield return AimButtons(thrower);
            yield return AimAccuracy(thrower);
            yield return AimAtEnemy(thrower);
            yield return AimCamera(thrower);
            yield return AimInterrupted(thrower, wheel);
            yield return AimAfterDeath(entry);
            bot.CombatEnabled = bot.UseKits = true;
        }

        private void HoldBottles(int bottles)
        {
            bot.Inventory.RestoreState(20, 5, 0, bottles, true, null, true, WeaponSlot.Pistol);
            bot.Inventory.TryEquip(WeaponSlot.Bottle); // through the normal door, so HUD and models follow
        }

        /// <summary>Which button does what, and how often.</summary>
        private IEnumerator AimButtons(BottleThrower thrower)
        {
            Inventory bag = bot.Inventory;
            BottleAimView view = thrower.AimView;
            int shots = 0, throws = 0, noises = 0, swings = 0;
            void Shot() => shots++;
            void Thrown(ThrownProjectile projectile) => throws++;
            void Swing() => swings++;
            void Heard(SoundEvent sound) { if (sound.Kind == SoundKind.BottleImpact) noises++; }
            var axe = bot.Player.GetComponent<AxeMelee>();
            bot.Weapon.OnFired += Shot;
            thrower.OnThrown += Thrown;
            axe.SwingStarted += Swing;
            SoundBus.Subscribe(Heard);
            try
            {
                Put(new Vector3(0f, 12f, 35f), 180f);
                bot.Camera.SetLook(180f, 0f);
                HoldBottles(3);
                yield return WaitFrames(20);
                bool before = view.Visible;
                input.HoldAim(true);
                yield return WaitFrames(20);
                report.Check(!before && view.Visible && view.RingVisible && bot.Camera.AimWeight == 1f && bot.Camera.BottleAim, "RMB with the bottle in the hand shows the flight and its end",
                    $"before {before}, path {view.Visible}, ring {view.RingVisible}, shoulder {bot.Camera.AimWeight:F2}", E2EEvidence.VirtualAction);
                yield return Picture("bottle-aim-roof");
                Vector3 promised = view.Prediction.ImpactPoint;
                yield return input.Click(true);
                yield return WaitFrames(2);
                report.Check(throws == 1 && bag.Bottles == 2 && shots == 0 && swings == 0 && bag.Ammo == 20 && !view.Visible,
                    "LMB throws exactly one bottle and nothing else; no preview while the next one is not ready",
                    $"throws {throws}, bottles {bag.Bottles}, shots {shots}, swings {swings}, preview {view.Visible}", E2EEvidence.VirtualAction);
                for (int i = 0; i < 300 && noises == 0; i++) yield return null;
                yield return WaitSeconds(0.9f);
                report.Check(noises == 1 && view.Visible, "one noise per bottle and the preview comes back with the next bottle", $"noises {noises}, preview {view.Visible}, promised {promised:F1}");
                input.Hold(Key.G);
                yield return input.Click(true);
                input.Hold();
                yield return WaitFrames(2);
                report.Check(throws == 2 && bag.Bottles == 1, "LMB and G together while aiming throw one bottle", $"throws {throws}, bottles {bag.Bottles}", E2EEvidence.VirtualAction);
                yield return WaitSeconds(1f);
                input.HoldAim(false);
                yield return WaitFrames(2);
                report.Check(!view.Visible && !view.RingVisible, "releasing RMB takes the preview away", "", E2EEvidence.VirtualAction);
                yield return WaitSeconds(0.4f);
                report.Check(bot.Camera.AimWeight == 0f, "and the camera returns", $"{bot.Camera.AimWeight:F2}");

                // The quick throw needs no aiming and no bottle in the hand.
                bag.RestoreState(20, 5, 0, 2, true, null, true, WeaponSlot.Pistol);
                yield return WaitFrames(2);
                yield return input.Tap(Key.G);
                yield return WaitFrames(2);
                report.Check(throws == 3 && bag.Bottles == 1 && bag.PistolEquipped && !view.Visible, "G still throws at once with the pistol in the hand",
                    $"throws {throws}, in hand {bag.Equipped}", E2EEvidence.VirtualAction);
                yield return WaitSeconds(1f);
                input.HoldAim(true);
                yield return WaitFrames(20);
                bool pistolOnly = !view.Visible && bot.Camera.AimWeight == 1f && !bot.Camera.BottleAim;
                yield return input.Click(true);
                yield return WaitFrames(2);
                report.Check(pistolOnly && shots == 1 && throws == 3, "RMB with the pistol aims the pistol and shows no bottle path", $"shots {shots}, throws {throws}", E2EEvidence.VirtualAction);
                input.HoldAim(false);

                // The last bottle: the preview goes with it, and the held button does not fire what comes into the hand.
                HoldBottles(1);
                yield return WaitSeconds(0.5f);
                input.HoldAim(true);
                yield return WaitFrames(15);
                bool shown = view.Visible;
                yield return input.Click(true);
                yield return WaitSeconds(1f);
                report.Check(shown && throws == 4 && bag.Bottles == 0 && !view.Visible && shots == 1 && !thrower.TryThrow(), "without a bottle there is no preview and no throw, and the held buttons do not fire the pistol",
                    $"throws {throws}, bottles {bag.Bottles}, in hand {bag.Equipped}, preview {view.Visible}, shots {shots}", E2EEvidence.VirtualAction);
                input.HoldAim(false);
                yield return WaitFrames(20);
                report.Check(noises == throws, "as many noises as bottles", $"{noises} / {throws}");
            }
            finally
            {
                bot.Weapon.OnFired -= Shot;
                thrower.OnThrown -= Thrown;
                axe.SwingStarted -= Swing;
                SoundBus.Unsubscribe(Heard);
            }
        }

        /// <summary>Real throws from real places. The distance between the ring and the real contact is the result.</summary>
        private IEnumerator AimAccuracy(BottleThrower thrower)
        {
            var throwsAt = new (string name, Vector3 stand, float yaw, float pitch)[]
            {
                ("open floor", new Vector3(0f, 12f, 35f), 180f, 8f), ("open floor", new Vector3(0f, 12f, 35f), 180f, 20f),
                ("open floor, far", new Vector3(0f, 12f, 35f), 180f, -12f), ("open floor, high", new Vector3(2f, 12f, 38f), 190f, -28f),
                ("landing pad", new Vector3(8f, 12f, 26f), 215f, 4f), ("landing pad", new Vector3(-6f, 12f, 25f), 140f, 12f),
                ("wall 2 m ahead", new Vector3(-8f, 12f, 38f), 0f, 0f), ("wall 1 m ahead", new Vector3(-8f, 12f, 39f), 0f, -8f),
                ("wall close beside", new Vector3(-10.6f, 12f, 43f), 0f, 0f), ("west parapet", new Vector3(-15f, 12f, 22f), 270f, 5f),
                ("ventilation box", new Vector3(-5f, 12f, 25f), 0f, 2f), ("ventilation box, over it", new Vector3(-5f, 12f, 22f), 0f, -18f),
                ("tank, slanted", new Vector3(2f, 12f, 33f), 20f, 0f), ("tank, grazing", new Vector3(-1f, 12f, 33f), 28f, -4f),
                ("radio canopy", new Vector3(-12f, 12f, 25f), 180f, -4f), ("radio canopy, under it", new Vector3(-12f, 12f, 23f), 180f, 6f),
                ("feet", new Vector3(5f, 12f, 40f), 90f, 55f), ("stairhouse corner", new Vector3(8f, 12f, 48f), 70f, 0f),
                ("over the edge", new Vector3(18f, 12f, 38f), 90f, -5f), ("crouching", new Vector3(3f, 12f, 28f), 200f, 6f)
            };
            var errors = new List<float>();
            var rows = new List<string>();
            int crossed = 0, unmarked = 0, late = 0;
            ThrownProjectile flying = null;
            Vector3 landed = default;
            bool done = false;
            void Impact(ThrownProjectile projectile, Vector3 point) { landed = point; done = true; }
            void Thrown(ThrownProjectile projectile) { flying = projectile; projectile.Impacted += Impact; }
            thrower.OnThrown += Thrown;
            var watch = new System.Diagnostics.Stopwatch();
            float slowest = 0f, total = 0f;
            int measured = 0;
            try
            {
                foreach (var (name, stand, yaw, pitch) in throwsAt)
                {
                    HoldBottles(3);
                    Put(stand, yaw);
                    if (name == "crouching") yield return input.Tap(Key.C);
                    input.HoldAim(true);
                    for (int i = 0; i < 45; i++) // past the cooldown, camera at rest
                    {
                        bot.Camera.SetLook(yaw, pitch);
                        yield return null;
                    }
                    ThrowPrediction prediction = thrower.AimView.Prediction;
                    for (int i = 0; i < 20; i++)
                    {
                        watch.Restart();
                        thrower.TryPredict(prediction);
                        float ms = (float)watch.Elapsed.TotalMilliseconds;
                        slowest = Mathf.Max(slowest, ms);
                        total += ms;
                        measured++;
                    }
                    bool promised = prediction.HasImpact;
                    Vector3 point = prediction.ImpactPoint;
                    float seconds = prediction.FlightSeconds;
                    for (int i = 1; i < prediction.Count - 1; i++)
                        if (Physics.Linecast(prediction.Points[i - 1], prediction.Points[i], out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                            !wall.transform.IsChildOf(bot.Player.transform))
                            crossed++;
                    done = false;
                    yield return input.Click(true);
                    float left = Time.time;
                    for (int i = 0; i < 420 && !done && flying; i++) yield return null;
                    if (name == "crouching") yield return input.Tap(Key.C);
                    if (!promised)
                    {
                        // Further than the preview looks: it must not name a place, and the bottle must really fly that long.
                        unmarked++;
                        if (Time.time - left < seconds - 0.1f) late++;
                        rows.Add($"{name}: no ring, flew on for {Time.time - left:F1} s");
                        continue;
                    }
                    float error = done ? Vector3.Distance(landed, point) : float.PositiveInfinity;
                    errors.Add(error);
                    rows.Add($"{name}: {error:F2} m at {Vector3.Distance(stand, point):F1} m");
                }
            }
            finally
            {
                thrower.OnThrown -= Thrown;
                input.HoldAim(false);
            }
            errors.Sort();
            report.Info("BOTTLE AIM " + string.Join(" | ", rows));
            report.Info($"BOTTLE AIM {errors.Count} throws with a ring, {unmarked} beyond the preview: distance between ring and real contact median {errors[errors.Count / 2]:F3} m, " +
                $"mean {errors.Average():F3} m, 90% within {errors[Mathf.CeilToInt(errors.Count * 0.9f) - 1]:F3} m, largest {errors[^1]:F3} m. " +
                $"One prediction {total / measured:F3} ms on average, slowest {slowest:F3} ms");
            report.Check(errors.Count >= 15 && errors[errors.Count / 2] < 0.12f && errors[Mathf.CeilToInt(errors.Count * 0.9f) - 1] < 0.4f && late == 0,
                "the ring lies where the bottle breaks", $"median {errors[errors.Count / 2]:F3} m, 90% within {errors[Mathf.CeilToInt(errors.Count * 0.9f) - 1]:F3} m", E2EEvidence.VirtualAction);
            report.Check(crossed == 0, "the drawn path never goes through anything", $"{crossed} crossings");
        }

        /// <summary>The ring lies on an enemy's body, and the bottle breaks there and not behind it.</summary>
        private IEnumerator AimAtEnemy(BottleThrower thrower)
        {
            FindNpcPrefabs();
            npcs.Quiet = quietObservers = true; // this enemy comes and goes by command
            Vector3 stand = new(0f, 12f, 35f), landed = default;
            NpcBrain enemy = Place(listenerPrefab, stand + new Vector3(0f, 0f, -5f), 180f);
            enemy.enabled = false; // stands still, this is about the throw
            HoldBottles(1);
            Put(stand, 180f);
            input.HoldAim(true);
            for (int i = 0; i < 45; i++)
            {
                bot.Camera.SetLook(180f, 2f);
                yield return null;
            }
            ThrowPrediction prediction = thrower.AimView.Prediction;
            bool ring = prediction.HasImpact, broke = false;
            Vector3 point = prediction.ImpactPoint;
            void Impact(ThrownProjectile projectile, Vector3 at) { landed = at; broke = true; }
            void Thrown(ThrownProjectile projectile) => projectile.Impacted += Impact;
            thrower.OnThrown += Thrown;
            yield return input.Click(true);
            for (int i = 0; i < 200 && !broke; i++) yield return null;
            thrower.OnThrown -= Thrown;
            input.HoldAim(false);
            float beside = Vector3.ProjectOnPlane(point - enemy.transform.position, Vector3.up).magnitude;
            report.Check(ring && broke && beside < 0.6f && Vector3.Distance(point, landed) < 0.4f, "the ring and the bottle stop at an enemy",
                $"ring {beside:F2} m from the middle of the body, bottle broke {Vector3.Distance(point, landed):F2} m from the ring", E2EEvidence.VirtualAction);
            yield return ClearPlaced();
            npcs.Quiet = quietObservers = false;
        }

        /// <summary>Aiming with walls behind and beside the player, and a roof above.</summary>
        private IEnumerator AimCamera(BottleThrower thrower)
        {
            int inside = 0, cut = 0, looks = 0, fell = 0;
            string where = "";
            int walls = Physics.DefaultRaycastLayers & ~(1 << bot.Player.layer);
            HoldBottles(3);
            input.HoldAim(true);
            foreach (Vector3 stand in new[] { new Vector3(16f, 12f, 55f), new Vector3(-10.4f, 12f, 43f), new Vector3(-17.4f, 12f, 21f), new Vector3(-12f, 12f, 19f), new Vector3(8.1f, 12f, 46f) })
            {
                Put(stand);
                for (int turn = 0; turn < 12; turn++)
                    foreach (float pitch in new[] { -30f, 0f, 35f })
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            bot.Camera.SetLook(turn * 30f, pitch);
                            yield return null;
                        }
                        looks++;
                        if (Mathf.Abs(bot.Position.y - stand.y) > 0.3f) { fell++; where = $"{stand} is no floor"; }
                        Vector3 eye = bot.Camera.CameraTarget.position, lens = Camera.main.transform.position;
                        if (Physics.CheckSphere(lens, 0.05f, walls, QueryTriggerInteraction.Ignore)) { inside++; where = $"{stand} {turn * 30}/{pitch}"; }
                        if (Physics.Linecast(eye, lens, walls, QueryTriggerInteraction.Ignore)) { cut++; where = $"{stand} {turn * 30}/{pitch}"; }
                    }
            }
            input.HoldAim(false);
            yield return WaitFrames(12);
            report.Check(inside == 0 && cut == 0 && fell == 0, "the aiming camera stays out of walls and roofs", $"{looks} views, inside {inside}, behind a wall {cut} {where}", E2EEvidence.VirtualAction);
        }

        /// <summary>Everything that takes the bottle or the controls away also takes the preview away.</summary>
        private IEnumerator AimInterrupted(BottleThrower thrower, EquipmentSelector wheel)
        {
            BottleAimView view = thrower.AimView;
            var session = FindFirstObjectByType<GameSession>();
            int bottles = 3;
            Put(new Vector3(0f, 12f, 35f), 180f);
            IEnumerator Aim()
            {
                HoldBottles(bottles);
                input.HoldAim(true);
                yield return WaitFrames(50);
                if (!view.Visible) report.Fail("aim before an interruption", $"ready {bot.Camera.GameplayInputReady}, in hand {bot.Inventory.Equipped}");
            }

            yield return Aim();
            input.Hold(Key.Digit2);
            yield return WaitFrames(2);
            input.Hold();
            bool gone = !view.Visible && bot.Inventory.PistolEquipped;
            yield return WaitFrames(3);
            report.Check(gone && !view.Visible, "a weapon key ends the bottle aim", $"in hand {bot.Inventory.Equipped}", E2EEvidence.VirtualAction);

            yield return Aim();
            input.Hold(Key.Tab);
            yield return WaitFrames(3);
            report.Check(wheel.IsOpen && !view.Visible, "the open wheel hides the preview", "", E2EEvidence.VirtualAction);
            input.Hold();
            yield return WaitFrames(20);
            report.Check(!wheel.IsOpen && view.Visible && bot.Inventory.Bottles == bottles, "closed without a choice, the aim goes on", $"bottles {bot.Inventory.Bottles}", E2EEvidence.VirtualAction);

            yield return input.Tap(Key.Escape);
            yield return WaitFrames(2);
            bool hidden = session.State == GameState.Paused && !view.Visible;
            yield return input.Click(true);
            yield return WaitFrames(3);
            report.Check(hidden && !view.Visible && bot.Inventory.Bottles == bottles && !thrower.TryThrow(), "pause hides the preview and nothing can be thrown",
                $"{session.State}, bottles {bot.Inventory.Bottles}", E2EEvidence.VirtualKey);
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(20);
            report.Check(session.IsPlaying && view.Visible, "resume with RMB still held shows it again", session.State.ToString(), E2EEvidence.VirtualKey);
            thrower.enabled = false;
            yield return WaitFrames(2);
            report.Check(!view.Visible, "switched off with its owner, as on the rescue ladder", "", E2EEvidence.ApiProbe);
            thrower.enabled = true;
            yield return WaitFrames(2);
            input.HoldAim(false);
            yield return WaitFrames(15);
        }

        private IEnumerator AimAfterDeath(string entry)
        {
            var thrower = bot.Player.GetComponent<BottleThrower>();
            HoldBottles(2);
            input.HoldAim(true);
            yield return WaitFrames(50);
            bool shown = thrower.AimView.Visible;
            report.Intervention(E2EEvidence.ApiProbe, "lethal damage while aiming a bottle");
            bot.Health.ApplyDamage(bot.Health.Maximum * 2);
            yield return WaitFrames(3);
            report.Check(shown && !thrower.AimView.Visible && !thrower.TryThrow(), "death takes the preview away", $"before {shown}, after {thrower.AimView.Visible}");
            input.HoldAim(false);
            yield return WaitFrames(3);
            yield return RestartAndCheck(FindFirstObjectByType<GameSession>(), entry, "after death while aiming");
            if (aborted) yield break;
            BottleAimView[] views = FindObjectsByType<BottleAimView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            report.Check(views.Length == 1 && !views[0].Visible, "one fresh preview after the restart", $"{views.Length}");

            // Leaving for the main menu with the button still held.
            HoldBottles(2);
            input.HoldAim(true);
            yield return WaitFrames(50);
            shown = views[0].Visible;
            int during = 0, loads = sceneLoads;
            SceneFlow.ToMainMenu();
            for (int i = 0; i < 400 && sceneLoads == loads; i++)
            {
                yield return null;
                if (SceneFlow.IsTransitioning && views[0] && views[0].Visible) during++;
            }
            input.HoldAim(false);
            yield return WaitFrames(5);
            // The view of the frame in which the change begins was drawn before it began.
            report.Check(shown && during <= 1 && sceneLoads > loads && FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).All(l => !l.enabled || l.name is not ("Path" or "Impact ring")),
                "a chapter change takes the preview away", $"before {shown}, frames during the change {during}");
        }

        // ================================================================ scenario "hud"

        /// <summary>Every text the player can meet in the four chapters: no internal names, nothing cut off or overlapping.</summary>
        private IEnumerator HudScenario()
        {
            report.Info($"=== scenario hud: texts and layout of all chapters at {Screen.width}x{Screen.height}");
            foreach (string chapter in ChapterOrder)
            {
                ChapterCarryOver.Clear();
                yield return LoadScene(chapter);
                if (!bot.Bind()) { Abort("player present", chapter); yield break; }
                bot.CombatEnabled = bot.UseKits = false;
                npcs.RemoveEnemies("this scenario only reads texts");
                yield return WaitForTitle();
                var objectives = FindFirstObjectByType<ObjectiveSystem>();
                var hud = FindFirstObjectByType<SandboxHud>();
                var session = FindFirstObjectByType<SessionHud>();
                var sequence = (Config.ObjectiveSequence)Get(objectives, "sequence");
                var ids = new HashSet<string>();
                var bad = new List<string>();
                for (int i = 0; i < sequence.Count; i++)
                {
                    ids.Add(sequence[i].Id);
                    if (Internal(sequence[i].Description)) bad.Add(sequence[i].Description);
                }
                report.Check(bad.Count == 0 && session.ObjectiveText.Length > 0 && !Internal(session.ObjectiveText), "objectives in plain words",
                    $"{chapter}: {sequence.Count} steps, now \"{session.ObjectiveText}\"{string.Join(" / ", bad)}");

                // What the crosshair can say, in every state a prompt can have now and with the items in the bag.
                int prompts = 0;
                bad.Clear();
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (behaviour is not IInteractable thing) continue;
                        string prompt = thing.Prompt;
                        if (string.IsNullOrEmpty(prompt)) continue;
                        prompts++;
                        if (Internal(prompt) || ids.Contains(prompt)) bad.Add($"{behaviour.name}: {prompt}");
                    }
                    if (pass > 0) break;
                    foreach (string id in new[] { "fuse", "fh_panel_online", "aw_some_new_flag" })
                    {
                        int before = hud.NotificationsShown;
                        bool added = bot.Inventory.TryAddQuestItem(id);
                        yield return null;
                        if (added && (hud.NotificationsShown == before || Internal(hud.LastNotice))) bad.Add($"notice for {id}: {hud.LastNotice}");
                        if (added) report.Info($"{id} reads \"{hud.LastNotice}\", carried line \"{hud.ItemsDisplay}\"");
                    }
                }
                report.Check(bad.Count == 0 && prompts > 0, "prompts and notices in plain words", $"{chapter}: {prompts} prompts {string.Join(" / ", bad)}");
                report.Check(hud.ItemsDisplay == "ITEMS  FUSE" && bot.Inventory.HasQuestItem("fh_panel_online"), "progress is remembered but not listed as a carried item", hud.ItemsDisplay);

                // What a found axe or pistol says about its keys.
                if (bot.Inventory.TryAddAxe())
                {
                    yield return WaitFrames(2);
                    foreach (var line in ((RectTransform)Get(hud, "noticeRoot")).GetComponentsInChildren<UnityEngine.UI.Text>())
                        if (line.preferredWidth > line.rectTransform.rect.width + 1f) bad.Add($"two lines: {line.text}");
                }
                if (!bot.Inventory.HasAxe) bad.Add("no axe to test with");

                // Longest objective, a note under it, notices and the timer at the same time.
                objectives.SetNote("Emergency channel: 121.5 MHz");
                bot.Inventory.TryAddBottle();
                bot.Inventory.TryAddKit();
                yield return WaitSeconds(0.4f);
                RectTransform task = session.ObjectiveArea;
                var texts = task.GetComponentsInChildren<UnityEngine.UI.Text>();
                bool whole = texts.All(t => t.preferredHeight <= t.rectTransform.rect.height + 1f);
                var others = new[] { hud.Gear, (RectTransform)Get(hud, "noticeRoot"), (RectTransform)Get(session, "timerRoot"), hud.Vitals, (RectTransform)Get(hud, "promptRoot") };
                // The hint plate of the first chapter is absent in the others.
                if (Get(session, "hintPanel") is CanvasGroup hints && hints) others = others.Append((RectTransform)hints.transform).ToArray();
                bool clear = others.All(o => !ScreenRect(task).Overlaps(ScreenRect(o)));
                for (int a = 0; a < others.Length; a++)
                    for (int b = a + 1; b < others.Length; b++)
                        if (ScreenRect(others[a]).Overlaps(ScreenRect(others[b])))
                        {
                            clear = false;
                            report.Info($"{others[a].name} {ScreenRect(others[a])} touches {others[b].name} {ScreenRect(others[b])}");
                        }
                Transform notes = others[1];
                foreach (var line in notes.GetComponentsInChildren<UnityEngine.UI.Text>())
                    if (line.preferredWidth > line.rectTransform.rect.width + 1f) bad.Add($"two lines: {line.text}");
                report.Check(bad.Count == 0, "every notice fits its line", $"{chapter}: {notes.childCount} notices {string.Join(" / ", bad)}");
                report.Check(FitsScreen(task) && FitsScreen(hud.Gear) && FitsScreen(hud.Vitals) && whole && clear && session.ObjectiveText.Contains("121.5 MHz"), "objective, note, health, notices, prompt, hints, timer and equipment do not touch",
                    $"{chapter}: objective {ScreenRect(task)}, health {ScreenRect(hud.Vitals)}, equipment {ScreenRect(hud.Gear)}, notices {ScreenRect(others[1])}, whole {whole}");
                yield return Picture("hud-" + chapter);
                yield return input.Tap(Key.Escape);
                yield return WaitFrames(3);
                var paused = (UnityEngine.UI.Text)Get(session, "pauseObjective");
                Rect first = ScreenRect((RectTransform)session.ResumeButton.transform), last = ScreenRect((RectTransform)((Component)Get(session, "pauseMainMenu")).transform);
                report.Check(paused.isActiveAndEnabled && !Internal(paused.text) && paused.preferredHeight <= paused.rectTransform.rect.height + 1f &&
                    !ScreenRect(paused.rectTransform).Overlaps(first) && last.yMin > 0f, "the pause menu shows the whole objective above its buttons",
                    $"{paused.preferredHeight:F0} of {paused.rectTransform.rect.height:F0}, objective {ScreenRect(paused.rectTransform)}, first button {first}", E2EEvidence.VirtualKey);
                yield return Picture("pause-" + chapter);
                yield return input.Tap(Key.Escape);
                yield return WaitFrames(2);
            }
            bot.CombatEnabled = bot.UseKits = true;
        }

        /// <summary>An id shows by its underscore; no sentence for the player contains one.</summary>
        private static bool Internal(string text) => text.Contains("_") || text.Contains("{") || text.Contains("FH ") || text.Contains("ONLINE_");

        // ================================================================ the clue of the radio (part of scenario "terminal")

        /// <summary>The channel is read, never guessed: on the way there, at the panel, and after a wrong try.</summary>
        private IEnumerator RadioClue(SignalTerminal terminal, ObjectiveSystem objectives)
        {
            var hud = FindFirstObjectByType<SessionHud>();
            var result = new E2EResult();
            int same = 0;
            for (int i = 0; i < terminal.SignCount; i++)
                if (terminal.Sign(i) && terminal.Sign(i).isActiveAndEnabled && terminal.Sign(i).text.Contains(terminal.ChannelLabel)) same++;
            report.Check(terminal.Emergency == 1215 && terminal.ChannelLabel == "121.5 MHz" && terminal.SignCount >= 1 && same == terminal.SignCount,
                "every sign shows the channel of the radio itself", $"{same} of {terminal.SignCount} signs say {terminal.ChannelLabel}");
            report.Check(!terminal.ChannelKnown && objectives.Note.Length == 0 && !hud.ObjectiveText.Contains("121"), "nothing is known before the sign was seen", hud.ObjectiveText);

            // Straight to the desk with the eyes on the floor: the panel explains where to look, and it costs no time.
            report.Intervention(E2EEvidence.ApiProbe, "stand at the radio without having seen the sign");
            Vector3 desk = terminal.transform.position;
            Put(new Vector3(desk.x, 12f, desk.z + 1.2f), 180f);
            bot.Camera.SetLook(180f, 60f);
            yield return WaitFrames(4);
            bool unread = !terminal.ChannelKnown && terminal.TryInteract(bot.Inventory);
            yield return WaitSeconds(8f);
            report.Check(unread && terminal.IsOpen && terminal.PanelHint.Contains("yellow board") && !terminal.PanelHint.Contains("121") &&
                terminal.Attempt.Remaining == terminal.AttemptSeconds && terminal.AttemptSeconds >= 59f, "the panel says where the channel stands and waits while the player reads",
                $"{terminal.Attempt?.Remaining:F1} of {terminal.AttemptSeconds:F0} s, \"{terminal.PanelHint}\"", E2EEvidence.ApiProbe);
            yield return Picture("terminal-unread");
            yield return input.Tap(Key.Backspace);
            yield return WaitFrames(3);

            // The normal way: walk up from the roof. Seeing the sign on the way is enough.
            Put(new Vector3(-6f, 12f, 27f), 220f);
            yield return WaitFrames(5);
            float walked = Time.time, read = -1f;
            yield return bot.MoveTo(new Vector3(desk.x, 12f, desk.z + 1.6f), 0.9f, 20f, false, result, () =>
            {
                if (read < 0f && terminal.ChannelKnown) read = Vector3.Distance(bot.Position, desk);
                return false;
            });
            yield return WaitFrames(5);
            report.Check(terminal.ChannelKnown && read > 2.5f && hud.ObjectiveText.Contains(terminal.ChannelLabel), "walking up to the radio is enough to read its sign",
                $"read {read:F1} m before the radio, {Time.time - walked:F1} s walk, objective \"{hud.ObjectiveText.Replace("\n", " / ")}\"", E2EEvidence.InputBypass);
            yield return Picture("terminal-approach");

            yield return OpenTerminal(terminal, result);
            report.Check(terminal.IsOpen && terminal.PanelHint.Contains(terminal.ChannelLabel), "the open panel repeats what was read", terminal.PanelHint);
            yield return Picture("terminal-noted");
            yield return input.Tap(Key.Enter);
            float started = terminal.Attempt.Remaining;
            string low = terminal.PanelHint;
            yield return WaitSeconds(1f);
            bool runs = terminal.Attempt.Remaining < started - 0.8f;
            for (int i = 0; i < 40 && terminal.Attempt.Frequency < 1220; i++) yield return input.Tap(Key.RightArrow);
            bool cleared = !terminal.Attempt.WrongChannel;
            yield return input.Tap(Key.Enter);
            string high = terminal.PanelHint;
            report.Check(low.Contains("120.0 MHz") && low.Contains("higher") && high.Contains("122.0 MHz") && high.Contains("lower") && cleared && runs &&
                terminal.Attempt.Phase == SignalPhase.Frequency && !low.Contains("121.5") && !high.Contains("121.5"), "a wrong channel is answered with the direction, not with the solution",
                $"\"{low}\" / \"{high}\"", E2EEvidence.VirtualKey);
            yield return Picture("terminal-wrong");
            yield return input.Tap(Key.Backspace);
            yield return WaitFrames(2);
            report.Check(!terminal.IsOpen && objectives.CurrentIndex == 0 && terminal.ChannelKnown && objectives.Note.Contains(terminal.ChannelLabel),
                "leaving keeps the note", objectives.Note, E2EEvidence.VirtualKey);
        }
    }
}
#endif
