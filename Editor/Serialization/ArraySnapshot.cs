using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace FatLarva.LiveConfig
{
    public static class ArraySnapshot
    {
        // Generated code uses this only for immutable values and Unity object references.
        public static T[] Capture<T>(T[] current, T[] previous)
        {
            if (current == null)
            {
                return null;
            }

            if (previous != null && current.Length == previous.Length)
            {
                var comparer = EqualityComparer<T>.Default;
                var compareReferences = current is Object[];
                for (var i = 0; i < current.Length; i++)
                {
                    var equal = compareReferences
                        ? ReferenceEquals(current[i], previous[i])
                        : comparer.Equals(current[i], previous[i]);
                    if (!equal)
                    {
                        return (T[])current.Clone();
                    }
                }

                return previous;
            }

            return current.Length == 0 ? Array.Empty<T>() : (T[])current.Clone();
        }

        public static T[] CaptureList<T>(List<T> current, T[] previous)
        {
            if (current == null)
            {
                return null;
            }

            if (previous != null && current.Count == previous.Length)
            {
                var comparer = EqualityComparer<T>.Default;
                var compareReferences = previous is Object[];
                for (var i = 0; i < previous.Length; i++)
                {
                    var equal = compareReferences
                        ? ReferenceEquals(current[i], previous[i])
                        : comparer.Equals(current[i], previous[i]);
                    if (!equal)
                    {
                        return current.ToArray();
                    }
                }

                return previous;
            }

            return current.Count == 0 ? Array.Empty<T>() : current.ToArray();
        }
    }
}