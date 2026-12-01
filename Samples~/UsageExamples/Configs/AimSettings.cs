using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public struct AimSettings
    {
        [SerializeField, Min(0), Tooltip("Aim spread in degrees.")]
        private float _spread;

        [SerializeField, TrackChildren] private RecoilSettings _recoil;

        public float Spread => _spread;
        public RecoilSettings Recoil => _recoil;

        public AimSettings(float spread, RecoilSettings recoil)
        {
            _spread = spread;
            _recoil = recoil;
        }
    }
}