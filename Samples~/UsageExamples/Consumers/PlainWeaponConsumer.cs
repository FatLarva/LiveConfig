using System;

namespace FatLarva.LiveConfig.Samples
{
    public sealed partial class PlainWeaponConsumer : IDisposable
    {
        private readonly SampleWeaponConfig _weaponConfig;
        private readonly Action<string> _reportChange;

        [TrackChange(nameof(_weaponConfig), "Damage")]
        private int _damage;

        [TrackChange(nameof(_weaponConfig), "Aim.Spread")]
        private float _spread;

        public int Damage => _damage;
        public float Spread => _spread;

        public PlainWeaponConsumer(SampleWeaponConfig weaponConfig, Action<string> reportChange)
        {
            if (weaponConfig == null)
            {
                throw new ArgumentNullException(nameof(weaponConfig));
            }

            _weaponConfig = weaponConfig;
            _reportChange = reportChange ?? throw new ArgumentNullException(nameof(reportChange));
            _damage = weaponConfig.Damage;
            _spread = weaponConfig.Aim.Spread;
#if UNITY_EDITOR
            // A plain C# owner supplies initialization and teardown instead of Unity callbacks.
            SetupLiveConfig();
#endif
        }

        public void Dispose()
        {
#if UNITY_EDITOR
            DisposeLiveConfig();
#endif
        }

#if UNITY_EDITOR
        [TrackChange(nameof(_weaponConfig), "Damage")]
        private void OnDamageChanged(int damage)
        {
            _reportChange($"Damage = {damage}; cached spread = {_spread} degrees.");
        }

        [TrackChange(nameof(_weaponConfig), "Aim.Spread")]
        private void OnSpreadChanged(float spread)
        {
            _reportChange($"Spread = {spread} degrees; cached damage = {_damage}.");
        }
#endif
    }
}