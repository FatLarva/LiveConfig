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

        public int Damage => _damage;
        public AimSettings Aim => _aim;
        public ReloadSettings Reload => _reload;

        // A serialized auto-property uses its property name in generated IDs and binding paths.
        [field: SerializeField, Min(0), Tooltip("Projectile speed in metres per second.")]
        public float ProjectileSpeed
        {
            get;
            private set;
        } = 40;
    }
}
