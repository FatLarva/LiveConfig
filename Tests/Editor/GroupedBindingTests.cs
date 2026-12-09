using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class GroupedBindingTests
    {
        [UnityTest]
        public IEnumerator AParameterlessCallbackRunsOnceForAnyMatchingChangeAfterFieldBindings()
        {
            var config = ScriptableObject.CreateInstance<TrackingTestConfig>();
            try
            {
                using var consumer = new GroupedConsumer(config);
                using var subscription = config.Live.Subscribe(_ => consumer.Published++);
                Assert.That(consumer.GroupCalls, Is.Zero);

                config.Pulse++;
                config.Expanded.Speed++;
                config.Live.RequestDiff();
                yield return WaitForPublication(consumer, 1);
                Assert.That(consumer.GroupCalls, Is.EqualTo(1));
                Assert.That(consumer.PulseCalls, Is.EqualTo(1));
                Assert.That(consumer.PulseDuringCallback, Is.EqualTo(config.Pulse));

                config.Atomic.Speed++;
                config.Live.RequestDiff();
                yield return WaitForPublication(consumer, 2);
                Assert.That(consumer.GroupCalls, Is.EqualTo(1));
                Assert.That(consumer.PulseCalls, Is.EqualTo(1));

                config.Expanded.Speed++;
                config.Live.RequestDiff();
                yield return WaitForPublication(consumer, 3);
                Assert.That(consumer.GroupCalls, Is.EqualTo(2));
                Assert.That(consumer.PulseCalls, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        private static IEnumerator WaitForPublication(GroupedConsumer consumer, int count)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (consumer.Published < count && EditorApplication.timeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(consumer.Published, Is.EqualTo(count));
        }
    }

    internal sealed partial class GroupedConsumer : IDisposable
    {
        private readonly TrackingTestConfig _config;

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Pulse))]
        private int _pulse;

        internal int Published;
        internal int GroupCalls;
        internal int PulseCalls;
        internal int PulseDuringCallback;

        internal GroupedConsumer(TrackingTestConfig config)
        {
            _config = config;
            SetupLiveConfig();
        }

        public void Dispose()
        {
            DisposeLiveConfig();
        }

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Pulse), "Expanded.Speed", "Expanded.Speed")]
        private void Refresh()
        {
            GroupCalls++;
            PulseDuringCallback = _pulse;
        }

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Pulse))]
        private void RefreshPulse()
        {
            PulseCalls++;
        }
    }
}
