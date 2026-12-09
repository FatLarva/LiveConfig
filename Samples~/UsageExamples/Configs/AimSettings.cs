using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public sealed class AimSettings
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

#if UNITY_EDITOR
        internal void SetSpread(float spread)
        {
            _spread = Mathf.Max(0, spread);
        }
#endif
    }
}