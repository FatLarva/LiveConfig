using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Field = FatLarva.LiveConfig.Tests.TrackingTestConfig.Field;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class ConfigTrackingTests
    {
        private TrackingTestConfig _config;
        private IDisposable _subscription;
        private TrackingTestConfig.ChangeSet _published;
        private TrackingTestConfig.ChangeSet _polled;
        private int _notifications;
        private string _assetPath;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<TrackingTestConfig>();
            _assetPath = null;
            _notifications = 0;
            _subscription = _config.Live.Subscribe(changes =>
            {
                _published = changes;
                _polled = _config.Live.Changes;
                _notifications++;
            });
        }

        [TearDown]
        public void TearDown()
        {
            _subscription?.Dispose();
            if (_assetPath != null && AssetDatabase.GetAssetPath(_config) == _assetPath)
            {
                Undo.ClearUndo(_config);
                Assert.That(AssetDatabase.DeleteAsset(_assetPath), Is.True);
            }
            else if (_config != null)
            {
                Object.DestroyImmediate(_config);
            }
        }

        [UnityTest]
        public IEnumerator InspectorEditReportsOnlyTheEditedInlineBranchAndItsChild()
        {
            var speedNotifications = 0;
            var siblingNotifications = 0;
            using var speed = _config.Live.Subscribe(TrackingTestConfig.ExpandedField.Speed, _ => speedNotifications++);
            using var sibling =
                _config.Live.Subscribe(TrackingTestConfig.ExpandedField.Other, _ => siblingNotifications++);
            var before = _notifications;
            Edit("Expanded.Speed", property => property.intValue = 12);
            yield return WaitForNextChange(before);

            Assert.That(_config.Expanded.Speed, Is.EqualTo(12));
            AssertOnlyRoot(Field.Expanded);
            Assert.That(_published.Expanded.HasChanged(TrackingTestConfig.ExpandedField.Speed), Is.True);
            Assert.That(_polled.Expanded.HasChanged(TrackingTestConfig.ExpandedField.Other), Is.False);
            Assert.That(speedNotifications, Is.EqualTo(1));
            Assert.That(siblingNotifications, Is.Zero);

            var observed = _config.Atomic;
            before = _notifications;
            observed.Speed = 13;
            _config.Live.RequestDiff();
            yield return WaitForNextChange(before);
            Assert.That(_config.Atomic, Is.SameAs(observed));
            AssertOnlyRoot(Field.Atomic);
            Assert.That(speedNotifications, Is.EqualTo(1));
            Assert.That(siblingNotifications, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ReplacingInlineObjectsAndCollectionsWithEqualValuesKeepsTheirFlagsClear()
        {
            var before = _notifications;
            _config.Expanded = new TestSettings { Speed = _config.Expanded.Speed, Other = _config.Expanded.Other };
            _config.Atomic = new TestSettings { Speed = _config.Atomic.Speed, Other = _config.Atomic.Other };
            _config.Delays = (float[])_config.Delays.Clone();
            _config.Weights = new List<float>(_config.Weights);
            // The unrelated edit proves a comparison ran for these replacements.
            _config.Pulse++;
            _config.Live.RequestDiff();
            yield return WaitForNextChange(before);
            AssertOnlyRoot(Field.Pulse);
        }

        [UnityTest]
        public IEnumerator ArraysAndListsReportEditsReorderingAndResizing()
        {
            yield return CheckCollection(Field.Delays, nameof(TrackingTestConfig.Delays));
            yield return CheckCollection(Field.Weights, nameof(TrackingTestConfig.Weights));
        }

        [UnityTest]
        public IEnumerator EditingSerializedDataInsideAListElementMarksTheList()
        {
            var before = _notifications;
            Edit("Stages.Array.data[0].Speed", property => property.intValue = 81);
            yield return WaitForNextChange(before);
            Assert.That(_config.Stages[0].Speed, Is.EqualTo(81));
            AssertOnlyRoot(Field.Stages);
        }

        [UnityTest]
        public IEnumerator UndoAndRedoOnAnAssetPublishEachRestoredValue()
        {
            _assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/LiveConfigTrackingTest.asset");
            AssetDatabase.CreateAsset(_config, _assetPath);
            Assert.That(AssetDatabase.GetAssetPath(_config), Is.EqualTo(_assetPath));

            var original = _config.Expanded.Speed;
            var before = _notifications;
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("LiveConfig test asset edit");
            using (var serialized = new SerializedObject(_config))
            {
                using var speed = serialized.FindProperty("Expanded.Speed");
                speed.intValue = original + 7;
                Assert.That(serialized.ApplyModifiedProperties(), Is.True);
            }

            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
            Undo.IncrementCurrentGroup();
            yield return WaitForNextChange(before);
            AssertSpeed(original + 7);

            before = _notifications;
            Undo.PerformUndo();
            yield return WaitForNextChange(before);
            AssertSpeed(original);

            before = _notifications;
            Undo.PerformRedo();
            yield return WaitForNextChange(before);
            AssertSpeed(original + 7);
        }

        private IEnumerator CheckCollection(Field field, string path)
        {
            var before = _notifications;
            Edit(path + ".Array.data[0]", property => property.floatValue = 9f);
            yield return WaitForNextChange(before);
            AssertOnlyRoot(field);

            before = _notifications;
            Edit(path, property => property.MoveArrayElement(0, 2));
            yield return WaitForNextChange(before);
            AssertOnlyRoot(field);

            before = _notifications;
            Edit(path, property => property.arraySize = 1);
            yield return WaitForNextChange(before);
            AssertOnlyRoot(field);
        }

        private void Edit(string path, Action<SerializedProperty> change)
        {
            using var serialized = new SerializedObject(_config);
            using var property = serialized.FindProperty(path);
            Assert.That(property, Is.Not.Null, path);
            change(property);
            Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True, path);
        }

        private IEnumerator WaitForNextChange(int before)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (_notifications == before && EditorApplication.timeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(_notifications, Is.EqualTo(before + 1), "Expected one LiveConfig notification.");
        }

        private void AssertOnlyRoot(Field expected)
        {
            foreach (Field field in Enum.GetValues(typeof(Field)))
            {
                Assert.That(_published.HasChanged(field), Is.EqualTo(field == expected), $"Subscription: {field}");
                Assert.That(_polled.HasChanged(field), Is.EqualTo(field == expected), $"Polling: {field}");
            }
        }

        private void AssertSpeed(int expected)
        {
            Assert.That(_config.Expanded.Speed, Is.EqualTo(expected));
            AssertOnlyRoot(Field.Expanded);
            Assert.That(_published.Expanded.HasChanged(TrackingTestConfig.ExpandedField.Speed), Is.True);
            Assert.That(_published.Expanded.HasChanged(TrackingTestConfig.ExpandedField.Other), Is.False);
        }
    }
}
