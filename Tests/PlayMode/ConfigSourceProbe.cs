using UnityEngine;

namespace FatLarva.LiveConfig.Tests
{
    public sealed partial class ConfigSourceProbe : MonoBehaviour
    {
        public TrackingTestConfig Primary;
        public TrackingTestConfig Optional;

        [TrackChange(nameof(Primary), nameof(TrackingTestConfig.Atomic))]
        internal TestSettings PrimarySettings;

        [TrackChange(nameof(Optional), nameof(TrackingTestConfig.Atomic))]
        internal TestSettings OptionalSettings;

        internal int PrimaryCalls
        {
            get;
            private set;
        }

        internal int OptionalCalls
        {
            get;
            private set;
        }

        internal int LastPrimaryPulse
        {
            get;
            private set;
        }

        private void OnEnable()
        {
            SetupLiveConfig();
        }

        private void OnDisable()
        {
            DisposeLiveConfig();
        }

        [TrackChange(nameof(Primary), nameof(TrackingTestConfig.Pulse))]
        private void OnPrimaryPulse(int value)
        {
            LastPrimaryPulse = value;
            PrimaryCalls++;
        }

        [TrackChange(nameof(Optional), nameof(TrackingTestConfig.Pulse))]
        private void OnOptionalPulse(int value)
        {
            OptionalCalls++;
        }
    }
}
