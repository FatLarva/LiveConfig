using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public sealed class BurstEffect : SampleEffect
    {
        [SerializeField, Min(1)] private int _count = 3;

        [SerializeField, Min(0)] [Tooltip("Delay between bursts, in seconds.")]
        private float _intervalSeconds = 0.1f;

        public int Count => _count;
        public float IntervalSeconds => _intervalSeconds;
        public override string Description => $"Burst: {Count} pulses, {IntervalSeconds:0.##} s apart";
    }
}