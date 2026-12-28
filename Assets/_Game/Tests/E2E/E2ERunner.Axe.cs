#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Reflection;
using TheLastSignal.Audio;
using TheLastSignal.Combat;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        // Separate from "all": temporary pickups and isolated physics targets exercise rules, not a level route.
        private IEnumerator AxeChecks()
        {
            ChapterCarryOver.Clear();
            yield return LoadScene("LastSignal");
            if (!bot.Bind() || !bot.Player.TryGetComponent(out AxeMelee axe))
            {
                Abort("axe setup", "missing chapter player or AxeMelee");
                yield break;
            }
            yield return WaitForTitle();
            var inventory = bot.Inventory;
            var hud = FindFirstObjectByType<SandboxHud>();
            var session = FindFirstObjectByType<GameSession>();
            if (!hud || !session || !Sound)
            {
                Abort("axe setup", "chapter HUD, session or audio missing");
                yield break;
            }
            yield return WaitReal(() => Sound.SfxReady, AudioTimeout);
            void CountShot() => bot.Shots++;
            bot.Weapon.OnFired += CountShot;
            if (!bot.Player.TryGetComponent(out WeaponSocketRig rig)) rig = bot.Player.AddComponent<WeaponSocketRig>();
            if (!bot.Player.TryGetComponent(out PlayerAnimationDriver driver))
                driver = bot.Player.AddComponent<PlayerAnimationDriver>();

            bool Preserved() => inventory.Loaded == 7 && inventory.Reserve == 4 && inventory.Ammo == 11;
            report.Check(inventory.PistolEquipped && !inventory.HasAxe && !inventory.TryEquip(WeaponSlot.Axe) &&
                !axe.TryAttack(), "pistol start rejects unowned axe", "", E2EEvidence.ApiProbe);
            yield return input.Click();
            yield return input.Reload();
            report.Check(bot.Shots == 1 && bot.Weapon.IsReloading && Preserved(), "partial magazine before axe pickup",
                "", E2EEvidence.VirtualAction);

            report.Intervention(E2EEvidence.ApiProbe, "temporary Pickup.TryInteract during reload");
            GrantTestAxe(inventory);
            yield return WaitFrames(2);
            report.Check(!bot.Weapon.IsReloading && !bot.Weapon.TryFire() && !bot.Weapon.TryReload() &&
                Preserved() && rig.AxeOwned && rig.PistolOwned && rig.Equipped == WeaponSlot.Axe &&
                driver.Armed == WeaponSlot.Axe && hud.AmmoDisplay == "--",
                "axe cancels reload, keeps both weapons and hides magazine", "", E2EEvidence.ApiProbe);

            // Keys since GAMEPLAY-QUALITY-03: 1 axe, 2 pistol, the same key again empty hands. They used to cycle.
            yield return input.Tap(Key.Digit1);
            yield return input.Click();
            report.Check(inventory.Equipped == WeaponSlot.None && rig.Equipped == WeaponSlot.None &&
                !axe.IsWindingUp && bot.Shots == 1 && Preserved(), "1 again puts the axe away, click inert",
                "", E2EEvidence.VirtualAction);
            yield return input.Tap(Key.Digit1);
            yield return input.Click();
            report.Check(axe.IsWindingUp && bot.Shots == 1 && Preserved(), "1 takes the axe, LMB only swings",
                "", E2EEvidence.VirtualAction);
            yield return input.Tap(Key.Digit2);
            yield return WaitSeconds(1.7f);
            report.Check(!axe.IsWindingUp && inventory.PistolEquipped && Preserved() &&
                hud.AmmoDisplay == "7" && hud.ReserveDisplay == "/ 4",
                "2 goes straight to the pistol, cancels the swing, no delayed reload", "", E2EEvidence.VirtualAction);

            // Use the open side of the stairhouse for an actual mouse-to-HUD hit.
            bot.Camera.SetLook(0, 0);
            yield return input.Tap(Key.Digit1);
            var target = new GameObject("Axe feedback target");
            try
            {
                target.transform.position = bot.Position + Vector3.forward * 1.1f + Vector3.up;
                target.AddComponent<CapsuleCollider>().radius = 0.2f;
                var health = target.AddComponent<Health>();
                int markers = hud.HitmarkersShown;
                int swings = Sound.Played(SoundCue.AxeSwing);
                int confirms = Sound.Played(SoundCue.Hitmarker);
                yield return input.Click();
                yield return WaitSeconds(0.4f);
                report.Check(health.Current == 60 && hud.HitmarkersShown == markers + 1 &&
                    Sound.Played(SoundCue.AxeSwing) == swings + 1 && Sound.Played(SoundCue.Hitmarker) == confirms + 1 &&
                    bot.Shots == 1 && Preserved(), "LMB damage, HUD and sound without shot or ammo loss",
                    $"hp={health.Current}, markers={hud.HitmarkersShown - markers}", E2EEvidence.VirtualAction);
            }
            finally
            {
                Destroy(target);
                bot.Weapon.OnFired -= CountShot;
            }
            yield return AxeAimChecks(axe);
            yield return AxePhysicsChecks(session);
            if (aborted) yield break;

            yield return input.Click();
            var saved = PlayerSnapshot.Capture(bot.Health, inventory);
            report.Check(axe.IsWindingUp && saved.HasWeapon && saved.HasAxe && saved.Equipped == WeaponSlot.Axe &&
                saved.Loaded == 7 && saved.Ammo == 11, "capture during windup", "", E2EEvidence.ApiProbe);
            ChapterCarryOver.Store("LastSignal", saved);
            bot.Health.ApplyDamage(bot.Health.Maximum);
            report.Check(session.IsOver && !axe.IsWindingUp && !axe.TryAttack(), "death cancels chapter swing",
                "", E2EEvidence.ApiProbe);
            yield return RestartAndCheck(session, E2EPlayerBot.Describe(saved), "axe snapshot");
            if (aborted) yield break;
            inventory = bot.Inventory;
            report.Check(inventory.HasAxe && inventory.HasWeapon && inventory.Equipped == WeaponSlot.Axe &&
                Preserved() && bot.Player.TryGetComponent(out AxeMelee restored) && !restored.IsWindingUp,
                "restart restores ownership, slot and magazine without pending swing");
            ChapterCarryOver.Clear();
        }

        /// <summary>
        /// The optional first fight: axe only, against the Runner that guards the yard hut. Real mouse clicks and
        /// movement; the NPC, damage and timing are untouched. Three rounds show the cost of the fight.
        /// </summary>
        private IEnumerator AxeDuel()
        {
            report.Info("=== scenario axe duel: axe against the yard Runner, no pistol");
            for (int round = 1; round <= 3; round++)
            {
                ChapterCarryOver.Clear();
                yield return LoadScene("ForgottenCity");
                AI.NpcBrain runner = null;
                foreach (var npc in FindObjectsByType<AI.NpcBrain>(FindObjectsSortMode.None))
                    if (npc.name == "Runner_YardHut") runner = npc;
                if (!bot.Bind() || !runner || !bot.Player.TryGetComponent(out AxeMelee axe))
                {
                    Abort("axe duel setup", "player, axe or yard Runner missing");
                    yield break;
                }
                yield return WaitForTitle();
                bot.CombatEnabled = false;
                bot.UseKits = false;
                report.Intervention(E2EEvidence.ApiProbe, "stand in the yard side gate with the axe");
                bot.Inventory.TryAddAxe();
                bot.Motor.Teleport(GameObject.Find("Gameplay").transform.position + new Vector3(-1f, 0.1f, -47.5f), 60f);
                int swings = 0;
                void Count() => swings++;
                axe.SwingStarted += Count;
                float start = Time.time;
                yield return MeleeFight(runner);
                axe.SwingStarted -= Count;
                report.Check(runner.IsDead && bot.Alive && !bot.Inventory.HasWeapon && bot.Inventory.Ammo == 0,
                    "axe wins the optional fight", $"round {round}: {Time.time - start:F1}s, swings={swings}, hp={bot.Health.Current}/{bot.Health.Maximum}",
                    E2EEvidence.VirtualAction);
            }
            bot.UseKits = true;
        }

        /// <summary>Walks up to an enemy and swings with real left clicks until it or the player is dead.</summary>
        private IEnumerator MeleeFight(AI.NpcBrain npc)
        {
            var axe = bot.Player.GetComponent<AxeMelee>();
            Collider body = npc.GetComponent<Collider>();
            float start = Time.time;
            while (npc && !npc.IsDead && bot.Alive && Time.time - start < 60f)
            {
                Vector3 offset = npc.transform.position - bot.Position;
                offset.y = 0f;
                bot.AimAt(body.bounds.center);
                bot.Motor.ScriptedMove = offset.magnitude > 1.4f ? Vector2.up : Vector2.zero;
                if (offset.magnitude < 1.7f && !axe.IsWindingUp)
                    yield return input.Click();
                yield return null;
            }
            bot.Stop();
            if (!npc || !npc.IsDead) yield break;
            bot.MeleeKills++;
            report.Info($"axe kill {bot.MeleeKills}: {npc.name} in {Time.time - start:F1}s, hp={bot.Health.Current}/{bot.Health.Maximum}");
        }

        /// <summary>
        /// The first fight of the game: the Runner on the road between the axe and the roadblock. The player walks
        /// up to it on foot, with the axe only.
        /// </summary>
        private IEnumerator RoadFight(E2EResult result)
        {
            AI.NpcBrain runner = null;
            foreach (var npc in FindObjectsByType<AI.NpcBrain>(FindObjectsSortMode.None))
                if (npc.name == "Runner_Road") runner = npc;
            int kills = bot.MeleeKills;
            if (runner && !runner.IsDead)
                yield return bot.MoveTo(runner.transform.position, 6f, 60f, false, result, () => runner.IsDead);
            if (runner && !runner.IsDead && bot.Alive)
                yield return MeleeFight(runner);
            result.Ok = runner && runner.IsDead && bot.Alive;
            result.Reason = result.Ok ? "" : runner ? $"Runner_Road {runner.State}, player hp={bot.Health.Current}" : "no Runner_Road";
            report.Check(result.Ok && bot.MeleeKills == kills + 1 && !bot.Inventory.HasWeapon && bot.Teleports == 0,
                "first fight is won with the axe before the pistol", $"hp={bot.Health.Current}/{bot.Health.Maximum} {result.Reason}",
                E2EEvidence.VirtualAction);
            yield return WaitSeconds(0.8f);
            if (runner) npcs.CheckBodyLiesDown(runner);
        }

        private void GrantTestAxe(Inventory inventory)
        {
            var config = ScriptableObject.CreateInstance<PickupConfig>();
            var item = new GameObject("Test axe pickup");
            try
            {
                item.AddComponent<BoxCollider>().isTrigger = true;
                var pickup = item.AddComponent<Pickup>();
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(PickupConfig).GetField("kind", fields).SetValue(config, PickupConfig.Kind.Axe);
                typeof(Pickup).GetField("config", fields).SetValue(pickup, config);
                report.Check(!config.IsOwnedBy(inventory) && pickup.TryInteract(inventory) &&
                    !item.activeSelf && config.IsOwnedBy(inventory) && !pickup.TryInteract(inventory) &&
                    !config.TryGrant(inventory), "one-shot pickup, duplicate grant rejected", "", E2EEvidence.ApiProbe);
            }
            finally
            {
                Destroy(item);
                Destroy(config);
            }
        }

        private IEnumerator AxePhysicsChecks(GameSession session)
        {
            report.Intervention(E2EEvidence.ApiProbe, "model-free attacker and solid collider targets above the level");
            var root = new GameObject("Axe physics fixture");
            root.transform.position = Vector3.up * 500f;
            GameObject Place(string label, float x, float z)
            {
                var part = new GameObject(label);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = new Vector3(x, 1f, z);
                part.AddComponent<BoxCollider>().size = Vector3.one * 0.24f;
                return part;
            }

            try
            {
                var actor = Place("Attacker", 0, 0);
                actor.transform.localPosition = Vector3.zero;
                actor.GetComponent<BoxCollider>().center = Vector3.up;
                var player = actor.AddComponent<Health>();
                var bag = actor.AddComponent<Inventory>();
                bag.RestoreState(9, 0, 0, 0, true, null, true, WeaponSlot.None);
                var unarmed = PlayerSnapshot.Capture(player, bag);
                bag.TryEquip(WeaponSlot.Pistol);
                unarmed.ApplyTo(player, bag);
                report.Check(bag.Equipped == WeaponSlot.None && bag.HasWeapon && bag.HasAxe &&
                    bag.TryEquip(WeaponSlot.Pistol) && bag.Loaded == 0 && bag.Reserve == 9,
                    "snapshot preserves empty hands and empty magazine", "", E2EEvidence.ApiProbe);
                bag.RestoreState(0, 0, 0, 0, false, null);
                var axe = actor.AddComponent<AxeMelee>();
                report.Check(!actor.GetComponentInChildren<Animator>() && !axe.TryAttack() && bag.TryAddAxe() &&
                    !bag.HasItem(Inventory.WeaponItemId) && !bag.HasWeapon && bag.Ammo == 0 &&
                    !bag.ToggleWeapon(WeaponSlot.Pistol) && !bag.QuickSwitch() && bag.Equipped == WeaponSlot.Axe &&
                    bag.ToggleWeapon(WeaponSlot.Axe) && bag.Equipped == WeaponSlot.None && bag.QuickSwitch() &&
                    bag.Equipped == WeaponSlot.Axe, "unarmed, axe only, missing pistol cannot be chosen, without Animator",
                    "", E2EEvidence.ApiProbe);

                var front = Place("Two hitboxes", 0, 1.45f).AddComponent<Health>();
                Place("Child hitbox", -0.16f, 1.4f).transform.SetParent(front.transform, true);
                var side = Place("Behind door", 0.8f, 1.35f).AddComponent<Health>();
                var far = Place("Too far", -0.9f, 2.5f).AddComponent<Health>();
                var outside = Place("Outside arc", -1.2f, 0.25f).AddComponent<Health>();
                int impacts = 0, alerts = 0;
                axe.Impact += (_, _) => impacts++;
                front.HitFrom += _ => alerts++;
                Physics.SyncTransforms();
                report.Check(axe.TryAttack() && !axe.TryAttack(), "single windup", "", E2EEvidence.ApiProbe);
                yield return WaitSeconds(0.2f);
                report.Check(front.Current == 100 && axe.IsWindingUp, "no early damage");
                var door = Place("Closing door", 0.42f, 0.68f);
                door.GetComponent<BoxCollider>().size = new Vector3(0.44f, 2f, 0.1f);
                Physics.SyncTransforms();
                session.Pause();
                yield return WaitSeconds(0.4f);
                report.Check(axe.IsWindingUp && impacts == 0, "pause freezes windup");
                session.Resume();
                yield return WaitSeconds(0.16f);
                report.Check(front.Current == 60 && impacts == 1 && alerts == 1 && side.Current == 100 &&
                    far.Current == 100 && outside.Current == 100, "40 once, HitFrom, closed door, reach and arc",
                    $"front={front.Current}, side={side.Current}, impacts={impacts}");
                yield return WaitSeconds(0.48f);
                report.Check(!axe.TryAttack(), "cooldown still active at 0.84 s", "", E2EEvidence.ApiProbe);
                door.SetActive(false);
                yield return WaitSeconds(0.1f);
                report.Check(axe.TryAttack(), "ready after 0.9 s", "", E2EEvidence.ApiProbe);
                yield return WaitSeconds(0.36f);
                report.Check(front.Current == 20 && side.Current == 60 && impacts == 3,
                    "open door exposes second target");
                front.ApplyDamage(front.Maximum);
                yield return WaitSeconds(0.6f);
                report.Check(axe.TryAttack() && bag.TryEquip(WeaponSlot.None) && !axe.IsWindingUp &&
                    bag.TryEquip(WeaponSlot.Axe) && !axe.TryAttack(), "switch away and back preserves cooldown",
                    "", E2EEvidence.ApiProbe);
                yield return WaitSeconds(0.96f);
                report.Check(side.Current == 60 && axe.TryAttack(), "cancelled swing never lands", "", E2EEvidence.ApiProbe);
                yield return WaitSeconds(0.36f);
                report.Check(front.IsDead && side.Current == 20 && impacts == 4, "dead collider gets no further impact");
                yield return WaitSeconds(0.6f);
                report.Check(axe.TryAttack() && player.ApplyDamage(player.Maximum) && !axe.IsWindingUp,
                    "death interrupts before contact", "", E2EEvidence.ApiProbe);
                yield return WaitSeconds(0.4f);
                report.Check(side.Current == 20 && impacts == 4 && !axe.TryAttack(), "no posthumous damage",
                    "", E2EEvidence.ApiProbe);
            }
            finally
            {
                Destroy(root);
            }
        }
    }
}
#endif
