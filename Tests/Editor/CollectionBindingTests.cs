using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class CollectionBindingTests
    {
        [UnityTest]
        public IEnumerator ReadOnlyFieldsAndCallbacksReceiveOriginalCollectionsAcrossAssemblies()
        {
            var config = ScriptableObject.CreateInstance<TrackingTestConfig>();
            try
            {
                using var consumer = new CollectionConsumer(config);
                Assert.That(consumer.Delays, Is.SameAs(config.Delays));
                Assert.That(consumer.ExactDelays, Is.SameAs(config.Delays));
                Assert.That(consumer.Weights, Is.SameAs(config.Weights));
                Assert.That(consumer.CallbackCount, Is.Zero);

                config.Delays = new[] { 4f };
                config.Weights = new List<float> { 5f, 6f };
                config.Live.RequestDiff();

                var deadline = EditorApplication.timeSinceStartup + 5;
                while (consumer.CallbackCount < 3 && EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(consumer.CallbackCount, Is.EqualTo(3));
                Assert.That(consumer.DelaysFromCallback, Is.SameAs(config.Delays));
                Assert.That(consumer.WeightsFromCallback, Is.SameAs(config.Weights));
                Assert.That(consumer.ExactWeightsFromCallback, Is.SameAs(config.Weights));
                Assert.That(consumer.FieldsWereCurrentInEveryCallback, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }
    }

    internal sealed partial class CollectionConsumer : IDisposable
    {
        private readonly TrackingTestConfig _config;

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Delays))]
        internal IReadOnlyList<float> Delays;

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Delays))]
        internal float[] ExactDelays;

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Weights))]
        internal IReadOnlyList<float> Weights;

        internal IReadOnlyList<float> DelaysFromCallback { get; private set; }
        internal IReadOnlyList<float> WeightsFromCallback { get; private set; }
        internal List<float> ExactWeightsFromCallback { get; private set; }
        internal int CallbackCount { get; private set; }
        internal bool FieldsWereCurrentInEveryCallback { get; private set; } = true;

        internal CollectionConsumer(TrackingTestConfig config)
        {
            _config = config;
            SetupLiveConfig();
        }

        public void Dispose()
        {
            DisposeLiveConfig();
        }

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Delays))]
        private void OnDelaysChanged(IReadOnlyList<float> delays)
        {
            DelaysFromCallback = delays;
            RecordCallback();
        }

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Weights))]
        private void OnWeightsChanged(IReadOnlyList<float> weights)
        {
            WeightsFromCallback = weights;
            RecordCallback();
        }

        [TrackChange(nameof(_config), nameof(TrackingTestConfig.Weights))]
        private void OnWeightsChanged(List<float> weights)
        {
            ExactWeightsFromCallback = weights;
            RecordCallback();
        }

        private void RecordCallback()
        {
            CallbackCount++;
            FieldsWereCurrentInEveryCallback &= ReferenceEquals(Delays, _config.Delays) &&
                                                ReferenceEquals(ExactDelays, _config.Delays) &&
                                                ReferenceEquals(Weights, _config.Weights);
        }
    }
}
