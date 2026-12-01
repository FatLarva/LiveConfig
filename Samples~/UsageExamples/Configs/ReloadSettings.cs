using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public struct ReloadSettings
    {
        [SerializeField, Min(0), Tooltip("Reload duration in seconds.")]
        private float _durationSeconds;

        [SerializeField, Min(1), Tooltip("Number of rounds in one magazine.")]
        private int _magazineSize;

        public float DurationSeconds => _durationSeconds;
        public int MagazineSize => _magazineSize;

        public ReloadSettings(float durationSeconds, int magazineSize)
        {
            _durationSeconds = durationSeconds;
            _magazineSize = magazineSize;
        }
    }
}