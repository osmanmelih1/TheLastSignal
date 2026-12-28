using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// Hits what the crosshair covers first, then everything else in the arc. A target counts only when it is the first
    /// physical contact along the ray towards it, so walls, doors and cover protect it.
    /// </summary>
    internal sealed class MeleeSweep
    {
        // Like shots and NPC strikes: every solid blocks except the invisible no-stand caps on Ignore Raycast.
        private const int Solids = Physics.DefaultRaycastLayers;
        private Collider[] candidates = new Collider[16];
        private RaycastHit[] contacts = new RaycastHit[8];
        private readonly HashSet<IDamageable> struck = new();

        /// <param name="aim">Direction to the crosshair, pitch included. The arc itself is horizontal.</param>
        /// <param name="wall">What the blade met under the crosshair when it hurt nobody. No collider: it cut the air.</param>
        internal void Strike(Transform owner, Vector3 origin, Vector3 aim, float reach, float angle,
            int damage, Action<RaycastHit, bool> impact, out RaycastHit wall)
        {
            struck.Clear();
            wall = default;
            Vector3 forward = Vector3.ProjectOnPlane(aim, Vector3.up).normalized;
            // A ray cannot see a wall containing its origin. Fail closed if the torso clips into a solid.
            int nearby = Overlap(origin, 0.01f);
            for (int i = 0; i < nearby; i++)
                if (!candidates[i].transform.IsChildOf(owner))
                    return;

            if (FirstContact(owner, origin, aim, reach, out RaycastHit aimed) &&
                aimed.collider.GetComponentInParent<IDamageable>() is { } first)
                Damage(first, aimed);

            float minDot = Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad);
            int count = Overlap(origin, reach);
            for (int i = 0; i < count; i++)
            {
                Collider part = candidates[i];
                if (!part || !part.enabled || part.transform.IsChildOf(owner)) continue;
                IDamageable target = part.GetComponentInParent<IDamageable>();
                if (target == null || struck.Contains(target)) continue;

                // ClosestPoint handles the NPC capsules and child hitboxes. Non-convex meshes need a ray to bounds.
                Vector3 point = part is MeshCollider mesh && !mesh.convex
                    ? part.bounds.center : part.ClosestPoint(origin);
                Vector3 offset = point - origin;
                Vector3 horizontal = Vector3.ProjectOnPlane(offset, Vector3.up);
                if (horizontal.sqrMagnitude < 0.000001f || Vector3.Dot(forward, horizontal.normalized) < minDot)
                    continue;
                if (!FirstContact(owner, origin, offset.normalized, reach, out RaycastHit hit) ||
                    hit.collider.GetComponentInParent<IDamageable>() != target)
                    continue;

                Damage(target, hit);
            }
            if (struck.Count == 0) wall = aimed;

            // Recorded only after visibility succeeds: another collider may be visible past partial cover.
            void Damage(IDamageable target, RaycastHit hit)
            {
                Health health = target as Health;
                if ((health && (health.IsDead || !health.isActiveAndEnabled)) || !struck.Add(target)) return;
                bool applied = health ? health.ApplyDamageFrom(damage, owner.position) : target.ApplyDamage(damage);
                if (applied) impact?.Invoke(hit, health && health.IsDead);
            }
        }

        private int Overlap(Vector3 origin, float radius)
        {
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(origin, radius, candidates, Solids,
                       QueryTriggerInteraction.Ignore)) == candidates.Length)
                Array.Resize(ref candidates, candidates.Length * 2);
            return count;
        }

        private bool FirstContact(Transform owner, Vector3 origin, Vector3 direction, float reach, out RaycastHit first)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(origin, direction, contacts, reach, Solids,
                       QueryTriggerInteraction.Ignore)) == contacts.Length)
                Array.Resize(ref contacts, contacts.Length * 2);

            first = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = contacts[i];
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(owner)) continue;
                nearest = hit.distance;
                first = hit;
            }
            return first.collider;
        }
    }
}
