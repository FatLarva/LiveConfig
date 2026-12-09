using System;
using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [CreateAssetMenu(menuName = "LiveConfig Samples/Weapon Config")]
    [LiveConfigAttribute]
    public sealed partial class SampleWeaponConfig : ScriptableObject
    {
        [SerializeField, Min(0), Tooltip("Damage dealt by one hit.")]
        private int _damage = 20;

        // TrackChildren exposes Spread and Recoil inside this inline class.
        [SerializeField, TrackChildren] private AimSettings _aim = new AimSettings(2, new RecoilSettings(1.5f, 0.25f));

        // Without TrackChildren, any serialized member change reports only Reload.
        [SerializeField] private ReloadSettings _reload = new ReloadSettings(1.8f, 30);

        // A serialized auto-property uses its property name in generated IDs and binding paths.
        [field: SerializeField, Min(0), Tooltip("Projectile speed in metres per second.")]
        public float ProjectileSpeed
        {
            get;
            private set;
        } = 40;

        [SerializeField, Tooltip("Time between successive shots in a burst, in seconds.")]
        private float[] _burstDelays = { 0.1f, 0.16f, 0.25f };

        [SerializeField, Tooltip("Selectable numbers of shots per burst.")]
        private List<int> _burstSizes = new List<int> { 2, 3, 5 };

        public int Damage => _damage;
        public AimSettings Aim => _aim;
        public ReloadSettings Reload => _reload;
        public IReadOnlyList<float> BurstDelays => _burstDelays ?? Array.Empty<float>();
        public IReadOnlyList<int> BurstSizes => _burstSizes;

#if UNITY_EDITOR
        public void SetAuthoringValues(int damage, float spread)
        {
            _damage = Mathf.Max(0, damage);
            _aim.SetSpread(spread);
        }
#endif
    }
}