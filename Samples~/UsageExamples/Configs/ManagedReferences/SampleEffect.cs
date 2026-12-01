using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [Serializable]
    public abstract class SampleEffect
    {
        [SerializeField, Range(0, 1)] [Tooltip("Effect strength, from zero to full strength.")]
        private float _strength = 1;

        public float Strength => _strength;

        public abstract string Description
        {
            get;
        }
    }
}