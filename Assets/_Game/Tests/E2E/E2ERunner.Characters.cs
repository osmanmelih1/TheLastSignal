#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        private Camera sideCamera;

        /// <summary>
        /// The real Player and Runner models in the first chapter: they are drawn instead of the capsules, move without a
        /// T-pose, keep their feet near the ground they walk on, hold what the inventory says, and lie down when dead.
        /// </summary>
        private IEnumerator CharactersScenario()
        {
            report.Info($"=== scenario characters at {Screen.width}x{Screen.height}");
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitForTitle();
            npcs.Quiet = quietObservers = true; // one Runner comes and goes here by command
            RunnerBrain runner = FindObjectsByType<RunnerBrain>(FindObjectsSortMode.None).Where(r => !r.IsDead)
                .OrderBy(r => Vector3.Distance(r.transform.position, bot.Position)).FirstOrDefault();
            foreach (NpcBrain npc in FindObjectsByType<NpcBrain>(FindObjectsSortMode.None)) if (npc != runner) npc.gameObject.SetActive(false);
            if (runner) runner.gameObject.SetActive(false);
            report.Intervention(E2EEvidence.ApiProbe, "other enemies switched off, player on open ground");
            // a long straight piece of the boulevard, the same place the framing scenario measures
            Vector3 open = new(4f, 5f, -84f);
            if (Physics.Raycast(open + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 8f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore)) open = floor.point + Vector3.up * 0.05f;
            Put(open);
            bot.Camera.SetLook(0f, 4f);
            yield return WaitSeconds(0.8f);

            Transform visual = bot.Player.transform.Find("Visual");
            Animator body = visual.GetComponentInChildren<Animator>();
            CheckModel("player", visual, body);
            if (!body) yield break;
            Transform head = body.GetBoneTransform(HumanBodyBones.Head);
            bot.Inventory.RestoreState(20, 5, 1, 2, true, null, true, WeaponSlot.None);
            yield return WaitSeconds(0.5f);
            CheckArmsDown("player standing", body);
            yield return Picture("char-player-stand");
            yield return Side("char-player-stand-side", visual, 60f);

            foreach ((string name, bool sprint, bool crouch, Vector2 way) in new[] { ("walk", false, false, Vector2.up), ("sprint", true, false, Vector2.up), ("crouch", false, true, Vector2.up) })
            {
                Put(open);
                yield return WaitSeconds(0.3f);
                if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.4f); }
                bot.Motor.ScriptedMove = way; bot.Motor.ScriptedSprint = sprint;
                yield return WaitSeconds(0.5f);
                var slide = new List<float>(); float headHigh = 0f; int frames = 0;
                float speed = 0f;
                yield return Track(body, 0.9f, slide, () => { headHigh += head.position.y - bot.Position.y; frames++; speed = Mathf.Max(speed, bot.Motor.PlanarSpeed); });
                if (name != "crouch") CheckArmsDown("player " + name, body);
                yield return Picture($"char-player-{name}");
                yield return Side($"char-player-{name}-side", visual, 75f);
                bot.Motor.ScriptedMove = null; bot.Motor.ScriptedSprint = false;
                CheckSlide("player " + name, slide, speed);
                report.Check(crouch ? headHigh / frames < 1.45f : headHigh / frames > 1.4f, $"player {name}: head height fits the pose", $"{headHigh / frames:F2} m");
                if (crouch) { yield return Picture("char-player-crouch-idle"); yield return input.Tap(Key.C); yield return WaitSeconds(0.4f); }
            }

            // what is in the hand
            Put(open); bot.Camera.SetLook(0f, 4f);
            foreach (WeaponSlot slot in new[] { WeaponSlot.Pistol, WeaponSlot.Axe, WeaponSlot.Medkit, WeaponSlot.Bottle })
            {
                bot.Inventory.TryEquip(slot);
                yield return WaitSeconds(0.6f);
                string mount = slot.ToString().ToLowerInvariant(); Transform held = WiredVisual(mount);
                Transform hand = body.GetBoneTransform(HumanBodyBones.RightHand);
                float gap = held ? Vector3.Distance(held.position, hand.position) : 9f;
                report.Check(WiredInHand(mount) && gap < 0.2f, $"{mount} is in the right hand of the model", $"{gap:F2} m from the wrist");
                yield return Picture($"char-hold-{mount}");
                yield return Side($"char-hold-{mount}-side", visual, 60f);
            }

            bot.Inventory.TryEquip(WeaponSlot.Pistol);
            yield return WaitSeconds(0.4f);
            input.HoldAim(true);
            foreach (float pitch in new[] { -25f, 0f, 25f })
            {
                bot.Camera.SetLook(0f, pitch);
                yield return WaitSeconds(0.7f);
                Transform pistol = WiredVisual("pistol");
                float off = Vector3.Angle(pistol.forward, bot.Camera.CameraTarget.forward);
                report.Check(bot.Camera.AimWeight > 0.99f && off < 4f, $"the pistol points where the view points, pitch {pitch:F0}", $"{off:F1} deg off");
                Vector3 back = head.position - body.GetBoneTransform(HumanBodyBones.Hips).position;
                report.Check(Vector3.Angle(back, Vector3.up) < 35f, $"the back does not fold, pitch {pitch:F0}", $"{Vector3.Angle(back, Vector3.up):F0} deg from upright");
                yield return Picture($"char-aim-{pitch:F0}");
            }
            bot.Camera.SetLook(0f, 2f);
            yield return WaitSeconds(0.4f);
            yield return Side("char-aim-side", visual, 60f);
            int rounds = bot.Inventory.Loaded;
            bot.Weapon.TryFire();
            yield return WaitFrames(2);
            yield return Picture("char-fire");
            report.Check(bot.Inventory.Loaded == rounds - 1, "the shot leaves the magazine", $"{rounds} -> {bot.Inventory.Loaded}");
            input.HoldAim(false);
            yield return WaitSeconds(0.6f);

            bot.Inventory.TryEquip(WeaponSlot.Axe);
            yield return WaitSeconds(0.5f);
            var axe = bot.Player.GetComponent<AxeMelee>();
            axe.TryAttack();
            yield return WaitSeconds(0.2f);
            yield return Picture("char-swing-up");
            for (int i = 0; i < 40 && axe.IsWindingUp; i++) yield return null;
            yield return Picture("char-swing-hit");
            yield return WaitSeconds(0.8f);

            if (runner)
            {
                report.Intervention(E2EEvidence.ApiProbe, "one Runner placed 11 m in front of the player");
                bot.Inventory.TryEquip(WeaponSlot.Pistol);
                Vector3 at = open;
                foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, 180f })
                {
                    Vector3 way = Quaternion.Euler(0f, turn, 0f) * Vector3.forward;
                    if (!NavMesh.SamplePosition(open + way * 11f, out NavMeshHit spot, 1f, NavMesh.AllAreas) || NavMesh.Raycast(open, spot.position, out _, NavMesh.AllAreas) ||
                        Physics.Linecast(open + Vector3.up * 1.5f, spot.position + Vector3.up * 1.5f, ~((1 << 2) | (1 << 6) | (1 << 7)), QueryTriggerInteraction.Ignore)) continue;
                    at = spot.position; bot.Camera.SetLook(turn, 4f); break;
                }
                report.Check(at != open, "room for a chase", $"{at}");
                runner.gameObject.SetActive(true);
                yield return null;
                var agent = runner.GetComponent<NavMeshAgent>();
                agent.Warp(at); runner.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(bot.Position - at, Vector3.up));
                Animator beast = runner.Visual.GetComponentInChildren<Animator>();
                CheckModel("runner", runner.Visual, beast);
                yield return WaitFrames(4);
                yield return Picture("char-runner-seen");
                var slide = new List<float>(); int blows = 0;
                runner.AttackStarted += () => blows++;
                float fastest = 0f;
                for (int i = 0; i < 400 && Vector3.Distance(runner.transform.position, bot.Position) > 5f; i++) { fastest = Mathf.Max(fastest, agent.velocity.magnitude); yield return null; }
                yield return Track(beast, 0.35f, slide, null);
                CheckArmsDown("runner chasing", beast);
                yield return Picture("char-runner-chase");
                CheckSlide("runner chase", slide, agent.velocity.magnitude);
                int before = bot.Health.Current;
                for (int i = 0; i < 300 && blows == 0; i++) yield return null;
                yield return WaitSeconds(0.24f);
                yield return Picture("char-runner-attack-up");
                yield return Side("char-runner-attack-side", runner.Visual, 80f);
                yield return Picture("char-runner-attack-hit");
                yield return WaitSeconds(0.3f);
                bool struck = beast.GetCurrentAnimatorStateInfo(0).IsName("Attack") || blows > 0;
                report.Check(blows > 0 && struck && bot.Health.Current < before, "the Runner strikes and its model shows it", $"attacks {blows}, health {before} -> {bot.Health.Current}, fastest {fastest:F1} m/s");
                bot.Health.Heal(bot.Health.Maximum);
                runner.GetComponent<Health>().ApplyDamage(5);
                yield return WaitFrames(5);
                yield return Picture("char-runner-hurt");
                runner.GetComponent<Health>().ApplyDamage(9999);
                yield return WaitSeconds(0.45f);
                yield return Picture("char-runner-dying");
                yield return WaitSeconds(1.4f);
                npcs.CheckBodyLiesDown(runner);
                yield return Picture("char-runner-dead");
                yield return Side("char-runner-dead-side", runner.Visual, 80f);
            }
            else report.Fail("a Runner in the chapter", "none");

            bot.Health.ApplyDamage(9999);
            for (float end = Time.unscaledTime + 1.8f; Time.unscaledTime < end;) yield return null; // the game time stands still now
            float high = head.position.y - bot.Position.y;
            report.Check(bot.Health.IsDead && high < 0.6f && !body.applyRootMotion, "the dead player lies on the ground", $"head at {high:F2} m");
            yield return Side("char-player-dead-side", visual, 80f);
            yield return Picture("char-player-dead");
            if (sideCamera) Destroy(sideCamera.gameObject);
            npcs.Quiet = quietObservers = false;
        }

        private void CheckModel(string who, Transform visual, Animator model)
        {
            var drawn = visual.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            var blocks = visual.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.TryGetComponent(out MeshFilter f) && f.sharedMesh && f.sharedMesh.name is "Capsule" or "Cube").Select(r => r.name).ToArray();
            report.Check(model && model.isHuman && model.runtimeAnimatorController && !model.applyRootMotion && drawn.Length > 0 && blocks.Length == 0,
                $"{who}: the real model is drawn and the placeholder is not", $"skinned parts {drawn.Length}, placeholder parts {string.Join(",", blocks)}, controller {(model ? model.runtimeAnimatorController?.name : "none")}");
            int empty = model && model.runtimeAnimatorController ? model.runtimeAnimatorController.animationClips.Count(c => !c || c.empty) : -1;
            report.Check(empty == 0, $"{who}: no missing or empty clip", $"{empty}");
        }

        // A T-pose has both hands at shoulder height, far from the body.
        private void CheckArmsDown(string what, Animator model)
        {
            Vector3 l = model.GetBoneTransform(HumanBodyBones.LeftHand).position, r = model.GetBoneTransform(HumanBodyBones.RightHand).position;
            float span = Vector3.ProjectOnPlane(l - r, Vector3.up).magnitude;
            report.Check(span < 1.25f, $"{what}: no T-pose", $"hands {span:F2} m apart");
        }

        // Speed of the lower foot over the ground. A planted foot stands still, whatever the body does.
        private IEnumerator Track(Animator model, float seconds, List<float> slide, System.Action each)
        {
            Transform l = model.GetBoneTransform(HumanBodyBones.LeftFoot), r = model.GetBoneTransform(HumanBodyBones.RightFoot);
            Vector3 lastL = l.position, lastR = r.position;
            var steps = new List<(float height, float speed)>();
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                yield return new WaitForEndOfFrame();
                bool left = l.position.y < r.position.y;
                Vector3 step = left ? l.position - lastL : r.position - lastR; step.y = 0f;
                if (Time.deltaTime > 0f) steps.Add(((left ? l : r).position.y - model.transform.position.y, step.magnitude / Time.deltaTime));
                lastL = l.position; lastR = r.position;
                each?.Invoke();
            }
            // While running both feet are in the air at times. Only the moments with a foot on the ground count.
            float ground = steps.Count > 0 ? steps.Min(s => s.height) + 0.04f : 0f;
            slide.AddRange(steps.Where(s => s.height <= ground).Select(s => s.speed));
        }

        private void CheckSlide(string what, List<float> slide, float speed)
        {
            slide.Sort();
            float middle = slide.Count > 0 ? slide[slide.Count / 2] : 99f;
            report.Check(speed > 0.5f && middle < speed * 0.6f, $"{what}: the standing foot does not glide along", $"foot {middle:F1} m/s at a body speed of {speed:F1} m/s");
        }

        // The same moment from beside the character, which the follow camera cannot show.
        private IEnumerator Side(string name, Transform subject, float turn)
        {
            if (!sideCamera)
            {
                sideCamera = new GameObject("Test side camera").AddComponent<Camera>();
                sideCamera.CopyFrom(Camera.main); sideCamera.depth = 90f; sideCamera.fieldOfView = 34f; sideCamera.tag = "Untagged";
                sideCamera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            }
            Vector3 middle = subject.position; middle.y = (subject == bot.Player.transform.Find("Visual") ? bot.Position.y : subject.position.y) + 0.95f;
            Vector3 way = Quaternion.Euler(0f, subject.eulerAngles.y + turn, 0f) * Vector3.forward;
            sideCamera.transform.position = middle + way * 4.6f + Vector3.up * 0.35f;
            sideCamera.transform.LookAt(middle);
            sideCamera.enabled = true;
            yield return Picture(name);
            sideCamera.enabled = false;
        }
    }
}
#endif
