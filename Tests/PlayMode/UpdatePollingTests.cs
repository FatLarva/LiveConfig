using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class UpdatePollingTests
    {
        [UnityTest]
        public IEnumerator UpdateSeesTheInspectorEditOnTheSubscriptionFrame()
        {
            var config = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var owner = new GameObject(nameof(LiveConfigFrameProbe));
            try
            {
                var probe = owner.AddComponent<LiveConfigFrameProbe>();
                probe.Config = config;
                var callbackFrame = -1;
                using var subscription = config.Live.Subscribe(TrackingTestConfig.ExpandedField.Speed,
                    _ => callbackFrame = Time.frameCount);
                using (var serialized = new SerializedObject(config))
                {
                    using var speed = serialized.FindProperty("Expanded.Speed");
                    speed.intValue = 17;
                    Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True);
                }

                var deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (probe.SeenCount == 0 && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                }

                Assert.That(probe.SeenCount, Is.EqualTo(1));
                Assert.That(probe.SeenFrame, Is.EqualTo(callbackFrame));
                Assert.That(probe.SawSibling, Is.False);
                yield return null;
                Assert.That(config.Live.HasChanged(TrackingTestConfig.ExpandedField.Speed), Is.False);
                Assert.That(probe.SeenCount, Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(config);
            }
        }
    }
}
