using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace FatLarva.LiveConfig.Generator
{
    internal static class BindingPathDiagnostic
    {
        internal static string Describe(
            INamedTypeSymbol config,
            string path,
            IEnumerable<string> trackedPaths,
            bool useMetadata
        )
        {
            var configName = config.ToDisplayString();
            if (string.IsNullOrWhiteSpace(path))
            {
                return $"TrackChange on '{configName}' requires a nonempty serialized field path.";
            }

            var message = $"Invalid TrackChange path '{path}' on '{configName}'. ";
            if (trackedPaths == null)
            {
                return message + "The config has no valid LiveConfig schema.";
            }

            var available = new HashSet<string>(trackedPaths, StringComparer.Ordinal);
            var parent = "";
            IFieldSymbol parentField = null;
            foreach (var segment in path.Split('.'))
            {
                var prefix = parent.Length == 0 ? "" : parent + ".";
                if (string.IsNullOrWhiteSpace(segment))
                {
                    return message + (parent.Length == 0
                        ? "The first path segment is empty."
                        : $"The path segment after '{parent}' is empty.");
                }

                var candidate = prefix + segment;
                var owner = parent.Length == 0 ? config : parentField?.Type as INamedTypeSymbol;
                var field = ConfigReadAccess.FindSerializedField(owner, segment);
                if (available.Contains(candidate))
                {
                    parent = candidate;
                    parentField = field;
                    continue;
                }

                var bracket = segment.IndexOf('[');
                if (bracket > 0)
                {
                    var name = segment.Substring(0, bracket);
                    var collection = ConfigReadAccess.FindSerializedField(owner, name);
                    var collectionPath = prefix + name;
                    if (available.Contains(collectionPath) && collection != null &&
                        ConfigSchema.CollectionElement(collection.Type) != null)
                    {
                        return message + $"Cannot resolve element selector '{segment.Substring(bracket)}' " +
                               $"under '{collectionPath}'. " + DescribeBoundary(collectionPath, collection);
                    }
                }

                var siblings = available.Where(p => p.StartsWith(prefix, StringComparison.Ordinal))
                    .Select(p => p.Substring(prefix.Length))
                    .Where(p => p.IndexOf('.') < 0)
                    .OrderBy(p => p, StringComparer.Ordinal).ToArray();
                var under = parent.Length == 0 ? "at the root" : $"under '{parent}'";
                message += $"Cannot resolve segment '{segment}' {under}. ";
                if (siblings.Length == 0 && parentField != null)
                {
                    return message + DescribeBoundary(parent, parentField);
                }

                if (field != null)
                {
                    return message + (useMetadata
                        ? $"The referenced config does not export a binding reader for '{candidate}'."
                        : $"The serialized field '{candidate}' is outside the tracked schema.");
                }

                var suggestion = ClosestName(segment, siblings);
                if (suggestion != null)
                {
                    return message + $"Did you mean '{suggestion}'?";
                }

                if (siblings.Length == 0)
                {
                    return message + "There are no exposed fields here.";
                }

                const int maxExamples = 6;
                var examples = string.Join(", ", siblings.Take(maxExamples).Select(name => $"'{name}'"));
                return message + $"Available fields include {examples}.";
            }

            return message + "The config does not expose a binding reader for this path.";
        }

        private static string DescribeBoundary(string parent, IFieldSymbol field)
        {
            if (ConfigSchema.HasAttribute(field, "UnityEngine.SerializeReference"))
            {
                return $"Bind to '{parent}' to observe changes anywhere in its [SerializeReference] graph.";
            }

            if (ConfigSchema.CollectionElement(field.Type) != null)
            {
                return $"Bind to '{parent}' to observe the whole collection. Element paths are not generated.";
            }

            if (ConfigSchema.IsUserStruct(field.Type) || ConfigSchema.IsInlineClass(field.Type))
            {
                if (!ConfigSchema.HasAttribute(field, ConfigSchema.ChildrenAttribute))
                {
                    return $"Put [TrackChildren] on the serialized field '{parent}' to expose its children.";
                }

                return $"'{parent}' has no exposed child binding paths.";
            }

            return
                $"'{parent}' is tracked as one value of type '{field.Type.ToDisplayString()}'. Bind to '{parent}' directly.";
        }

        private static string ClosestName(string segment, IEnumerable<string> siblings)
        {
            var maxDistance = segment.Length >= 5 ? 2 : 1;
            var bestDistance = maxDistance + 1;
            string best = null;
            foreach (var sibling in siblings)
            {
                if (Math.Abs(sibling.Length - segment.Length) > maxDistance)
                {
                    continue;
                }

                var distance = EditDistance(segment, sibling);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = sibling;
                }
                else if (distance == bestDistance)
                {
                    // Equally plausible corrections are better presented as choices.
                    best = null;
                }
            }

            return best;
        }

        // Only runs for invalid attribute paths. The three rows also allow a swapped adjacent pair.
        private static int EditDistance(string first, string second)
        {
            var previous = Enumerable.Range(0, second.Length + 1).ToArray();
            var current = new int[previous.Length];
            var earlier = new int[previous.Length];
            for (var i = 1; i <= first.Length; i++)
            {
                current[0] = i;
                var letter = char.ToUpperInvariant(first[i - 1]);
                for (var j = 1; j <= second.Length; j++)
                {
                    var other = char.ToUpperInvariant(second[j - 1]);
                    var replace = previous[j - 1] + (letter == other ? 0 : 1);
                    current[j] = Math.Min(replace, Math.Min(current[j - 1], previous[j]) + 1);
                    if (i > 1 && j > 1 && letter == char.ToUpperInvariant(second[j - 2]) &&
                        char.ToUpperInvariant(first[i - 2]) == other)
                    {
                        current[j] = Math.Min(current[j], earlier[j - 2] + 1);
                    }
                }

                var spare = earlier;
                earlier = previous;
                previous = current;
                current = spare;
            }

            return previous[second.Length];
        }
    }
}