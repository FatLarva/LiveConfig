using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

namespace FatLarva.LiveConfig
{
    public sealed class ManagedReferenceSnapshot : IEquatable<ManagedReferenceSnapshot>
    {
        private readonly List<PropertyValue> _values;

        private readonly struct PropertyValue : IEquatable<PropertyValue>
        {
            private readonly string _name;
            private readonly int _depth;
            private readonly SerializedPropertyType _type;
            private readonly object _value;

            internal PropertyValue(string name, int depth, SerializedPropertyType type, object value)
            {
                _name = name;
                _depth = depth;
                _type = type;
                _value = value;
            }

            public bool Equals(PropertyValue other)
            {
                return _depth == other._depth && _type == other._type && _name == other._name &&
                       object.Equals(_value, other._value);
            }

            public override bool Equals(object obj)
            {
                return obj is PropertyValue other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(_name, _depth, _type, _value);
            }
        }

        private sealed class ReferenceValue : IEquatable<ReferenceValue>
        {
            private readonly long _id;
            private readonly string _type;
            private readonly object _instance;

            internal ReferenceValue(long id, string type, object instance)
            {
                _id = id;
                _type = type;
                _instance = instance;
            }

            public bool Equals(ReferenceValue other)
            {
                return other != null && _id == other._id && _type == other._type &&
                       ReferenceEquals(_instance, other._instance);
            }

            public override bool Equals(object obj)
            {
                return obj is ReferenceValue other && Equals(other);
            }

            public override int GetHashCode()
            {
                var identityHash = _instance == null ? 0 : RuntimeHelpers.GetHashCode(_instance);
                return HashCode.Combine(_id, _type, identityHash);
            }
        }

        private sealed class CurveValue : IEquatable<CurveValue>
        {
            private readonly Keyframe[] _keys;
            private readonly WrapMode _preWrap;
            private readonly WrapMode _postWrap;

            internal CurveValue(AnimationCurve curve)
            {
                _keys = curve.keys;
                _preWrap = curve.preWrapMode;
                _postWrap = curve.postWrapMode;
            }

            public bool Equals(CurveValue other)
            {
                return other != null && _preWrap == other._preWrap && _postWrap == other._postWrap &&
                       SameValues(_keys, other._keys);
            }

            public override bool Equals(object obj)
            {
                return obj is CurveValue other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(_preWrap, _postWrap, HashValues(_keys));
            }
        }

        private sealed class GradientValue : IEquatable<GradientValue>
        {
            private readonly GradientColorKey[] _colors;
            private readonly GradientAlphaKey[] _alphas;
            private readonly GradientMode _mode;
            private readonly ColorSpace _colorSpace;

            internal GradientValue(Gradient gradient)
            {
                _colors = gradient.colorKeys;
                _alphas = gradient.alphaKeys;
                _mode = gradient.mode;
                _colorSpace = gradient.colorSpace;
            }

            public bool Equals(GradientValue other)
            {
                return other != null && _mode == other._mode && _colorSpace == other._colorSpace &&
                       SameValues(_colors, other._colors) && SameValues(_alphas, other._alphas);
            }

            public override bool Equals(object obj)
            {
                return obj is GradientValue other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(_mode, _colorSpace, HashValues(_colors), HashValues(_alphas));
            }
        }

        private ManagedReferenceSnapshot(List<PropertyValue> values)
        {
            _values = values;
        }

        public static ManagedReferenceSnapshot Capture(SerializedObject source, string path)
        {
            return Capture(source, path, false);
        }

        public static ManagedReferenceSnapshot Capture(SerializedObject source, string path, bool allowMissing)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            using var property = source.FindProperty(path);
            if (property == null)
            {
                if (allowMissing)
                {
                    return null;
                }

                throw new InvalidOperationException($"LiveConfig could not find serialized property '{path}'.");
            }

            var values = new List<PropertyValue>();
            var visitedReferences = new HashSet<long>();
            CaptureTree(property, property.depth, values, visitedReferences);
            return new ManagedReferenceSnapshot(values);
        }

        public bool Equals(ManagedReferenceSnapshot other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            return other != null && SameValues(_values, other._values);
        }

        public override bool Equals(object obj)
        {
            return obj is ManagedReferenceSnapshot other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashValues(_values);
        }

        private static void CaptureTree(
            SerializedProperty property,
            int rootDepth,
            List<PropertyValue> values,
            HashSet<long> visitedReferences
        )
        {
            var startDepth = property.depth;
            bool enterChildren;
            do
            {
                var propertyType = property.propertyType;
                var depth = property.depth - rootDepth;
                if (propertyType == SerializedPropertyType.Generic && property.isArray)
                {
                    var count = property.arraySize;
                    values.Add(new PropertyValue(property.name, depth, propertyType, count));
                    // Native Next can skip managed-reference array elements. Read their serialized order explicitly.
                    for (var index = 0; index < count; index++)
                    {
                        using var item = property.GetArrayElementAtIndex(index);
                        CaptureTree(item, rootDepth, values, visitedReferences);
                    }

                    enterChildren = false;
                }
                else if (propertyType == SerializedPropertyType.ManagedReference)
                {
                    var id = property.managedReferenceId;
                    var value = new ReferenceValue(
                        id, property.managedReferenceFullTypename, property.managedReferenceValue);
                    values.Add(new PropertyValue(property.name, depth, propertyType, value));
                    // An edge still contributes its identity when this node was visited through another edge.
                    enterChildren = id != ManagedReferenceUtility.RefIdNull && visitedReferences.Add(id);
                }
                else if (propertyType == SerializedPropertyType.Generic)
                {
                    values.Add(new PropertyValue(property.name, depth, propertyType, null));
                    enterChildren = true;
                }
                else
                {
                    var value = CaptureLeaf(property, propertyType);
                    values.Add(new PropertyValue(property.name, depth, propertyType, value));
                    enterChildren = false;
                }
            } while (property.Next(enterChildren) && property.depth > startDepth);
        }

        private static object CaptureLeaf(SerializedProperty property, SerializedPropertyType propertyType)
        {
            switch (propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    return property.objectReferenceEntityIdValue;
                case SerializedPropertyType.ExposedReference:
                    using (var defaultValue = property.FindPropertyRelative("defaultValue"))
                    {
                        using var exposedName = property.FindPropertyRelative("exposedName");
                        return (defaultValue?.objectReferenceEntityIdValue, exposedName?.stringValue);
                    }
                case SerializedPropertyType.AnimationCurve:
                    var curve = property.animationCurveValue;
                    return curve == null ? null : new CurveValue(curve);
                case SerializedPropertyType.Gradient:
                    var gradient = property.gradientValue;
                    return gradient == null ? null : new GradientValue(gradient);
                default:
                    return property.boxedValue;
            }
        }

        private static bool SameValues<T>(IReadOnlyList<T> first, IReadOnlyList<T> second)
        {
            if (first.Count != second.Count)
            {
                return false;
            }

            var comparer = EqualityComparer<T>.Default;
            for (var index = 0; index < first.Count; index++)
            {
                if (!comparer.Equals(first[index], second[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private static int HashValues<T>(IReadOnlyList<T> values)
        {
            var hash = new HashCode();
            for (var index = 0; index < values.Count; index++)
            {
                hash.Add(values[index]);
            }

            return hash.ToHashCode();
        }
    }
}