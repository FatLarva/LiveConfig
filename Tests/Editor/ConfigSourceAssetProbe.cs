using UnityEngine;

namespace FatLarva.LiveConfig.Tests
{
    public sealed partial class ConfigSourceAssetProbe : ScriptableObject
    {
        public TrackingTestConfig Source;

        [TrackChange(nameof(Source), nameof(TrackingTestConfig.Pulse))]
        internal int CachedPulse;

        internal void StartListening()
        {
            SetupLiveConfig();
        }

        private void OnDisable()
        {
            DisposeLiveConfig();
        }
    }
}
