using UnityEngine;

#if UNITY_EDITOR
using System.Text;
#endif

namespace FatLarva.LiveConfig.Samples
{
    public sealed class PollingExample : MonoBehaviour
    {
        [SerializeField] private SampleWeaponConfig _weaponConfig;

        private int _damage;
        private float _spread;
        private float _recoilKick;
        private ReloadSettings _reload;

        public int Damage => _damage;
        public float Spread => _spread;
        public float RecoilKick => _recoilKick;
        public ReloadSettings Reload => _reload;

        private void OnEnable()
        {
            if (_weaponConfig == null)
            {
                Debug.LogError("[LiveConfig Samples/Polling] Assign the weapon config before enabling this component.",
                    this);
                return;
            }

            // Initial values are ordinary reads, including in a Player build.
            _damage = _weaponConfig.Damage;
            _spread = _weaponConfig.Aim.Spread;
            _recoilKick = _weaponConfig.Aim.Recoil.Kick;
            _reload = _weaponConfig.Reload;
        }

#if UNITY_EDITOR
        private void Update()
        {
            if (_weaponConfig == null)
            {
                return;
            }

            var live = _weaponConfig.Live;
            if (!live.HasChanges)
            {
                return;
            }

            // Polling has no subscription, setup, disposal, or consuming read.
            var changes = live.Changes;
            if (live.HasChanged(SampleWeaponConfig.Field.Damage))
            {
                _damage = _weaponConfig.Damage;
            }

            if (live.HasChanged(SampleWeaponConfig.AimField.Spread))
            {
                _spread = _weaponConfig.Aim.Spread;
            }

            if (changes.Aim_Recoil.HasChanged(SampleWeaponConfig.Aim_RecoilField.Kick))
            {
                _recoilKick = _weaponConfig.Aim.Recoil.Kick;
            }

            // Reload has no TrackChildren: either serialized member changes this one flag.
            if (changes.HasChanged(SampleWeaponConfig.Field.Reload))
            {
                _reload = _weaponConfig.Reload;
            }

            var message = new StringBuilder("[LiveConfig Samples/Polling] Root IDs:");
            foreach (var field in live.GetChanges())
            {
                message.Append(' ').Append(field);
            }

            if (live.HasChanged(SampleWeaponConfig.Field.BurstDelays))
            {
                message.Append("; burst delays (s): ").Append(string.Join(", ", _weaponConfig.BurstDelays));
            }

            if (changes.HasChanged(SampleWeaponConfig.Field.Aim))
            {
                message.Append("; Aim IDs:");
                foreach (var field in changes.Aim.GetChanges())
                {
                    message.Append(' ').Append(field);
                }
            }

            message.Append($"; damage={_damage}, spread={_spread}, kick={_recoilKick}, " +
                           $"reload={_reload.DurationSeconds}s/{_reload.MagazineSize} rounds");
            Debug.Log(message.ToString(), this);
        }
#endif
    }
}