#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TheLastSignal.Game;
using TheLastSignal.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace TheLastSignal.Tests.E2E
{
    public sealed partial class E2ERunner
    {
        /// <summary>The framing until 26 December, the two earlier candidates, the three last ones while they exist, and what the game ships with.</summary>
        private static string[] CameraChoices => cameraChoices ??= new[] { "Reference", "A", "B" }.Concat(LastCandidates.Append(ShippedFraming).Where(c => PlayerCamera.LoadProfile(c))).ToArray();
        private static readonly string[] LastCandidates = { "C300", "C290", "C280" };
        private const string ShippedFraming = "Exploration";
        private static string[] cameraChoices;
        private CameraProfile shippedProfile;

        private CameraProfile Choice(string choice)
        {
            if (choice == CameraChoices[0]) return null;
            CameraProfile profile = PlayerCamera.LoadProfile(choice);
            if (!profile) report.Fail("camera profile", choice);
            return profile;
        }

        // ================================================================ scenario "camera-profiles"

        /// <summary>
        /// The approved camera and the alternatives at the same places, in the same pose and light: pictures, how much of
        /// the picture the player takes, and how quietly the camera moves through turns, a corridor and the stairs.
        /// </summary>
        private IEnumerator CameraProfilesScenario()
        {
            report.Info($"=== scenario camera-profiles at {Screen.width}x{Screen.height}");
            yield return CameraChapter("ForgottenCity");
            if (aborted) yield break;
            yield return CameraPlace("forest-road", OnGround(new Vector3(-80f, 8f, -258f)), 50f, false, false);
            Vector3 street = OnGround(new Vector3(4f, 5f, -84f));
            yield return CameraPlace("boulevard", street, 0f, true, false);
            yield return CameraPlace("crouched-aim", street, 0f, true, true);
            foreach (string choice in CameraChoices) yield return StreetMoves(choice, street);
            ArmSurvey("ForgottenCity");

            yield return CameraChapter("SilentHospital");
            if (aborted) yield break;
            GameObject low = GameObject.Find("Marker_Wander_Listener_01_Corridor"), high = GameObject.Find("Marker_Wander_Listener_03_Office");
            if (!low || !high) { report.Fail("hospital places", "no markers"); yield break; }
            Vector3 down = OnGround(low.transform.position), up = OnGround(high.transform.position);
            yield return CameraPlace("hospital-corridor", down, 0f, true, false);
            if (StairPlace(down, up, out Vector3 step, out float climb)) yield return CameraPlace("stairs", step, climb, false, false);
            else report.Fail("place on the stairs", "no path");
            foreach (string choice in CameraChoices) yield return StairMoves(choice, down, up);
            ArmSurvey("SilentHospital");

            yield return CameraChapter("LastSignal");
            if (aborted) yield break;
            yield return CameraPlace("rooftop", OnGround(OpenRoof), 180f, true, false);
            bot.CombatEnabled = bot.UseKits = true;
        }

        private IEnumerator CameraChapter(string chapter)
        {
            ChapterCarryOver.Clear();
            yield return LoadScene(chapter);
            if (!bot.Bind()) { Abort("player present", chapter); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            npcs.RemoveEnemies("this scenario compares pictures");
            yield return WaitForTitle();
            shippedProfile = bot.Camera.Profile;
            report.Info($"{chapter} is played with {(shippedProfile ? $"{shippedProfile.name}: {shippedProfile.Distance:F2} m, {shippedProfile.FieldOfView:F0} deg, shoulder {shippedProfile.Shoulder:F2} m, height {shippedProfile.Height:F2} m" : "the values of the component")}");
            bot.Inventory.RestoreState(20, 5, 1, 1, true, null, true, WeaponSlot.None);
            bot.Inventory.TryEquip(WeaponSlot.Pistol);
        }

        private Vector3 OnGround(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out RaycastHit floor, 12f, bot.Motor.GroundMask, QueryTriggerInteraction.Ignore) ? floor.point : at;

        private static bool StairPlace(Vector3 from, Vector3 to, out Vector3 place, out float yaw)
        {
            place = from; yaw = 0f;
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 2f, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out NavMeshHit b, 2f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path)) return false;
            for (int i = 1; i < path.corners.Length; i++)
            {
                Vector3 leg = path.corners[i] - path.corners[i - 1];
                if (leg.y < 0.8f) continue;
                place = path.corners[i - 1] + leg * 0.45f + Vector3.up * 0.05f;
                yaw = Mathf.Atan2(leg.x, leg.z) * Mathf.Rad2Deg;
                return true;
            }
            return false;
        }

        private IEnumerator CameraPlace(string place, Vector3 at, float yaw, bool aim, bool crouch)
        {
            var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
            Put(at + Vector3.up * 0.03f, yaw);
            if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.3f); }
            foreach (string choice in CameraChoices)
            {
                bot.Camera.UseProfile(Choice(choice));
                bot.Camera.SetLook(yaw, 4f);
                yield return WaitSeconds(1.2f);
                Frame(choice, place, crouch ? "crouch" : "explore", follow);
                yield return Picture($"cam-{place}-{choice}");
                if (!aim) continue;
                input.HoldAim(true);
                yield return WaitSeconds(0.7f);
                Frame(choice, place, "aim", follow);
                yield return Picture($"cam-{place}-aim-{choice}");
                Vector3 seen = Camera.main.WorldToViewportPoint(bot.Position + Vector3.up * 1.5f);
                report.Info(string.Format(CultureInfo.InvariantCulture, "AIMVIEW\t{0}\t{1}\tshoulder {2:F3} {3:F3}\tarm {4:F2}\tFOV {5:F2}\tbody at {6:F4} {7:F4}", choice, place, follow.ShoulderOffset.x, follow.ShoulderOffset.y, follow.CameraDistance, Camera.main.fieldOfView, seen.x, seen.y));
                input.HoldAim(false);
                yield return WaitSeconds(0.5f);
            }
            if (crouch) { yield return input.Tap(Key.C); yield return WaitSeconds(0.3f); }
            bot.Camera.UseProfile(shippedProfile);
        }

        /// <summary>
        /// How often something stands in the way of the camera arm: 600 places spread evenly over the walkable ground, eight
        /// directions each, the same for every framing. Geometry only, with the arm's own radius and layers.
        /// </summary>
        private void ArmSurvey(string chapter)
        {
            var obstacles = FindFirstObjectByType<CinemachineThirdPersonFollow>().AvoidObstacles;
            float eye = bot.Camera.CameraTarget.localPosition.y;
            NavMeshTriangulation ground = NavMesh.CalculateTriangulation();
            var areas = new float[ground.indices.Length / 3];
            float total = 0f;
            for (int i = 0; i < areas.Length; i++)
            {
                Vector3 a = ground.vertices[ground.indices[i * 3]], b = ground.vertices[ground.indices[i * 3 + 1]], c = ground.vertices[ground.indices[i * 3 + 2]];
                total += Vector3.Cross(b - a, c - a).magnitude; areas[i] = total;
            }
            var random = new System.Random(20261224);
            var places = new List<Vector3>();
            float lift = bot.Player.GetComponent<CharacterController>().height * 0.5f + eye;
            while (places.Count < 600)
            {
                int i = System.Array.BinarySearch(areas, (float)random.NextDouble() * total); if (i < 0) i = ~i;
                if (i >= areas.Length) continue;
                float u = (float)random.NextDouble(), v = (float)random.NextDouble(); if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                Vector3 a = ground.vertices[ground.indices[i * 3]], b = ground.vertices[ground.indices[i * 3 + 1]], c = ground.vertices[ground.indices[i * 3 + 2]];
                places.Add(a + (b - a) * u + (c - a) * v + Vector3.up * lift);
            }
            foreach ((string name, float side, float drop, float full) in new[] { ("Reference", 0.5f, 0f, 3.5f), ("A", 0.62f, -0.1f, 3.5f), ("shoulder 0.60", 0.6f, -0.1f, 3.5f), ("shoulder 0.65", 0.65f, -0.1f, 3.5f), ("B", 0.75f, -0.12f, 3.5f) }
                .Concat(CameraChoices.Skip(3).Select(PlayerCamera.LoadProfile).Select(p => (p.name, p.Shoulder, p.Height, p.Distance))))
            {
                int touched = 0, half = 0, close = 0, all = 0;
                foreach (Vector3 pivot in places)
                    for (int turn = 0; turn < 8; turn++)
                    {
                        Quaternion look = Quaternion.Euler(4f, turn * 45f, 0f);
                        Vector3 hand = look * new Vector3(side, 0.2f + drop, 0f), back = look * Vector3.back;
                        float reach = hand.magnitude, arm = full;
                        if (Physics.SphereCast(pivot, obstacles.CameraRadius, hand, out RaycastHit hit, reach, obstacles.CollisionFilter, QueryTriggerInteraction.Ignore)) reach = hit.distance;
                        if (Physics.SphereCast(pivot + hand.normalized * reach, obstacles.CameraRadius, back, out hit, arm, obstacles.CollisionFilter, QueryTriggerInteraction.Ignore)) arm = hit.distance;
                        all++; if (arm < full - 0.05f) touched++; if (arm < full * 0.5f) half++; if (arm < 0.9f) close++;
                    }
                report.Info(string.Format(CultureInfo.InvariantCulture, "ARM\t{0}\t{1}\tviews {2}\tshortened {3:P1}\tto less than half {4:P1}\tto less than 0.9 m {5:P1}", chapter, name, all, touched / (float)all, half / (float)all, close / (float)all));
            }
        }

        // How the picture behaves while the player moves.
        private sealed class CameraRide
        {
            private Vector3 last; private bool started;
            private float lastFov;
            public int Frames, Hidden, Blocked;
            public float Jump, FovStep, Nearest = 99f, Left = 9f, Right = -9f;
            public readonly List<float> Steps = new();
            /// <summary>Where the camera was pushed in at once, and what stands around its arm there.</summary>
            public readonly List<string> Pushes = new();

            public void Add(E2EPlayerBot bot, LayerMask walls)
            {
                Camera view = Camera.main;
                Vector3 pivot = bot.Camera.CameraTarget.position, arm = Quaternion.Inverse(bot.Camera.CameraTarget.rotation) * (view.transform.position - pivot);
                Frames++;
                if (bot.Camera.BodyHidden) Hidden++;
                if (Physics.Linecast(pivot, view.transform.position, walls, QueryTriggerInteraction.Ignore)) Blocked++;
                Nearest = Mathf.Min(Nearest, -arm.z);
                float x = view.WorldToViewportPoint(bot.Position + Vector3.up).x;
                Left = Mathf.Min(Left, x); Right = Mathf.Max(Right, x);
                if (started)
                {
                    float step = (arm - last).magnitude; Steps.Add(step); Jump = Mathf.Max(Jump, step);
                    if (step > 0.5f && Pushes.Count < 4)
                    {
                        var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
                        Vector3 side = pivot + bot.Camera.CameraTarget.rotation * new Vector3(follow.ShoulderOffset.x, 0.2f, 0f);
                        string[] near = Physics.OverlapCapsule(side, side - bot.Camera.CameraTarget.forward * follow.CameraDistance, 0.3f, walls, QueryTriggerInteraction.Ignore)
                            .Select(c => $"{(c.transform.parent ? c.transform.parent.name + "/" : "")}{c.name}").Distinct().Take(4).ToArray();
                        Pushes.Add(string.Format(CultureInfo.InvariantCulture, "{0:F2} m at ({1:F1}, {2:F1}, {3:F1}) looking {4:F0}: {5}", step, bot.Position.x, bot.Position.y, bot.Position.z, bot.Camera.Yaw, string.Join(", ", near)));
                    }
                    FovStep = Mathf.Max(FovStep, Mathf.Abs(view.fieldOfView - lastFov));
                }
                last = arm; lastFov = view.fieldOfView; started = true;
            }

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "frames {0}\thidden {1}\tbehind a wall {2}\tnearest {3:F2} m\tlargest arm step {4:F3} m\tmiddle step {5:F4} m\tlargest lens step {6:F2} deg\tplayer at x {7:P0} to {8:P0}\tpushed in: {9}",
                Frames, Hidden, Blocked, Nearest, Jump, Steps.Count > 0 ? Steps.OrderBy(s => s).ElementAt(Steps.Count / 2) : 0f, FovStep, Left, Right, Pushes.Count == 0 ? "never" : string.Join(" | ", Pushes));
        }

        private IEnumerator Ride(CameraRide ride, float seconds, System.Action<float> each = null)
        {
            LayerMask walls = FindFirstObjectByType<CinemachineThirdPersonFollow>().AvoidObstacles.CollisionFilter;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                each?.Invoke(t);
                yield return new WaitForEndOfFrame();
                ride.Add(bot, walls);
            }
        }

        private IEnumerator StreetMoves(string choice, Vector3 street)
        {
            bot.Camera.UseProfile(Choice(choice));
            Put(street + Vector3.up * 0.03f, 0f);
            bot.Camera.SetLook(0f, 4f);
            yield return WaitSeconds(1f);
            var ride = new CameraRide();
            bot.Motor.ScriptedMove = Vector2.up;
            yield return Ride(ride, 0.8f);
            bot.Motor.ScriptedSprint = true;
            yield return Ride(ride, 1.4f);
            bot.Motor.ScriptedMove = null; bot.Motor.ScriptedSprint = false;
            yield return Ride(ride, 0.6f);
            yield return Ride(ride, 0.8f, t => bot.Camera.SetLook(Mathf.Lerp(0f, 180f, t / 0.7f), 4f));
            yield return input.Tap(Key.C);
            yield return Ride(ride, 0.6f);
            yield return input.Tap(Key.C);
            yield return Ride(ride, 0.6f);
            report.Info($"RIDE\t{choice}\tstreet: walk, run, stop, turn, crouch\t{ride}");
            report.Check(ride.Blocked == 0 && ride.Hidden == 0 && ride.Jump < 0.25f, $"{choice}: walking, running, stopping, turning and crouching keep the camera calm", ride.ToString());

            var aiming = new CameraRide();
            input.HoldAim(true);
            yield return Ride(aiming, 0.6f);
            input.HoldAim(false);
            yield return Ride(aiming, 0.6f);
            report.Info($"RIDE\t{choice}\taim and back\t{aiming}");
            report.Check(aiming.Blocked == 0 && aiming.FovStep < 6f, $"{choice}: one soft movement into the aim and back", aiming.ToString());

            // A wall close behind, then taken away: the arm must come back without a snap.
            var follow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.localScale = new Vector3(8f, 4f, 0.2f);
            wall.transform.SetPositionAndRotation(bot.Position + bot.Camera.CameraTarget.forward * -1.6f + Vector3.up * 1.5f, Quaternion.Euler(0f, bot.Camera.Yaw, 0f));
            var walled = new CameraRide();
            yield return Ride(walled, 0.8f);
            float close = walled.Nearest;
            Destroy(wall);
            yield return null;
            var free = new CameraRide();
            yield return Ride(free, 1.6f);
            float depth = Vector3.Dot(bot.Camera.CameraTarget.position - Camera.main.transform.position, Camera.main.transform.forward);
            report.Info($"RIDE\t{choice}\twall behind\tnearest {close:F2} m\tback at {depth:F2} m\t{free}");
            report.Check(close < 1.7f && Mathf.Abs(depth - follow.CameraDistance) < 0.1f && free.Jump < 0.6f, $"{choice}: the camera comes in at a wall and goes back out", $"{close:F2} m -> {depth:F2} m, largest step {free.Jump:F2} m");
        }

        private IEnumerator StairMoves(string choice, Vector3 down, Vector3 up)
        {
            bot.Camera.UseProfile(Choice(choice));
            LayerMask walls = FindFirstObjectByType<CinemachineThirdPersonFollow>().AvoidObstacles.CollisionFilter;
            var result = new E2EResult();
            foreach (bool climbing in new[] { true, false })
            {
                Put((climbing ? down : up) + Vector3.up * 0.05f, 0f);
                yield return WaitSeconds(0.6f);
                var ride = new CameraRide();
                IEnumerator walk = bot.MoveTo(climbing ? up : down, 1.5f, 60f, true, result);
                while (walk.MoveNext())
                {
                    yield return walk.Current;
                    yield return new WaitForEndOfFrame();
                    ride.Add(bot, walls);
                }
                bot.Stop();
                report.Info($"RIDE\t{choice}\thospital corridor, doors and stairs {(climbing ? "up" : "down")}\t{ride}");
                report.Check(result.Ok && ride.Blocked == 0, $"{choice}: no wall between the camera and the player on the way {(climbing ? "up" : "down")}", $"{result.Reason} {ride}");
            }
            bot.Camera.UseProfile(shippedProfile);
        }
    }
}
#endif
