using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Lays an animated body on the ground it falls on. A death clip is made for a flat floor, so on stairs or a slope one half
    /// of the body sank into the steps and the other hung in the air. While the clip plays, the model is tilted to the ground
    /// under it, more the lower the hips come. The clip, the root and the colliders stay as they are; on a flat floor nothing
    /// changes. Added by <see cref="NpcBrain"/> at the moment of death, and at rest once the body lies.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(150)]
    public sealed class DeathPoseGround : MonoBehaviour
    {
        private const float SteepestTilt = 42f, LargestStep = 1.4f, HalfWidth = 0.28f, LayingRate = 3f, RestSeconds = 0.6f, LongestFall = 8f;
        private const int Ground = 1 | (1 << 8); // Default and World
        private static readonly HumanBodyBones[] Ends =
            { HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };

        private Transform model, hips;
        private readonly Transform[] ends = new Transform[Ends.Length];
        private Animator animator;
        private Vector3 basePosition, floor, up = Vector3.up;
        private Quaternion baseRotation;
        private float standing, laid, rest, age, lift;

        internal static void Follow(NpcBrain dead, Animator pose)
        {
            if (!pose || !pose.isHuman || dead.GetComponent<DeathPoseGround>()) return;
            dead.gameObject.AddComponent<DeathPoseGround>().Take(pose);
        }

        private void Take(Animator pose)
        {
            animator = pose;
            model = pose.transform;
            hips = pose.GetBoneTransform(HumanBodyBones.Hips);
            for (int i = 0; i < Ends.Length; i++) ends[i] = pose.GetBoneTransform(Ends[i]);
            basePosition = model.localPosition;
            baseRotation = model.localRotation;
            floor = transform.position;
            standing = Mathf.Max(0.3f, hips.position.y - floor.y);
        }

        private Vector3 HomePosition => model.parent ? model.parent.TransformPoint(basePosition) : basePosition;
        private Quaternion HomeRotation => model.parent ? model.parent.rotation * baseRotation : baseRotation;

        private void LateUpdate()
        {
            if (!model || !hips) { enabled = false; return; }
            age += Time.deltaTime;
            Vector3 home = HomePosition;
            Quaternion turn = HomeRotation;
            // Where the clip alone would have put the bones.
            Vector3 Clip(Transform bone) => home + turn * Vector3.Scale(model.InverseTransformPoint(bone.position), model.lossyScale);
            float low = Mathf.InverseLerp(standing * 0.85f, standing * 0.35f, Clip(hips).y - transform.position.y);
            laid = Mathf.MoveTowards(laid, Mathf.Max(laid, low), LayingRate * Time.deltaTime);
            if (low > 0f && Measure(Clip, out Vector3 point, out Vector3 normal, out float highest))
            {
                float follow = 1f - Mathf.Exp(-12f * Time.deltaTime);
                floor = Vector3.Lerp(floor, point, follow);
                up = Vector3.Slerp(up, normal, follow);
                lift = Mathf.Lerp(lift, highest, follow);
            }
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, up), laid);
            Vector3 root = transform.position, ground = Vector3.Lerp(root, floor + Vector3.up * lift, laid);
            model.SetPositionAndRotation(ground + tilt * (home - root), tilt * turn);

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool done = laid >= 1f && !animator.IsInTransition(0) && state.normalizedTime >= 1f;
            rest = done ? rest + Time.deltaTime : 0f;
            if (rest > RestSeconds || age > LongestFall) enabled = false;
        }

        /// <summary>The plane through the ground under the lying body, and how far steps stick out of that plane.</summary>
        private bool Measure(System.Func<Transform, Vector3> clip, out Vector3 point, out Vector3 normal, out float highest)
        {
            point = transform.position;
            normal = Vector3.up;
            highest = 0f;
            if (!ends[0] || !ends[1] || !ends[2]) return false;
            Vector3 head = clip(ends[0]), feet = (clip(ends[1]) + clip(ends[2])) * 0.5f, along = head - feet;
            along.y = 0f;
            if (along.magnitude < 0.5f) return false;
            Vector3 side = Vector3.Cross(Vector3.up, along.normalized);

            const int rows = 7;
            var hits = new Vector3[rows * 3];
            int count = 0;
            Vector3 middle;
            for (int i = 0; i < rows; i++)
                for (int j = -1; j <= 1; j++)
                {
                    Vector3 from = feet + along * (i / (rows - 1f)) + side * (HalfWidth * j);
                    from.y = transform.position.y + LargestStep;
                    if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 2f * LargestStep, Ground, QueryTriggerInteraction.Ignore) ||
                        hit.normal.y < 0.5f) continue;
                    // The top of a wall or a rail beside the stairs is not what the body lies on.
                    Vector3 step = hit.point - transform.position;
                    float rise = Mathf.Abs(step.y);
                    step.y = 0f;
                    if (rise > step.magnitude + 0.25f) continue;
                    hits[count++] = hit.point;
                }
            if (!Fit(hits, count, out middle, out float a, out float b)) return false;
            // Once more without what sticks far out of the first plane.
            int kept = 0;
            for (int i = 0; i < count; i++)
                if (Mathf.Abs(hits[i].y - (middle.y + a * (hits[i].x - middle.x) + b * (hits[i].z - middle.z))) < 0.3f)
                    hits[kept++] = hits[i];
            if (kept < count && !Fit(hits, count = kept, out middle, out a, out b)) return false;
            normal = new Vector3(-a, 1f, -b).normalized;
            if (Vector3.Angle(normal, Vector3.up) > SteepestTilt) { normal = Vector3.up; return false; }
            for (int i = 0; i < count; i++)
                highest = Mathf.Max(highest, hits[i].y - (middle.y + a * (hits[i].x - middle.x) + b * (hits[i].z - middle.z)));
            // On the edges of the steps, less the softness of a body.
            highest = Mathf.Clamp(highest - 0.02f, 0f, 0.2f);
            point.y = middle.y + a * (point.x - middle.x) + b * (point.z - middle.z);
            return true;
        }

        // Least squares of y = a x + b z + c, around the middle of the hits.
        private static bool Fit(Vector3[] hits, int count, out Vector3 middle, out float a, out float b)
        {
            middle = Vector3.zero;
            a = b = 0f;
            if (count < 7) return false;
            for (int i = 0; i < count; i++) middle += hits[i];
            middle /= count;
            float xx = 0f, zz = 0f, xz = 0f, xy = 0f, zy = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = hits[i] - middle;
                xx += d.x * d.x; zz += d.z * d.z; xz += d.x * d.z; xy += d.x * d.y; zy += d.z * d.y;
            }
            float det = xx * zz - xz * xz;
            if (det < 1e-4f) return false;
            a = (xy * zz - zy * xz) / det;
            b = (zy * xx - xy * xz) / det;
            return true;
        }
    }
}
