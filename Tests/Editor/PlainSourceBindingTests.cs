using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class PlainSourceBindingTests
    {
        [Test]
        public void ExplicitSetupRefreshesTheSourceOfAPlainConsumer()
        {
            var first = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var second = ScriptableObject.CreateInstance<TrackingTestConfig>();
            try
            {
                using var consumer = new OptionalConfigConsumer();
                consumer.Use(first);
                Assert.That(consumer.Settings, Is.SameAs(first.Atomic));
                consumer.Use(null);
                Assert.That(consumer.Settings, Is.Null);
                consumer.Use(second);
                consumer.Use(second);
                Assert.That(consumer.Settings, Is.SameAs(second.Atomic));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }
    }

    internal sealed partial class OptionalConfigConsumer : IDisposable
    {
        private TrackingTestConfig _source;

        [TrackChange(nameof(_source), nameof(TrackingTestConfig.Atomic))]
        internal TestSettings Settings;

        public void Dispose()
        {
            DisposeLiveConfig();
        }

        internal void Use(TrackingTestConfig source)
        {
            _source = source;
            SetupLiveConfig();
        }
    }
}
