using UnityEditor;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [CustomEditor(typeof(SampleManagedReferenceConfig))]
    [CanEditMultipleObjects]
    public sealed class ManagedReferenceConfigEditor : UnityEditor.Editor
    {
        private static readonly string[] EffectTypes = { "None", "Burst", "Pulse" };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            }

            using var effect = serializedObject.FindProperty("_effect");
            EditorGUI.showMixedValue = effect.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var selectedType = EditorGUILayout.Popup("Effect type", EffectTypeIndex(effect), EffectTypes);
            var replaceEffect = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = false;
            if (replaceEffect)
            {
                ReplaceEffect(selectedType);
                Repaint();
                return;
            }

            EditorGUILayout.PropertyField(effect, new GUIContent("Effect"), true);
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_sequence"), true);
            if (GUILayout.Button("Use Burst + Pulse sequence"))
            {
                SetCollectionPreset("_sequence");
                Repaint();
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_alternatives"), true);
            if (GUILayout.Button("Use Burst + Pulse alternatives"))
            {
                SetCollectionPreset("_alternatives");
                Repaint();
                return;
            }

            // Applying serialized edits supplies Undo and Unity's normal change notifications.
            serializedObject.ApplyModifiedProperties();
        }

        private static int EffectTypeIndex(SerializedProperty property)
        {
            if (property.hasMultipleDifferentValues)
            {
                return -1;
            }

            return property.managedReferenceValue switch
            {
                null => 0,
                BurstEffect => 1,
                PulseEffect => 2,
                _ => -1
            };
        }

        private static SampleEffect CreateEffect(int index)
        {
            return index switch
            {
                1 => new BurstEffect(),
                2 => new PulseEffect(),
                _ => null
            };
        }

        private void ReplaceEffect(int index)
        {
            serializedObject.ApplyModifiedProperties();
            foreach (var selectedTarget in targets)
            {
                using var data = new SerializedObject(selectedTarget);
                using var property = data.FindProperty("_effect");
                // Each host receives its own graph, including when several configs are selected.
                property.managedReferenceValue = CreateEffect(index);
                data.ApplyModifiedProperties();
            }

            serializedObject.Update();
        }

        private void SetCollectionPreset(string path)
        {
            serializedObject.ApplyModifiedProperties();
            foreach (var selectedTarget in targets)
            {
                using var data = new SerializedObject(selectedTarget);
                using var property = data.FindProperty(path);
                property.arraySize = 2;
                using var first = property.GetArrayElementAtIndex(0);
                first.managedReferenceValue = new BurstEffect();
                using var second = property.GetArrayElementAtIndex(1);
                second.managedReferenceValue = new PulseEffect();
                data.ApplyModifiedProperties();
            }

            serializedObject.Update();
        }
    }
}