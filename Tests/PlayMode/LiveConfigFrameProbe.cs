using UnityEngine;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class LiveConfigFrameProbe : MonoBehaviour
    {
        public TrackingTestConfig Config { get; set; }
        public int SeenFrame { get; private set; } = -1;
        public int SeenCount { get; private set; }
        public bool SawSibling { get; private set; }

        private void Update()
        {
            if (Config == null || !Config.Live.HasChanged(TrackingTestConfig.ExpandedField.Speed))
            {
                return;
            }

            SeenFrame = Time.frameCount;
            SeenCount++;
            SawSibling = Config.Live.HasChanged(TrackingTestConfig.ExpandedField.Other);
        }
    }
}
