using System;
using System.Collections.Generic;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Companion
{
    [Serializable]
    internal sealed class CompanionTravel
    {
        [SerializeField] private FollowDistances distance = new();
        [SerializeField, Min(0.1f)] private float walkSpeed = 3.65f, runSpeed = 7.2f, crouchSpeed = 1.85f;
        [SerializeField, Min(1f)] private float acceleration = 12f, turnSpeed = 480f;
        [SerializeField, Min(0.12f)] private float planInterval = 0.24f;
        [SerializeField, Min(0.5f)] private float stuckSeconds = 1.8f;
        [SerializeField, Min(0f)] private float shoulderOffset = 0.85f;
        [SerializeField, Min(0f)] private float coverRange = 3.4f;
        [Tooltip("A player up to this high over the ground is jumping, not standing on something she cannot reach.")]
        [SerializeField, Min(0f)] private float jumpReach = 2.6f;
        [SerializeField] private int agentType = 0, areaMask = NavMesh.AllAreas;
        [Tooltip("Solid floors and walls only. Baseline Default, World and Interactable.")]
        [SerializeField] private LayerMask scenery = 1 | (1 << 8) | (1 << 9);

        [NonSerialized] public readonly CompanionPolicy Policy = new();
        private readonly Plane[] planes = new Plane[6];
        private CompanionNavigation nav;
        private Transform body;
        private PlayerMotor player;
        private PlayerCamera view;
        private Vector3 anchor, facing, progressAt;
        private float nextPlan, speed, achieved, drop;
        private bool wantsMotion, atMark;
        private CompanionCover cover;
        // The player's own steps, newest last, and the one she walks towards. Minus one: not on them yet.
        private const float StepLength = 0.35f, StepReach = 6f;
        private const int StepsKept = 160;
        private readonly List<Vector3> steps = new(StepsKept);
        private int heading = -1;
        // Farther behind than this, or this long without any way to the steps, she does not get to the door in time.
        private const float TooFar = 25f, LostSeconds = 0.6f;
        private float lost;
        // The camera looks over the right shoulder. Whoever stands this close to its line is not drawn (CompanionController).
        private const float LensSide = 0.5f, LensWidth = 0.75f, LensReach = 4.2f;
        // Places beside the player: metres to the side (positive is the shoulder of the camera) and ahead. In all of them the
        // shoulder camera shows her and she is not in its line. The wide ones first, the others are for corridors, the last ones
        // close behind for the narrowest. On the side of the shoulder she has to keep farther out.
        private static readonly Vector2[] Left = { new(-1.4f, 0.35f), new(-1.2f, 0.35f), new(-0.9f, 0.75f), new(-1.1f, 1.2f), new(-0.7f, 1.5f), new(-0.85f, -1f), new(-0.45f, -1.2f),
                new(-0.15f, -1.35f) },
            Shoulder = { new(1.75f, 0.35f), new(1.35f, 0.4f), new(1.6f, 1.2f) };
        // Who sneaks or aims has nobody ahead.
        private static readonly Vector2[] LowLeft = { new(-1.4f, 0f), new(-1.2f, 0f), new(-1.25f, 0.7f), new(-0.85f, -1f), new(-0.45f, -1.2f), new(-0.15f, -1.35f) },
            LowShoulder = { new(1.75f, 0f), new(1.35f, 0f) };
        // She heads for where her place will be this much later. That alone sets her pace: no stop and go behind the player.
        private const float EscortLead = 0.6f, EscortFrom = 0.5f, CrouchHurry = 1.15f;
        // Standing, she comes back into the picture once the player has looked elsewhere for this long.
        private const float UnseenSeconds = 2.2f, SteadyDegrees = 12f, LongestReturn = 5f;
        private bool escorting, settling, squeezed;
        /// <summary>Set by the controller: she stands in the line of the view right now and has to step aside.</summary>
        public bool InTheLine { private get; set; }
        private float unseenFor, returnUntil, asideUntil;
        private Vector2 place;
        private Vector3 unseenFacing;
        // Where the camera is, behind the player and to the side, over about a second. In a narrow place it comes close, and
        // who walks right beside the player is out of the picture then.
        private float lensBack = 3.5f, lensSide = 0.6f;
        private Scene Scene => body.gameObject.scene;
        private Vector3 Here => body.position;
        // Where the player walks. During a jump that is the ground below them, not the body in the air.
        private Vector3 Leader => player.transform.position + Vector3.down * drop;
        private Vector3 Right => Vector3.Cross(Vector3.up, facing);
        // The left first: over the right shoulder the camera would look through her.
        private float Side => Policy.Retries % 2 == 0 ? -1f : 1f;

        internal CompanionState State { get; private set; }
        /// <summary>Height of the real ground under her, seen from the root: a stair is a ramp on the NavMesh.</summary>
        internal float Ground => nav.OnFloor(Here, Scene, out float height) ? Mathf.Clamp(height - Here.y, -0.45f, 0.35f) : 0f;
        internal bool AtMark => Policy.Waiting && atMark;
        // A prop on her way: first a tight squeeze past it, and only when that does not help either straight on, as enemies do.
        private int Squeeze(int from) => Policy.Retries < from ? 0 : Policy.Retries == from ? CompanionNavigation.Sleeve : CompanionNavigation.Anything;
        /// <summary>She is on her way through a doorway, in the player's steps and not on a NavMesh.</summary>
        internal bool Crossing { get; private set; }

        internal void Bind(Transform owner, PlayerMotor motor)
        {
            body = owner;
            player = motor;
            view = player.GetComponent<PlayerCamera>();
            distance.Validate();
            runSpeed = Mathf.Max(runSpeed, walkSpeed + 0.1f);
            nav = new CompanionNavigation(agentType, areaMask, scenery);
        }

        internal void Halt(CompanionState state)
        {
            State = state;
            nav.Stop();
            Policy.ResetTravel();
            wantsMotion = atMark = false;
            escorting = settling = squeezed = false;
            unseenFor = 0f;
            cover = null;
            progressAt = Here;
            speed = achieved = nextPlan = 0f;
            Crossing = nav.BetweenChapters = false;
        }

        // ================================================================ doorways between two chapters

        /// <summary>Remembers where the player walks. Called on every frame she is in play.</summary>
        internal void ReadSteps()
        {
            ReadDrop();
            if (!player.IsGrounded && drop <= 0f) return;
            Vector3 feet = Leader;
            if (steps.Count > 0)
            {
                float moved = (feet - steps[^1]).sqrMagnitude;
                if (moved < StepLength * StepLength) return;
                if (moved > 9f) ForgetSteps(); // moved by a test or a load, not on foot
            }
            if (steps.Count == StepsKept)
            {
                steps.RemoveRange(0, StepsKept / 4);
                heading = Mathf.Max(-1, heading - StepsKept / 4);
            }
            steps.Add(feet);
        }

        internal void ForgetSteps()
        {
            steps.Clear();
            heading = -1;
        }

        /// <summary>
        /// One frame of the way through an open doorway. The NavMeshes of two chapters do not touch, so no route leads from
        /// one into the other. The player has just walked through, so their steps are a way that is wide enough.
        /// </summary>
        /// <param name="inside">Metres she stands inside the chapter the player is in, measured from its door.</param>
        internal void Cross(float inside)
        {
            if (!Crossing)
            {
                nav.Stop();
                cover = null;
                heading = -1;
                nextPlan = lost = 0f;
                progressAt = Here;
                Crossing = nav.BetweenChapters = true;
            }
            float dt = Time.deltaTime;
            if (Time.time >= nextPlan)
            {
                nextPlan = Time.time + planInterval;
                ReadHeading();
                PlanSteps();
            }

            float left = heading >= 0 ? WayLeft() : Vector3.Distance(Here, Leader);
            // In the doorway itself she closes up, so the door behind the player does not close in front of her.
            bool inDoorway = inside < distance.clearance;
            float rest = inDoorway ? distance.clearance + 0.25f : distance.stop;
            State = Policy.Decide(left, player.IsCrouching, false, inDoorway && left > rest, false, distance);
            wantsMotion = State != CompanionState.Idle && left > rest;
            lost = wantsMotion && heading < 0 && !nav.Moving ? lost + dt : 0f;
            // Crouching she hurries a little when she is late, or the door closes in front of her.
            float rate = player.IsCrouching ? crouchSpeed * (left > distance.start ? 1.2f : 1f) : left > distance.endRun ? runSpeed : walkSpeed;
            speed = Mathf.MoveTowards(speed, wantsMotion ? rate : 0f, acceleration * dt);

            Vector3 previous = Here;
            if (speed > 0f && heading >= 0) StepOn(speed * dt);
            else if (speed > 0f && nav.Advance(previous, speed * dt, Scene, Leader, distance.clearance * 0.8f, Squeeze(1), out Vector3 next))
                body.position = next;
            Vector3 delta = Here - previous;
            delta.y = 0f;
            achieved = delta.magnitude / dt;
            if (achieved > 0.01f) Turn(delta);
            bool progressed = Vector3.Distance(Here, progressAt) >= 0.22f;
            if (progressed || !wantsMotion) progressAt = Here;
            Policy.Observe(dt, wantsMotion, progressed, stuckSeconds);
        }

        // The newest step she can walk to in a straight line. Without one she uses the NavMesh to get to the steps.
        private void PlanSteps()
        {
            for (int i = steps.Count - 1; i > heading; i -= 2)
            {
                if (Vector3.Distance(Here, steps[i]) > StepReach || !nav.FreeLine(Here, steps[i], Scene)) continue;
                heading = i;
                nav.Stop();
                return;
            }
            if (heading >= 0) return;
            int tries = 0;
            for (int i = steps.Count - 1; i >= 0 && tries < 5; i -= 6, tries++)
                if (nav.Sample(steps[i], 0.85f, out Vector3 point) && Route(point)) return;
        }

        private float WayLeft()
        {
            float left = Vector3.Distance(Here, steps[heading]);
            for (int i = heading + 1; i < steps.Count; i++) left += Vector3.Distance(steps[i - 1], steps[i]);
            return left + Vector3.Distance(steps[^1], Leader);
        }

        private void StepOn(float length)
        {
            while (length > 0f)
            {
                Vector3 way = steps[heading] - Here;
                float height = way.y;
                way.y = 0f;
                float far = way.magnitude;
                if (far <= 0.02f)
                {
                    if (heading >= steps.Count - 1) return;
                    heading++;
                    continue;
                }
                float part = Mathf.Min(length, far, 0.3f);
                Vector3 next = Here + way * (part / far) + Vector3.up * (height * part / far);
                if (nav.OnFloor(next, Scene, out float floor)) next.y = Mathf.MoveTowards(Here.y, floor, part + 0.02f);
                // The panels are real: a door that has closed again stops her.
                if (nav.Inside(next) > nav.Inside(Here)) return;
                body.position = next;
                length -= part;
            }
        }

        /// <summary>She will not get through this door any more, and the player does not see her where she is.</summary>
        internal bool GivesUp(bool shutOut)
        {
            if (!shutOut && lost < LostSeconds && Vector3.Distance(Here, Leader) < TooFar) return false;
            Camera lens = Camera.main;
            if (!lens) return true;
            GeometryUtility.CalculateFrustumPlanes(lens, planes);
            return OutsideView(Here) || nav.Covered(lens.transform.position, Here);
        }

        /// <summary>The door behind the player is closed. True when she stands in the player's chapter and can go on by herself.</summary>
        internal bool HasCrossed(float inside)
        {
            nav.BetweenChapters = false;
            bool here = inside > 0f && Policy.Retries < 2 && nav.OnFloor(Here, Scene) && nav.Sample(Here, 0.85f, out Vector3 point) &&
                        (!ReadAnchor() || !float.IsInfinity(nav.Walk(point, anchor)));
            nav.BetweenChapters = true;
            return here;
        }

        /// <summary>Back on the NavMesh. Until then she goes on in the player's steps.</summary>
        internal bool TryLand()
        {
            if (!nav.Sample(Here, 0.25f, out _)) return false;
            Crossing = nav.BetweenChapters = false;
            heading = -1;
            nav.Stop();
            Policy.ResetTravel();
            progressAt = Here;
            nextPlan = 0f;
            return true;
        }

        private void ReadHeading()
        {
            // Free look orbits the camera independently of the movement/aim yaw.
            facing = view ? Quaternion.Euler(0f, view.Yaw, 0f) * Vector3.forward : player.transform.forward;
            if (!player.IsCrouching && !(view && view.IsAiming) && player.PlanarSpeed > 0.3f)
                facing = player.PlanarVelocity.normalized;
        }

        // A player who jumps again at every landing is on the ground for one frame in fifty. Waiting for that frame left her
        // standing, so the place below the jump counts as well.
        private void ReadDrop()
        {
            drop = 0f;
            if (player.IsGrounded) return;
            Vector3 feet = player.transform.position;
            if (Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, jumpReach + 0.3f, scenery,
                    QueryTriggerInteraction.Ignore)) drop = Mathf.Max(0f, feet.y - floor.point.y);
        }

        private bool ReadAnchor()
        {
            ReadDrop();
            return (player.IsGrounded || drop > 0f) && nav.Sample(Leader, 0.85f, out Vector3 point) &&
                   nav.OnFloor(point, Scene) && Keep(point);
        }

        private bool Keep(Vector3 point)
        {
            anchor = point;
            return true;
        }

        private bool OutsideView(Vector3 feet, float width = 1.6f) => !GeometryUtility.TestPlanesAABB(planes,
            new Bounds(feet + Vector3.up, new Vector3(width, width + 1f, width)));

        // Only chapter arrival or repeated, distant, off-camera failure can re-seat the body.
        /// <param name="unseen">Only where the player does not see her appear.</param>
        /// <param name="door">Doorstep the player came in by: the first choice for somebody who was left behind it.</param>
        internal bool Place(bool recovery, bool unseen = false, Vector3? door = null)
        {
            if (Time.time < nextPlan) return false;
            nextPlan = Time.time + planInterval;
            if (!ReadAnchor()) return false;
            ReadHeading();
            Camera lens = Camera.main;
            if (lens) GeometryUtility.CalculateFrustumPlanes(lens, planes);
            bool oldVisible = !lens || !OutsideView(Here) && !nav.Covered(lens.transform.position, Here);

            Vector3 fallback = default;
            bool found = false, newVisible = true, hiding = false;
            if (door is { } step && nav.CanPlace(step, 0.8f, Scene, out Vector3 doorstep) &&
                Vector3.Distance(doorstep, Leader) >= distance.clearance && nav.OpenWalk(anchor, doorstep) < 20f)
            {
                // Even in the picture this is better than out of thin air: she comes from the door.
                found = true;
                fallback = doorstep;
                newVisible = !lens || !OutsideView(doorstep, 0.7f) && !nav.Covered(lens.transform.position, doorstep);
            }
            // At a start the curtain is still down: she stands where the player sees her from the first moment.
            for (int i = 0; newVisible && !recovery && !unseen && door == null && i <= Left.Length; i++)
            {
                Vector3 raw = Beside(i < Left.Length ? Left[i] : Shoulder[0]);
                if (!Fits(raw) || !nav.CanPlace(raw, 0.5f, Scene, out Vector3 beside)) continue;
                found = true;
                fallback = beside;
                newVisible = false;
            }
            // Prefer a trailing shoulder, then the centre line, flanks and deeper rear.
            // A short rear option helps against a spawn wall. The last one can clear a long camera arm.
            for (int i = 0; newVisible && i < 9; i++)
            {
                float back = i switch
                {
                    3 or 4 => 0.35f,
                    5 or 6 => distance.start + 0.6f,
                    7 => distance.clearance + 0.25f,
                    8 => distance.startRun - 0.65f,
                    _ => distance.stop
                };
                float offset = i == 2 || i >= 7 ? 0f : i < 2 ? shoulderOffset : distance.stop;
                Vector3 raw = anchor - facing * back + Right * (i % 2 == 0 ? offset : -offset);
                if (!nav.CanPlace(raw, 0.8f, Scene, out Vector3 point) ||
                    Vector3.Distance(point, Leader) < distance.clearance || !nav.Straight(anchor, point) ||
                    !nav.Open(anchor, point)) continue;
                // Beside the player but not drawn is no company. Only a return in the player's back may use such a place.
                bool inLine = InCameraLine(point);
                if (!found || hiding && !inLine) { found = true; fallback = point; hiding = inLine; }
                if (!lens || !OutsideView(point) || inLine && !recovery && !unseen) continue;
                fallback = point;
                newVisible = false;
                break;
            }
            // Everything the player can walk to in a straight line is in view: come from round a corner.
            for (int i = 0; (recovery || unseen) && lens && newVisible && i < 24; i++)
            {
                Vector3 raw = anchor + Quaternion.Euler(0f, 180f + i / 2 * 30f, 0f) * facing * (i % 2 == 0 ? 4f : 6f);
                if (!nav.CanPlace(raw, 0.8f, Scene, out Vector3 point) ||
                    Vector3.Distance(point, Leader) < distance.clearance ||
                    !OutsideView(point) && !nav.Covered(lens.transform.position, point) ||
                    nav.OpenWalk(anchor, point) > 12f) continue;
                found = true;
                fallback = point;
                newVisible = false;
            }
            if (!found || unseen && newVisible || recovery && !CompanionPolicy.CanRecover(Policy.Retries, Vector3.Distance(Here, Leader),
                    distance.startRun, oldVisible, newVisible)) return false;
            body.SetPositionAndRotation(fallback, Quaternion.LookRotation(facing));
            Halt(CompanionState.Idle);
            return true;
        }

        internal bool PlaceAt(Transform mark)
        {
            if (!mark || !mark.gameObject.activeInHierarchy || mark.gameObject.scene != Scene ||
                !nav.CanPlace(mark.position, 0.4f, Scene, out Vector3 feet) ||
                Vector3.Distance(feet, Leader) < distance.clearance ||
                !nav.Plan(Here, feet)) return false;
            body.position = feet;
            Halt(CompanionState.Cinematic);
            return true;
        }

        internal void Tick(Transform mark, Transform look, bool shot)
        {
            if (Policy.Cinematic || shot)
            {
                if (State != CompanionState.Cinematic) Halt(CompanionState.Cinematic);
                return;
            }
            ReadDrop();
            if (Time.time >= nextPlan)
            {
                nextPlan = Time.time + planInterval;
                ReadHeading();
                if (Policy.Waiting) PlanWait(mark);
                else PlanFollow();
            }

            float rate = player.IsCrouching ? crouchSpeed : State == CompanionState.CatchUp ? runSpeed : walkSpeed;
            if ((State == CompanionState.Follow || State == CompanionState.CrouchFollow) &&
                player.PlanarSpeed > 0.3f && Vector3.Distance(Leader, Here) <= distance.start)
                rate = Mathf.Min(rate, player.PlanarSpeed);
            // The way leads to where the player would have been: it ends when they stop.
            if (escorting && !settling && !Walks)
            {
                nav.Stop();
                escorting = false;
                nextPlan = Mathf.Min(nextPlan, Time.time + 0.1f);
            }
            if (escorting && nav.Moving) rate = EscortPace();
            float dt = Time.deltaTime;
            speed = Mathf.MoveTowards(speed, nav.Moving ? rate : 0f, acceleration * dt);
            if (player.IsCrouching) speed = Mathf.Min(speed, crouchSpeed * (escorting ? CrouchHurry : 1f));
            Vector3 previous = Here;
            if (nav.Advance(previous, speed * dt, Scene, Leader, distance.clearance * 0.8f,
                    Squeeze(2), out Vector3 next))
                body.position = next;
            Vector3 delta = Here - previous;
            delta.y = 0f;
            achieved = delta.magnitude / dt;
            if (achieved > 0.01f) Turn(delta);
            else if (AtMark && look) Turn(look.position - Here);

            bool progressed = Vector3.Distance(Here, progressAt) >= 0.22f;
            if (progressed || !wantsMotion) progressAt = Here;
            if (Policy.Observe(dt, wantsMotion, progressed, stuckSeconds))
            {
                nav.Stop();
                cover = null;
                nextPlan = 0f;
                if (!Policy.Waiting)
                {
                    State = CompanionState.Recovery;
                    if (Policy.Retries >= 3 && Vector3.Distance(Here, Leader) > distance.startRun)
                        Place(true);
                }
            }
        }

        private void Turn(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.000001f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(direction),
                    turnSpeed * Time.deltaTime);
        }

        private void PlanWait(Transform mark)
        {
            State = CompanionState.Wait;
            atMark = !mark;
            if (mark && nav.CanPlace(mark.position, 0.4f, Scene, out Vector3 point) &&
                Vector3.Distance(point, Leader) >= distance.clearance)
            {
                atMark = Vector3.Distance(point, Here) < 0.3f && nav.Straight(Here, point);
                if (!atMark && Route(point)) { wantsMotion = true; return; }
            }
            wantsMotion = !atMark;
            nav.Stop();
        }

        private bool Route(Vector3 point)
        {
            if (nav.Moving && (nav.Destination - point).sqrMagnitude < 0.04f) return true;
            return nav.Plan(Here, point);
        }

        private Vector3 Beside(Vector2 at) => anchor + Right * at.x + facing * at.y;

        private bool Walks => player.PlanarSpeed > EscortFrom && (player.IsGrounded || drop > 0f);

        // Walks where her place will be. Behind it she gets faster by herself, ahead of it a little slower.
        private float EscortPace()
        {
            anchor = Leader;
            Vector3 way = Beside(place) + (settling ? Vector3.zero : player.PlanarVelocity * EscortLead) - Here;
            way.y = 0f;
            if (settling) return Mathf.Min(walkSpeed * 0.7f, 0.6f + way.magnitude * 2f);
            // Behind a walking player she runs up and then walks. Something in between has no clip.
            if (State == CompanionState.CatchUp && player.PlanarSpeed < walkSpeed + 0.4f) return runSpeed;
            float most = player.IsCrouching ? crouchSpeed * CrouchHurry : State == CompanionState.CatchUp ? runSpeed : walkSpeed * 1.2f;
            float least = Vector3.Dot(way, player.PlanarVelocity) > 0f ? player.PlanarSpeed * 0.87f : 0f;
            return Mathf.Min(most, Mathf.Max(least, way.magnitude / EscortLead));
        }

        /// <summary>
        /// Next to a player who walks, on the side she is on already. False where there is no room: a narrow corridor, a
        /// stair, a doorway. Then she walks behind, as before.
        /// </summary>
        private bool Escort(Vector3 offset)
        {
            if (!settling && !Walks) return false;
            bool low = player.IsCrouching || view && view.IsAiming;
            Vector2[] left = low ? LowLeft : Left, shoulder = low ? LowShoulder : Shoulder;
            // From behind she comes up on the left, unless she is far out on the right.
            bool right = Vector3.Dot(offset, Right) > (Vector3.Dot(offset, facing) < -0.8f ? 1.2f : 0.6f);
            // Never across in front of the player's feet: to the other side only from behind.
            bool across = Vector3.Dot(offset, facing) < -0.4f;
            FollowLens();
            return Stand(right ? shoulder : left, true) || across && Stand(right ? left : shoulder, true) ||
                Stand(right ? shoulder : left, false) || across && Stand(right ? left : shoulder, false);
        }

        private void FollowLens()
        {
            Camera lens = Camera.main;
            if (!lens) return;
            Vector3 off = lens.transform.position - anchor;
            lensBack = Mathf.Lerp(lensBack, Mathf.Clamp(-Vector3.Dot(off, facing), 0.3f, 4f), 0.3f);
            lensSide = Mathf.Lerp(lensSide, Mathf.Clamp(Vector3.Dot(off, Right), -1f, 1f), 0.3f);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string Note => $"{(settling ? "returns to " + place : escorting ? "beside " + place : squeezed ? "squeezed" : "behind")}, speed {achieved:F1}, lens {lensBack:F1} back {lensSide:F1} aside";
#endif

        // Inside the picture with some room, and beside the line of the lens.
        private bool InPicture(Vector2 at)
        {
            float aside = Mathf.Abs(at.x - lensSide), depth = lensBack + at.y;
            return depth > 0.9f && aside < depth * 0.78f && aside > 0.66f;
        }

        private bool Stand(Vector2[] places, bool seen)
        {
            foreach (Vector2 at in places)
            {
                if (InPicture(at) != seen || !Fits(Beside(at))) continue;
                Vector3 lead = settling ? Vector3.zero : player.PlanarVelocity * EscortLead;
                if (lead != Vector3.zero && !Fits(Beside(at) + lead)) lead *= 0.4f;
                if (!nav.CanPlace(Beside(at) + lead, 0.5f, Scene, out Vector3 goal) || !Route(goal)) continue;
                place = at;
                Vector3 late = Beside(at) - Here;
                late.y = 0f;
                State = Policy.Escort(late.magnitude, player.IsCrouching, !settling && player.PlanarSpeed > walkSpeed + 0.4f);
                wantsMotion = nav.Moving;
                return true;
            }
            return false;
        }

        private bool Fits(Vector3 raw)
        {
            Vector3 flat = raw - anchor;
            flat.y = 0f;
            return nav.CanPlace(raw, 0.5f, Scene, out Vector3 point) && nav.Together(anchor, point) && nav.Open(anchor, point) &&
                Vector3.ProjectOnPlane(point - anchor, Vector3.up).magnitude > Mathf.Max(distance.clearance, flat.magnitude - 0.35f);
        }

        // A player who stands and has turned away: she comes round into the picture, once and at a walk.
        private bool ReturnsToView(Vector3 offset)
        {
            if (Walks || player.IsCrouching || !player.IsGrounded || view && (view.IsAiming || view.FreeLooking) || Policy.Recovering)
            {
                settling = false;
                unseenFor = 0f;
                return false;
            }
            if (settling)
            {
                Vector3 left = Beside(place) - Here;
                left.y = 0f;
                if (left.magnitude > 0.3f && Vector3.Angle(facing, unseenFacing) < 45f && Time.time < returnUntil) return true;
                settling = false;
                unseenFor = 0f;
                return false;
            }
            if (Vector3.Angle(facing, unseenFacing) > SteadyDegrees)
            {
                unseenFacing = facing;
                unseenFor = 0f;
            }
            // Between the lens and the player she is in the way, not just out of sight: she goes after half a second.
            unseenFor = offset.magnitude < distance.start && Shown(Here) ? 0f : unseenFor + planInterval * (InTheLine ? 5f : 1f);
            settling = unseenFor > UnseenSeconds;
            if (settling) returnUntil = Time.time + LongestReturn;
            return settling;
        }

        // Whole in the picture, and not where the camera would look through her.
        private bool Shown(Vector3 feet)
        {
            Camera lens = Camera.main;
            if (!lens) return true;
            Vector3 middle = lens.WorldToViewportPoint(feet + Vector3.up);
            return !InTheLine && middle.z > 0.6f && middle.x is > 0.05f and < 0.95f && !InCameraLine(feet) && !nav.Covered(lens.transform.position, feet);
        }

        /// <summary>Between furniture there is no place two metres away: the nearest one with room, or she stays where she is.</summary>
        private bool StepsAside(Vector3 offset, float gap)
        {
            Vector3 away = offset.sqrMagnitude > 0.01f ? Vector3.ProjectOnPlane(offset, Vector3.up).normalized : -facing;
            for (int i = 0; i < 9; i++)
            {
                float turn = (i + 1) / 2 * (i % 2 == 0 ? 30f : -30f);
                if (Candidate(anchor + Quaternion.AngleAxis(turn, Vector3.up) * away * (distance.clearance + 0.3f))) return true;
            }
            if (gap < distance.clearance * 0.6f || player.PlanarSpeed > 0.1f) return false;
            nav.Stop();
            wantsMotion = false;
            State = CompanionState.Idle;
            return true;
        }

        private void PlanFollow()
        {
            atMark = false;
            if (!ReadAnchor())
            {
                // Over a gap or a crate there is no place below: she finishes the way she is on, to where the player jumped from.
                if (!player.IsGrounded && nav.Moving) return;
                // A jump or unwalkable perch is not evidence of being stuck.
                nav.Stop();
                wantsMotion = false;
                cover = null;
                State = CompanionState.Idle;
                return;
            }

            Vector3 offset = Here - anchor;
            float gap = offset.magnitude;
            float along = Vector3.Dot(offset, facing);
            // Far ahead she is not in the way, and on a narrow stair there is no place beside the player to go to.
            if (Policy.Recovering && gap < distance.clearance && gap > distance.clearance * 0.6f) squeezed = true;
            if (player.PlanarSpeed > 0.3f || gap < distance.clearance * 0.6f || gap > distance.stop) squeezed = false;
            if (squeezed)
            {
                // Between furniture, closer than she likes and with no way out: she waits until the player moves.
                nav.Stop();
                wantsMotion = escorting = false;
                State = CompanionState.Idle;
                return;
            }
            bool inAim = (player.IsCrouching || view && view.IsAiming) && along > 0f && gap <= distance.startRun &&
                         Mathf.Abs(Vector3.Dot(offset, Right)) < 1.1f;
            bool yieldSpace = gap < distance.clearance || inAim;
            bool separated = !nav.Sample(Here, 0.35f, out Vector3 current) ||
                             !nav.OnFloor(current, Scene) || !nav.Together(current, anchor);
            if (!yieldSpace && player.IsCrouching && player.PlanarSpeed < 0.1f && gap <= coverRange &&
                !Policy.Recovering && TryCover())
            {
                State = Policy.Decide(gap, true, false, false, true, distance);
                wantsMotion = nav.Moving;
                return;
            }
            cover = null;
            bool back = ReturnsToView(offset);
            escorting = !yieldSpace && !separated && !Policy.Recovering && gap < distance.startRun + 2f && (back || Walks) && Escort(offset);
            if (escorting) return;
            settling = false;
            State = Policy.Decide(gap, player.IsCrouching, yieldSpace, separated, false, distance);
            wantsMotion = State != CompanionState.Idle;
            if (!wantsMotion)
            {
                nav.Stop();
                return;
            }

            // If the player steps back into the companion, first move outwards on this side.
            Vector3 rear = anchor - facing * (distance.stop - 0.35f);
            Vector3 side = Right * Side;
            if (yieldSpace)
            {
                if (Vector3.Dot(offset, side) < 0f) side = -side;
                // When already inside the clearance radius, a diagonal towards the rear would
                // first move even closer and correctly be rejected by Advance. Move sideways first.
                if (gap < distance.clearance && (Candidate(anchor + facing * along + side * distance.stop) ||
                    Candidate(anchor + facing * along - side * distance.stop))) return;
                if (Candidate(anchor + side * distance.stop - facing * 0.3f) ||
                    Candidate(anchor - side * distance.stop - facing * 0.3f)) return;
            }
            // Coming after the player she got between them and the lens: beside the player for a moment, then behind again.
            if (InTheLine) asideUntil = Time.time + 0.8f;
            if (!yieldSpace && Time.time < asideUntil && (Candidate(anchor + side * distance.stop - facing * 0.3f) ||
                Candidate(anchor - side * distance.stop - facing * 0.3f))) return;
            // The camera looks over the right shoulder: there last.
            if (Candidate(rear + side * shoulderOffset) || Candidate(rear - Right * 0.25f) || Candidate(rear - side * shoulderOffset) ||
                Candidate(rear) || Candidate(anchor + offset.normalized * (distance.stop - 0.25f))) return;
            if (yieldSpace && StepsAside(offset, gap)) return;
            // On stairs or a tight bend the only good target may be the player's own polygon.
            // The approach stops short, and Advance enforces a hard personal space even between ticks.
            if (!yieldSpace && gap > distance.stop && Route(anchor)) return;
            nav.Stop();
            State = CompanionState.Recovery;
        }

        private bool Candidate(Vector3 raw)
        {
            if (!nav.CanPlace(raw, 0.8f, Scene, out Vector3 goal) ||
                Vector3.Distance(goal, anchor) < distance.clearance || !nav.Straight(anchor, goal) ||
                (player.IsCrouching || view && view.IsAiming) && Vector3.Dot(goal - anchor, facing) > 0.05f &&
                Mathf.Abs(Vector3.Dot(goal - anchor, Right)) < 1.1f)
                return false;
            if (!Route(goal)) return false;
            wantsMotion = nav.Moving;
            // Already there, although on a stair that is a little farther from the player than on a floor.
            if (!wantsMotion && State == CompanionState.Follow) State = CompanionState.Idle;
            return true;
        }

        // At a start the camera has not settled yet, so its line is taken from the player's heading.
        private bool InCameraLine(Vector3 point)
        {
            Vector3 offset = point - anchor;
            float back = -Vector3.Dot(offset, facing);
            return back > 0f && back < LensReach && Mathf.Abs(Vector3.Dot(offset, Right) - LensSide) < LensWidth;
        }

        private bool TryCover()
        {
            if (cover && Accept(cover)) return true;
            foreach (CompanionCover marker in CompanionCover.Active)
            {
                if (!marker || marker == cover || !Accept(marker)) continue;
                cover = marker;
                return true;
            }
            return false;
        }

        private bool Accept(CompanionCover marker)
        {
            if (!marker.isActiveAndEnabled || marker.gameObject.scene != Scene ||
                Vector3.Distance(marker.transform.position, anchor) > coverRange ||
                !nav.CanPlace(marker.transform.position, 0.35f, Scene, out Vector3 point)) return false;
            Vector3 relative = point - anchor;
            return relative.magnitude >= distance.clearance && relative.magnitude <= coverRange &&
                   Vector3.Dot(relative, facing) <= 0f && marker.Occluded(point) &&
                   nav.Straight(anchor, point) && (AtCover(marker, point) || Route(point));
        }

        private bool AtCover(CompanionCover marker, Vector3 point)
        {
            if (Vector3.Distance(Here, point) > 0.24f || !marker.Occluded(Here)) return false;
            nav.Stop();
            return true;
        }

        /// <summary>Set by a director who moves the body himself.</summary>
        internal float ShotPace;
        internal float Pace => Policy.Cinematic ? ShotPace : achieved;

        internal void Animate(CompanionAnimator adapter, bool climb)
        {
            if (adapter) adapter.Drive(Pace, walkSpeed, runSpeed, crouchSpeed, player.IsCrouching && !Policy.Cinematic,
                AtMark && Policy.Talking, State == CompanionState.Hide && !nav.Moving && cover &&
                Vector3.Distance(Here, cover.transform.position) <= 0.6f && cover.Occluded(Here), climb);
        }
    }
}
