using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>
    /// Sandbox-only trigger that periodically damages any Health inside it but never takes it below
    /// <see cref="minimumHealth"/>, so it can be used repeatedly to test healing without killing the player.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class DamageZone : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damagePerTick = 10;
        [SerializeField, Min(0.1f)] private float tickInterval = 1f;
        [SerializeField, Min(1)] private int minimumHealth = 20;
        [SerializeField] private Color zoneColor = new(0.8f, 0.1f, 0.1f);

        private readonly Dictionary<Health, Collider> occupants = new();
        private readonly Dictionary<Health, float> nextTick = new();
        private readonly List<Health> scratch = new();
        private Collider zone;

        private void Awake()
        {
            zone = GetComponent<Collider>();
            zone.isTrigger = true;
            var block = new MaterialPropertyBlock();
            foreach (Renderer part in GetComponentsInChildren<Renderer>())
            {
                part.GetPropertyBlock(block);
                block.SetColor("_BaseColor", zoneColor);
                block.SetColor("_Color", zoneColor);
                part.SetPropertyBlock(block);
            }
        }

        private void OnDisable()
        {
            occupants.Clear();
            nextTick.Clear();
        }

        private void OnTriggerEnter(Collider other)
        {
            Health health = other.GetComponentInParent<Health>();
            if (!health || occupants.ContainsKey(health))
                return;

            occupants.Add(health, other);
            nextTick[health] = Time.time; // First tick happens on entry.
        }

        private void OnTriggerExit(Collider other)
        {
            Health health = other.GetComponentInParent<Health>();
            if (health)
                Remove(health);
        }

        private void Remove(Health health)
        {
            occupants.Remove(health);
            nextTick.Remove(health);
        }

        // Unity sends no OnTriggerExit when a collider is disabled or teleported, so confirm overlap.
        private bool StillInside(Health health, Collider body) =>
            health && health.isActiveAndEnabled && body && body.enabled && body.gameObject.activeInHierarchy &&
            zone.bounds.Intersects(body.bounds);

        private void Update()
        {
            if (occupants.Count == 0)
                return;

            scratch.Clear();
            scratch.AddRange(occupants.Keys);
            foreach (Health health in scratch)
            {
                if (!StillInside(health, occupants[health]))
                {
                    Remove(health);
                    continue;
                }

                if (Time.time < nextTick[health])
                    continue;

                nextTick[health] = Time.time + tickInterval;
                int amount = Mathf.Min(damagePerTick, health.Current - minimumHealth);
                if (amount > 0)
                    health.ApplyDamage(amount);
            }
        }
    }
}
