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

        // Each marked struct exposes its immediate children as typed change IDs.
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

        public int Damage => _damage;
        public AimSettings Aim => _aim;
        public ReloadSettings Reload => _reload;
        public IReadOnlyList<float> BurstDelays => _burstDelays ?? Array.Empty<float>();

#if UNITY_EDITOR
        public void SetAuthoringValues(int damage, float spread)
        {
            _damage = Mathf.Max(0, damage);
            _aim = new AimSettings(Mathf.Max(0, spread), _aim.Recoil);
        }
#endif
    }
}