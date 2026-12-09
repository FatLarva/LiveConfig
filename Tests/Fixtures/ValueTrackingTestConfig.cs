using System;
using UnityEngine;

namespace FatLarva.LiveConfig.Tests
{
    [Serializable]
    public struct TestInterval<T>
    {
        public T Min;
        public T Max;
    }

    [Serializable]
    public struct CurveTuning
    {
        public float Spread;
        public AnimationCurve Falloff;
    }

    [Serializable]
    public struct AmbiguousTuning
    {
        // Both serialized fields have the logical binding name Value.
        [SerializeField] private int _value;
        public int Value;

        public int StoredValue => _value;
    }

    [LiveConfigAttribute]
    public sealed partial class ValueTrackingTestConfig : ScriptableObject
    {
        public AnimationCurve Falloff = new AnimationCurve();
        public Gradient Tint = new Gradient();
        public CurveTuning Aim;
        [TrackChildren] public TestInterval<float> Range;
        public AmbiguousTuning Atomic;
    }
}
