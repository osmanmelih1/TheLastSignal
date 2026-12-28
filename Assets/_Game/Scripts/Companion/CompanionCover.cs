using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Companion
{
    /// <summary>Optional authored foot position, with a real, explicit threat eye for the sight test.</summary>
    [DisallowMultipleComponent]
    public sealed class CompanionCover : MonoBehaviour
    {
        [SerializeField] private Transform threatEye = null;
        [Tooltip("Only solid scenery layers. Exclude actors, triggers and projectiles.")]
        [SerializeField] private LayerMask opaque = 1 << 8;
        [SerializeField, Range(0.5f, 1.5f)] private float crouchEye = 1.1f;

        internal static readonly List<CompanionCover> Active = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Active.Clear();

        private void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
        }

        private void OnDisable() => Active.Remove(this);

        internal bool Occluded(Vector3 feet)
        {
            if (!threatEye || !threatEye.gameObject.activeInHierarchy ||
                threatEye.gameObject.scene != gameObject.scene) return false;
            Vector3 eyes = feet + Vector3.up * crouchEye;
            return Physics.Linecast(threatEye.position, eyes, out RaycastHit wall, opaque,
                       QueryTriggerInteraction.Ignore) && wall.collider.gameObject.scene == gameObject.scene &&
                   !wall.transform.IsChildOf(threatEye.root) && (wall.point - eyes).sqrMagnitude > 0.015f;
        }
    }
}
