using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class ConfigSourceRebindingTests
    {
        [UnityTest]
        public IEnumerator InspectorReplacesAndClearsOneSourceWhileTheOtherKeepsReceivingChanges()
        {
            var first = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var second = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var optional = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var owner = new GameObject(nameof(ConfigSourceProbe));
            try
            {
                owner.SetActive(false);
                var probe = owner.AddComponent<ConfigSourceProbe>();
                owner.SetActive(true);
                Assert.That(probe.PrimarySettings, Is.Null);
                Assert.That(probe.OptionalSettings, Is.Null);

                SetSource(probe, nameof(probe.Primary), first);
                yield return WaitFor(() => probe.PrimarySettings == first.Atomic, "attach first source");
                SetSource(probe, nameof(probe.Optional), optional);
                yield return WaitFor(() => probe.OptionalSettings == optional.Atomic, "attach optional source");
                SetSource(probe, nameof(probe.Primary), second);
                yield return WaitFor(() => probe.PrimarySettings == second.Atomic, "replace primary source");
                Assert.That(probe.PrimaryCalls, Is.Zero);
                Assert.That(probe.OptionalCalls, Is.Zero);

                PublishPulse(first, 11);
                PublishPulse(second, 12);
                PublishPulse(optional, 21);
                yield return WaitFor(() => probe.OptionalCalls == 1, "publish changes after replacement");
                Assert.That(probe.PrimaryCalls, Is.EqualTo(1));
                Assert.That(probe.LastPrimaryPulse, Is.EqualTo(12));

                SetSource(probe, nameof(probe.Primary), null);
                yield return WaitFor(() => probe.PrimarySettings == null, "clear disconnected field");
                Assert.That(probe.OptionalSettings, Is.SameAs(optional.Atomic));
                PublishPulse(second, 13);
                PublishPulse(optional, 22);
                yield return WaitFor(() => probe.OptionalCalls == 2, "publish with one missing source");
                Assert.That(probe.PrimaryCalls, Is.EqualTo(1));

                probe.enabled = false;
                SetSource(probe, nameof(probe.Primary), first);
                var delivered = false;
                using var witness = optional.Live.Subscribe(TrackingTestConfig.Field.Pulse, _ => delivered = true);
                PublishPulse(first, 14);
                PublishPulse(optional, 23);
                yield return WaitFor(() => delivered, "publish after consumer disposal");
                Assert.That(probe.PrimarySettings, Is.Null);
                Assert.That(probe.PrimaryCalls, Is.EqualTo(1));
                Assert.That(probe.OptionalCalls, Is.EqualTo(2));

                probe.enabled = true;
                Assert.That(probe.PrimarySettings, Is.SameAs(first.Atomic));
                Assert.That(probe.OptionalSettings, Is.SameAs(optional.Atomic));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(first);
                Object.Destroy(second);
                Object.Destroy(optional);
            }
        }

        private static void SetSource(ConfigSourceProbe probe, string field, TrackingTestConfig value)
        {
            using var serialized = new SerializedObject(probe);
            using var property = serialized.FindProperty(field);
            property.objectReferenceValue = value;
            Assert.That(serialized.ApplyModifiedProperties(), Is.True);
        }

        private static void PublishPulse(TrackingTestConfig config, int value)
        {
            config.Pulse = value;
            config.Live.RequestDiff();
        }

        private static IEnumerator WaitFor(Func<bool> condition, string operation)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, operation);
        }
    }
}
