using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public struct RecoilSettings
    {
        [SerializeField, Min(0), Tooltip("Recoil kick in degrees.")]
        private float _kick;

        [SerializeField, Min(0), Tooltip("Time to recover from recoil, in seconds.")]
        private float _recoverySeconds;

        public float Kick => _kick;
        public float RecoverySeconds => _recoverySeconds;

        public RecoilSettings(float kick, float recoverySeconds)
        {
            _kick = kick;
            _recoverySeconds = recoverySeconds;
        }
    }
}