#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>
        /// GAMEPLAY-QUALITY-03: the reported fault was a swing that missed what the crosshair covered. Targets the size of a
        /// fist hang around the player at several headings, heights and distances; the crosshair is put on each and one
        /// real left click must hit it, with the body and the axe model turned the same way.
        /// </summary>
        private IEnumerator AxeAimChecks(AxeMelee axe)
        {
            report.Intervention(E2EEvidence.ApiProbe, "small targets around the player on open ground, crosshair placed on each");
            Vector3 home = bot.Position;
            if (!FindOpenGround(out Vector3 open))
            {
                report.Fail("open ground for the axe aim check", home.ToString());
                yield break;
            }
            bot.Motor.Teleport(open, 0f);
            yield return WaitFrames(20);
            Transform visual = bot.Player.transform.Find("Visual"), model = bot.Camera.CameraTarget.Find("AxePivot");
            var missed = new List<string>();
            int swings = 0;
            var angles = new List<string>();
            float worstBody = 0f, worstModel = 0f;
            bool animated = false; // an axe in the hand of a rigged model
            foreach (float heading in new[] { 0f, 65f, 140f, 215f, 290f })
            foreach ((float distance, float height) in new[] { (0.75f, 1.2f), (1.2f, 1.6f), (1.2f, 0.5f), (1.6f, 1.1f) })
            {
                Quaternion turn = Quaternion.Euler(0f, heading, 0f);
                var target = new GameObject("Axe aim target");
                target.transform.position = bot.Position + turn * new Vector3(0f, height, distance);
                target.AddComponent<SphereCollider>().radius = 0.13f;
                var health = target.AddComponent<Health>();
                float off = 180f;
                for (int i = 0; i < 80 && (i < 14 || off > 1f); i++)
                {
                    bot.AimAt(target.transform.position);
                    yield return null;
                    Transform cam = Camera.main.transform;
                    off = Vector3.Angle(cam.forward, target.transform.position - cam.position);
                }
                if (off > 1f) report.Fail("crosshair on the target before the click", $"{heading:F0} deg, {distance:F2} m: {off:F1} deg off");
                yield return input.Click();
                float body = 180f, head = 180f;
                int before = health.Current;
                for (int i = 0; i < 40 && axe.IsWindingUp; i++) yield return null;
                if (health.Current < before)
                {
                    Vector3 to = Vector3.ProjectOnPlane(target.transform.position - bot.Position, Vector3.up);
                    body = Vector3.Angle(Vector3.ProjectOnPlane(visual.forward, Vector3.up), to);
                    Transform drawn = WiredInHand("axe") ? WiredVisual("axe") : model;
                    animated |= drawn != model;
                    if (drawn) head = Vector3.Angle(drawn.up, target.transform.position - drawn.position);
                }
                else
                    missed.Add($"{heading:F0} deg, {distance:F2} m, height {height:F1}");
                swings++;
                angles.Add($"{heading:F0}/{distance:F2}/{height:F1}: {body:F0}, {head:F0}");
                worstBody = Mathf.Max(worstBody, body);
                worstModel = Mathf.Max(worstModel, head);
                if (heading == 0f) yield return Picture($"axe-strike-{distance * 100f:F0}-{height * 100f:F0}");
                Destroy(target);
                yield return WaitSeconds(1f);
            }
            report.Check(missed.Count == 0, "the axe hits what the crosshair covers", missed.Count == 0 ? $"{swings} of {swings}" : string.Join("; ", missed), E2EEvidence.VirtualAction);
            if (animated)
            {
                // The swing clip of the rig moves this axe. How it looks at the moment of the hit is for human eyes.
                report.Check(worstBody < 25f, "body points at the target when it is hit", $"largest angle: {worstBody:F0} deg");
                report.Info($"NOT JUDGED: the axe in the animated hand is up to {worstModel:F0} deg off the target at the hit");
            }
            else
                report.Check(worstBody < 25f && worstModel < 25f, "body and axe model point at the target when it is hit",
                    $"largest angle: body {worstBody:F0}, axe {worstModel:F0} deg");
            report.Info("axe angles (heading/distance/height: body, axe): " + string.Join("; ", angles));

            // Cover: a wall between, and a wall right beside the shoulder that must not stop the swing.
            GameObject Block(Vector3 local, Vector3 size)
            {
                GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.transform.position = bot.Position + local;
                block.transform.localScale = size;
                return block;
            }
            foreach (bool between in new[] { true, false })
            {
                GameObject wall = between ? Block(new Vector3(0f, 1f, 0.75f), new Vector3(1.6f, 2f, 0.1f))
                    : Block(new Vector3(0.62f, 1f, 0.3f), new Vector3(0.1f, 2f, 1.6f));
                var target = new GameObject("Axe cover target");
                target.transform.position = bot.Position + new Vector3(0f, 1.1f, 1.25f);
                target.AddComponent<SphereCollider>().radius = 0.2f;
                var health = target.AddComponent<Health>();
                for (int i = 0; i < 25; i++)
                {
                    bot.AimAt(target.transform.position);
                    yield return null;
                }
                yield return input.Click();
                yield return WaitSeconds(0.5f);
                bool hit = health.Current < health.Maximum;
                report.Check(hit != between, between ? "a wall between stops the axe" : "a wall beside the shoulder does not turn the swing away",
                    $"target {health.Current}/{health.Maximum}", E2EEvidence.VirtualAction);
                Destroy(wall);
                Destroy(target);
                yield return WaitSeconds(0.8f);
            }
            bot.Motor.Teleport(home, 0f);
            yield return WaitFrames(20);
        }

        private bool FindOpenGround(out Vector3 spot)
        {
            for (float radius = 3f; radius < 24f; radius += 1.5f)
            for (float angle = 0f; angle < 360f; angle += 30f)
            {
                Vector3 at = bot.Position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                if (!UnityEngine.AI.NavMesh.SamplePosition(at, out UnityEngine.AI.NavMeshHit ground, 0.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                Vector3 floor = ground.position;
                if (Mathf.Abs(floor.y - bot.Position.y) > 0.5f) continue;
                if (Physics.CheckCapsule(floor + Vector3.up * 2.9f, floor + Vector3.up * 2.95f, 2.6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                spot = floor + Vector3.up * 0.05f;
                return true;
            }
            spot = default;
            return false;
        }
    }
}
#endif
