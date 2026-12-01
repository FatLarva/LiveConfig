using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [ExecuteAlways]
    public sealed class PlainConsumerExample : MonoBehaviour
    {
        [SerializeField] private SampleWeaponConfig _weaponConfig;
        private PlainWeaponConsumer _consumer;

        public int Damage => _consumer?.Damage ?? 0;
        public float Spread => _consumer?.Spread ?? 0;

        private void OnEnable()
        {
            if (_weaponConfig == null)
            {
                Debug.LogWarning("[LiveConfig Samples/Plain C#] Assign a Weapon Config before enabling.", this);
                return;
            }

            _consumer = new PlainWeaponConsumer(_weaponConfig, ReportChange);
        }

        private void OnDisable()
        {
            _consumer?.Dispose();
            _consumer = null;
        }

        private void ReportChange(string message)
        {
            Debug.Log($"[LiveConfig Samples/Plain C#] {message}", this);
        }
    }
}