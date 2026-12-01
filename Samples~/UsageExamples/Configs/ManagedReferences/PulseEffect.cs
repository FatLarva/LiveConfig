using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public sealed class PulseEffect : SampleEffect
    {
        [SerializeField, Min(0)] [Tooltip("Total duration, in seconds.")]
        private float _durationSeconds = 2;

        [SerializeField, Min(0)] [Tooltip("Pulses per second, in hertz.")]
        private float _frequencyHz = 4;

        public float DurationSeconds => _durationSeconds;
        public float FrequencyHz => _frequencyHz;
        public override string Description => $"Pulse: {FrequencyHz:0.##} Hz for {DurationSeconds:0.##} s";
    }
}