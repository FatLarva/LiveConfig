using System;
using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig.Tests
{
    [Serializable]
    public sealed class TestSettings
    {
        public int Speed = 3;
        public int Other = 4;
    }

    [LiveConfigAttribute]
    public sealed partial class TrackingTestConfig : ScriptableObject
    {
        public TestSettings Atomic = new TestSettings();
        [TrackChildren] public TestSettings Expanded = new TestSettings();
        public float[] Delays = { 1f, 2f, 3f };
        public List<float> Weights = new List<float> { 1f, 2f, 3f };
        public List<TestSettings> Stages = new List<TestSettings> { new TestSettings() };
        public int Pulse;
    }
}
