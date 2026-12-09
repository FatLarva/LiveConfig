using UnityEngine;

#if UNITY_EDITOR
using System;
#endif

namespace FatLarva.LiveConfig.Samples
{
    [ExecuteAlways]
    public sealed class SubscriptionExample : MonoBehaviour
    {
        [SerializeField] private SampleWeaponConfig _weaponConfig;

#if UNITY_EDITOR
        private IDisposable _allChanges;
        private IDisposable _damageChanges;
        private IDisposable _burstDelayChanges;
        private IDisposable _aimChanges;
        private IDisposable _kickChanges;
        private IDisposable _groupChanges;
        private IDisposable _aimGroupChanges;
        private SampleWeaponConfig.ChangeSet _lastChanges;

        public SampleWeaponConfig.ChangeSet LastChanges => _lastChanges;

        private void OnEnable()
        {
            ReleaseSubscriptions();
            if (_weaponConfig == null)
            {
                Debug.LogError("[LiveConfig Samples/Subscriptions] Assign the weapon config before enabling this component.", this);
                return;
            }

            var live = _weaponConfig.Live;
            _allChanges = live.Subscribe(OnAnyChange);
            _damageChanges = live.Subscribe(SampleWeaponConfig.Field.Damage, OnDamageChanged);
            _burstDelayChanges = live.Subscribe(SampleWeaponConfig.Field.BurstDelays, OnBurstDelaysChanged);
            _aimChanges = live.SubscribeAim(OnAimChanged);
            _kickChanges = live.Subscribe(SampleWeaponConfig.Aim_RecoilField.Kick, OnKickChanged);
            _groupChanges = live.Subscribe(OnStatsChanged,
                SampleWeaponConfig.Field.Damage, SampleWeaponConfig.Field.Reload);
            _aimGroupChanges = live.SubscribeAim(OnAimGroupChanged,
                SampleWeaponConfig.AimField.Spread, SampleWeaponConfig.AimField.Recoil);
        }

        private void OnDisable()
        {
            ReleaseSubscriptions();
        }

        private void ReleaseSubscriptions()
        {
            // These explicit handles belong to the manual-subscription API.
            // BindingExample shows generated ownership for attribute-based consumers.
            _allChanges?.Dispose();
            _damageChanges?.Dispose();
            _burstDelayChanges?.Dispose();
            _aimChanges?.Dispose();
            _kickChanges?.Dispose();
            _groupChanges?.Dispose();
            _aimGroupChanges?.Dispose();
            _allChanges = null;
            _damageChanges = null;
            _burstDelayChanges = null;
            _aimChanges = null;
            _kickChanges = null;
            _groupChanges = null;
            _aimGroupChanges = null;
        }

        private void OnAnyChange(SampleWeaponConfig.ChangeSet changes)
        {
            // A retained ChangeSet keeps its IDs after the current tick; it contains no field values.
            _lastChanges = changes;
            Debug.Log("[LiveConfig Samples/Subscriptions] Whole-config subscription received a change set.", this);
        }

        private void OnDamageChanged(SampleWeaponConfig.ChangeSet changes)
        {
            Debug.Log($"[LiveConfig Samples/Subscriptions] Damage = {_weaponConfig.Damage}.", this);
        }

        private void OnBurstDelaysChanged(SampleWeaponConfig.ChangeSet changes)
        {
            Debug.Log($"[LiveConfig Samples/Subscriptions] Burst delays (s): {string.Join(", ", _weaponConfig.BurstDelays)}", this);
        }

        private void OnAimChanged(ChangeSet<SampleWeaponConfig.AimField> changes)
        {
            foreach (var field in changes.GetChanges())
            {
                Debug.Log($"[LiveConfig Samples/Subscriptions] Branch change: Aim.{field}.", this);
            }
        }

        private void OnKickChanged(ChangeSet<SampleWeaponConfig.Aim_RecoilField> changes)
        {
            Debug.Log($"[LiveConfig Samples/Subscriptions] Nested leaf Aim.Recoil.Kick = {_weaponConfig.Aim.Recoil.Kick}.", this);
        }

        private void OnStatsChanged(SampleWeaponConfig.ChangeSet changes)
        {
            // The group callback runs once when either or both selected fields change in one batch.
            Debug.Log("[LiveConfig Samples/Subscriptions] Damage or Reload changed.", this);
        }

        private void OnAimGroupChanged(ChangeSet<SampleWeaponConfig.AimField> changes)
        {
            Debug.Log("[LiveConfig Samples/Subscriptions] Aim.Spread or Aim.Recoil changed.", this);
        }
#endif
    }
}