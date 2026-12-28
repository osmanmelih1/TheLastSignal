using UnityEngine;

namespace TheLastSignal.Config
{
    [CreateAssetMenu(menuName = "The Last Signal/Weapon")]
    public sealed class WeaponConfig : ScriptableObject
    {
        [SerializeField, Min(1)] private int damage = 25;
        [SerializeField, Min(0.01f)] private float shotInterval = 0.25f;
        [SerializeField, Min(0.1f)] private float range = 50f;
        [SerializeField] private LayerMask hitMask = Physics.DefaultRaycastLayers;

        [SerializeField, Min(0.1f)] private float reloadSeconds = 1.6f;

        public float ReloadSeconds => reloadSeconds;
        public int Damage => damage;
        public float ShotInterval => shotInterval;
        public float Range => range;
        public LayerMask HitMask => hitMask;
    }
}
