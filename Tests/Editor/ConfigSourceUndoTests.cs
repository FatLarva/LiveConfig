using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class ConfigSourceUndoTests
    {
        [UnityTest]
        public IEnumerator UndoAndRedoOfAssetSourceAssignmentRefreshTheBoundField()
        {
            var owner = ScriptableObject.CreateInstance<ConfigSourceAssetProbe>();
            var first = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var second = ScriptableObject.CreateInstance<TrackingTestConfig>();
            var assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/LiveConfigRebindingTest.asset");
            try
            {
                AssetDatabase.CreateAsset(owner, assetPath);
                AssetDatabase.AddObjectToAsset(first, owner);
                AssetDatabase.AddObjectToAsset(second, owner);
                first.Pulse = 10;
                second.Pulse = 20;
                owner.Source = first;
                owner.StartListening();
                Assert.That(owner.CachedPulse, Is.EqualTo(first.Pulse));

                Undo.IncrementCurrentGroup();
                var group = Undo.GetCurrentGroup();
                using (var serialized = new SerializedObject(owner))
                {
                    using var property = serialized.FindProperty(nameof(owner.Source));
                    property.objectReferenceValue = second;
                    Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                }

                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(group);
                Undo.IncrementCurrentGroup();
                yield return WaitForPulse(owner, second.Pulse);

                Undo.PerformUndo();
                yield return WaitForPulse(owner, first.Pulse);
                Assert.That(owner.Source, Is.SameAs(first));

                Undo.PerformRedo();
                yield return WaitForPulse(owner, second.Pulse);
                Assert.That(owner.Source, Is.SameAs(second));
            }
            finally
            {
                Undo.ClearUndo(owner);
                if (AssetDatabase.GetAssetPath(owner) == assetPath)
                {
                    AssetDatabase.DeleteAsset(assetPath);
                }

                if (owner != null)
                {
                    Object.DestroyImmediate(owner);
                }

                if (first != null)
                {
                    Object.DestroyImmediate(first);
                }

                if (second != null)
                {
                    Object.DestroyImmediate(second);
                }
            }
        }

        private static IEnumerator WaitForPulse(ConfigSourceAssetProbe owner, int expected)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (owner.CachedPulse != expected && EditorApplication.timeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(owner.CachedPulse, Is.EqualTo(expected));
        }
    }
}
