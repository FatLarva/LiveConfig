using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Field = FatLarva.LiveConfig.Tests.ValueTrackingTestConfig.Field;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class SerializedValueTests
    {
        private ValueTrackingTestConfig _config;
        private ValueTrackingTestConfig.ChangeSet _changes;
        private IDisposable _subscription;
        private int _notifications;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<ValueTrackingTestConfig>();
            _notifications = 0;
            _subscription = _config.Live.Subscribe(changes =>
            {
                _changes = changes;
                _notifications++;
            });
        }

        [TearDown]
        public void TearDown()
        {
            _subscription.Dispose();
            Object.DestroyImmediate(_config);
        }

        [UnityTest]
        public IEnumerator CurveKeysAndWrapModeChangeTheCurveField()
        {
            var curve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            yield return Edit("Falloff", property => property.animationCurveValue = curve, Field.Falloff);
            yield return Edit("Falloff", property =>
            {
                var current = property.animationCurveValue;
                current.postWrapMode = WrapMode.PingPong;
                property.animationCurveValue = current;
            }, Field.Falloff);
            Assert.That(_config.Falloff.postWrapMode, Is.EqualTo(WrapMode.PingPong));

            // A comparison triggered by editing another field must leave the unchanged curve clear.
            yield return Edit("Aim.Falloff", property => property.animationCurveValue = curve, Field.Aim);
        }

        [UnityTest]
        public IEnumerator GradientKeysAndModeChangeTheGradientField()
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.red, 0f), new GradientColorKey(Color.green, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.5f, 1f) });
            yield return Edit("Tint", property => property.gradientValue = gradient, Field.Tint);
            yield return Edit("Tint", property =>
            {
                var current = property.gradientValue;
                current.mode = GradientMode.Fixed;
                property.gradientValue = current;
            }, Field.Tint);
        }

        [UnityTest]
        public IEnumerator ClosedGenericStructPublishesOnlyItsChangedChild()
        {
            yield return Edit("Range.Max", property => property.floatValue = 7f, Field.Range);
            Assert.That(_changes.Range.HasChanged(ValueTrackingTestConfig.RangeField.Max), Is.True);
            Assert.That(_changes.Range.HasChanged(ValueTrackingTestConfig.RangeField.Min), Is.False);
        }

        [UnityTest]
        public IEnumerator AtomicStructTracksItsSerializedFieldsEvenWhenTheirLogicalNamesCollide()
        {
            yield return Edit("Atomic._value", property => property.intValue = 3, Field.Atomic);
            Assert.That(_config.Atomic.StoredValue, Is.EqualTo(3));
            yield return Edit("Atomic.Value", property => property.intValue = 4, Field.Atomic);
            Assert.That(_config.Atomic.Value, Is.EqualTo(4));
        }

        private IEnumerator Edit(string path, Action<SerializedProperty> modify, Field expected)
        {
            var before = _notifications;
            using (var serialized = new SerializedObject(_config))
            {
                using var property = serialized.FindProperty(path);
                Assert.That(property, Is.Not.Null, path);
                modify(property);
                Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True, path);
            }

            var deadline = EditorApplication.timeSinceStartup + 5;
            while (_notifications == before && EditorApplication.timeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(_notifications, Is.EqualTo(before + 1), path);
            foreach (Field field in Enum.GetValues(typeof(Field)))
            {
                Assert.That(_changes.HasChanged(field), Is.EqualTo(field == expected), field.ToString());
            }
        }
    }
}
