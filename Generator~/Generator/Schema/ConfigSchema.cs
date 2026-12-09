using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FatLarva.LiveConfig.Generator
{
    internal sealed class ConfigSchema
    {
        internal const string ConfigAttribute = "FatLarva.LiveConfig.LiveConfigAttribute";
        internal const string ChildrenAttribute = "FatLarva.LiveConfig.TrackChildrenAttribute";
        internal const string BindingAttribute = "FatLarva.LiveConfig.TrackChangeAttribute";

        private static readonly DiagnosticDescriptor InvalidConfig = new DiagnosticDescriptor(
            "LCFG001", "Invalid LiveConfig declaration", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);

        private static readonly DiagnosticDescriptor UnsupportedField = new DiagnosticDescriptor(
            "LCFG002", "Field skipped by LiveConfig", "LiveConfig skipped '{0}': {1}",
            "LiveConfig", DiagnosticSeverity.Warning, true);

        private static readonly DiagnosticDescriptor InvalidBranch = new DiagnosticDescriptor(
            "LCFG003", "Invalid LiveConfig branch", "LiveConfig cannot track '{0}': {1}",
            "LiveConfig", DiagnosticSeverity.Error, true);

        private static readonly DiagnosticDescriptor InheritedValidation = new DiagnosticDescriptor(
            "LCFG004", "LiveConfig needs an explicit validation hook",
            "'{0}' inherits OnValidate. Provide an OnValidate on this class that preserves the base validation " +
            "behavior and calls MarkLiveConfigDirty().", "LiveConfig", DiagnosticSeverity.Warning, true);

        private static readonly HashSet<string> UnityValueTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Vector2", "UnityEngine.Vector3", "UnityEngine.Vector4",
            "UnityEngine.Vector2Int", "UnityEngine.Vector3Int", "UnityEngine.Quaternion",
            "UnityEngine.Color", "UnityEngine.Color32", "UnityEngine.Rect", "UnityEngine.RectInt",
            "UnityEngine.Bounds", "UnityEngine.BoundsInt", "UnityEngine.LayerMask",
            "UnityEngine.Matrix4x4", "UnityEngine.Hash128", "UnityEngine.RenderingLayerMask"
        };

        private readonly Compilation _compilation;

        private readonly Dictionary<string, ConfigNode> _paths =
            new Dictionary<string, ConfigNode>(StringComparer.Ordinal);

        internal INamedTypeSymbol Type
        {
            get;
        }

        internal List<ConfigNode> Roots
        {
            get;
        }

        internal int BitCount => _paths.Count;

        internal bool HasOwnOnValidate
        {
            get;
        }

        internal bool HasInheritedOnValidate
        {
            get;
        }

        internal bool HasOwnOnEnable
        {
            get;
        }

        internal bool HasInheritedOnEnable
        {
            get;
        }

        private ConfigSchema(Compilation compilation, INamedTypeSymbol type, Action<Diagnostic> report)
        {
            _compilation = compilation;
            Type = type;
            HasOwnOnValidate = FindOnValidate(type);
            HasOwnOnEnable = type.GetMembers("OnEnable").OfType<IMethodSymbol>().Any(IsOnEnable);

            var hierarchy = new List<INamedTypeSymbol>();
            for (var current = type; current != null && !IsScriptableObject(current); current = current.BaseType)
            {
                hierarchy.Add(current);
                if (!SymbolEqualityComparer.Default.Equals(type, current))
                {
                    HasInheritedOnValidate |= FindOnValidate(current);
                    HasInheritedOnEnable |= current.GetMembers("OnEnable").OfType<IMethodSymbol>().Any(IsOnEnable);
                }
            }

            Roots = ReadFields(hierarchy.SelectMany(x => x.GetMembers().OfType<IFieldSymbol>()), "", report);
            AssignBits(Roots);
            var usedReaderNames = new HashSet<string>(hierarchy.SelectMany(x => x.GetMembers()).Select(x => x.Name),
                StringComparer.Ordinal);
            foreach (var node in _paths.Values.OrderBy(x => x.LogicalPath, StringComparer.Ordinal))
            {
                if (!node.CanReadField)
                {
                    continue;
                }

                var name = "ReadLiveConfig" + node.LogicalPath.Replace('.', '_');
                var suffix = 2;
                node.ReaderName = name;
                while (!usedReaderNames.Add(node.ReaderName))
                {
                    node.ReaderName = name + suffix++;
                }
            }
        }

        internal static ConfigSchema Build(Compilation compilation, INamedTypeSymbol config, Action<Diagnostic> report)
        {
            var scriptableObject = compilation.GetTypeByMetadataName("UnityEngine.ScriptableObject");
            if (config.Arity != 0 || !EmitterHelpers.IsSupportedPartial(config) ||
                !DerivesFrom(config.BaseType, scriptableObject))
            {
                report(Diagnostic.Create(InvalidConfig, config.Locations.FirstOrDefault(),
                    $"'{config.Name}' must be a top-level, non-generic partial ScriptableObject class."));
                return null;
            }

            var generatedNames = new[]
            {
                "Live", "LiveConfigApi", "_liveConfigApi", "MarkLiveConfigDirty", "InitializeLiveConfig", "Field",
                "ChangeSet"
            };
            for (var type = config; type != null && !IsScriptableObject(type); type = type.BaseType)
            {
                var conflict = generatedNames.FirstOrDefault(name => type.GetMembers(name).Length != 0);
                if (conflict != null)
                {
                    report(Diagnostic.Create(InvalidConfig, config.Locations.FirstOrDefault(),
                        $"'{config.Name}' already declares or inherits a member that conflicts with generated member '{conflict}'."));
                    return null;
                }

                var invalidOnEnable = type.GetMembers("OnEnable").FirstOrDefault(member =>
                    !(member is IMethodSymbol method) || !IsOnEnable(method));
                if (invalidOnEnable != null)
                {
                    report(Diagnostic.Create(InvalidConfig, config.Locations.FirstOrDefault(),
                        $"'{config.Name}' declares or inherits an incompatible OnEnable member on '{type.Name}'. " +
                        "LiveConfig requires OnEnable to be an ordinary, non-generic instance void method without parameters."));
                    return null;
                }
            }

            var isValid = true;
            var schema = new ConfigSchema(compilation, config, diagnostic =>
            {
                isValid &= diagnostic.Severity != DiagnosticSeverity.Error;
                report(diagnostic);
            });

            if (schema.HasInheritedOnValidate && !schema.HasOwnOnValidate)
            {
                report(Diagnostic.Create(InheritedValidation, config.Locations.FirstOrDefault(), config.Name));
            }

            return isValid ? schema : null;
        }

        internal static bool HasAttribute(ISymbol symbol, string name)
        {
            return symbol.GetAttributes().Any(x => x.AttributeClass?.ToDisplayString() == name);
        }

        internal static bool IsUnityObject(ITypeSymbol type)
        {
            for (var current = type as INamedTypeSymbol; current != null; current = current.BaseType)
            {
                if (current.ToDisplayString() == "UnityEngine.Object")
                {
                    return true;
                }
            }

            return false;
        }

        internal ConfigNode Find(string path)
        {
            _paths.TryGetValue(path, out var node);
            return node;
        }

        internal static bool IsOnEnable(IMethodSymbol method)
        {
            return method.Name == "OnEnable" && method.MethodKind == MethodKind.Ordinary && !method.IsStatic &&
                   method.Arity == 0 && method.Parameters.IsEmpty && method.ReturnsVoid;
        }

        internal static string LogicalName(IFieldSymbol field)
        {
            var name = (field.AssociatedSymbol?.Name ?? field.Name).TrimStart('_');
            return name.Length == 0 ? field.Name : char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        internal static bool IsSerializedField(IFieldSymbol field)
        {
            return !field.IsStatic && !field.IsReadOnly && !HasAttribute(field, "System.NonSerializedAttribute")
                   && ((field.DeclaredAccessibility == Accessibility.Public && !field.IsImplicitlyDeclared)
                       || HasAttribute(field, "UnityEngine.SerializeField")
                       || HasAttribute(field, "UnityEngine.SerializeReference"));
        }

        private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol expected)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current, expected))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsScriptableObject(INamedTypeSymbol type)
        {
            return type.ToDisplayString() == "UnityEngine.ScriptableObject";
        }

        private static bool FindOnValidate(INamedTypeSymbol type)
        {
            return type.GetMembers("OnValidate").OfType<IMethodSymbol>()
                .Any(x => !x.IsStatic && x.Arity == 0 && x.Parameters.Length == 0);
        }

        private static bool IsUserStruct(ITypeSymbol type)
        {
            return type is INamedTypeSymbol named && named.TypeKind == TypeKind.Struct && named.Arity == 0
                   && !named.IsRefLikeType && HasAttribute(named, "System.SerializableAttribute")
                   && !UnityValueTypes.Contains(named.ToDisplayString()) && !IsValueLeaf(named);
        }

        private static bool IsValueLeaf(ITypeSymbol type)
        {
            switch (type.SpecialType)
            {
                case SpecialType.System_Boolean:
                case SpecialType.System_Byte:
                case SpecialType.System_SByte:
                case SpecialType.System_Int16:
                case SpecialType.System_UInt16:
                case SpecialType.System_Int32:
                case SpecialType.System_UInt32:
                case SpecialType.System_Int64:
                case SpecialType.System_UInt64:
                case SpecialType.System_Single:
                case SpecialType.System_Double:
                case SpecialType.System_Char:
                case SpecialType.System_String:
                    return true;
            }

            if (type is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
            {
                return named.EnumUnderlyingType.SpecialType != SpecialType.System_Int64
                       && named.EnumUnderlyingType.SpecialType != SpecialType.System_UInt64;
            }

            return UnityValueTypes.Contains(type.ToDisplayString()) || IsUnityObject(type);
        }

        private static bool IsInlineArrayElement(ITypeSymbol type)
        {
            if (!(type is INamedTypeSymbol named) || named.IsAbstract || named.IsRefLikeType ||
                (named.TypeKind != TypeKind.Class && named.TypeKind != TypeKind.Struct))
            {
                return false;
            }

            switch (named.ToDisplayString())
            {
                case "UnityEngine.AnimationCurve":
                case "UnityEngine.Gradient":
                case "UnityEngine.GUIStyle":
                case "UnityEngine.RectOffset":
                case "UnityEngine.PropertyName":
                case "UnityEngine.Rendering.SphericalHarmonicsL2":
                    return true;
            }

            // CLR serializability alone would also admit framework types such as DateTime and collections.
            var ns = named.ContainingNamespace.ToDisplayString();
            return named.IsSerializable && ns != "System" && !ns.StartsWith("System.", StringComparison.Ordinal);
        }

        private static bool IsManagedReferenceField(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
            {
                if (array.Rank != 1)
                {
                    return false;
                }

                type = array.ElementType;
            }
            else if (type is INamedTypeSymbol list && list.OriginalDefinition.ToDisplayString() ==
                     "System.Collections.Generic.List<T>")
            {
                type = list.TypeArguments[0];
            }

            if ((type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Interface)
                || type.SpecialType == SpecialType.System_String || IsUnityObject(type))
            {
                return false;
            }

            for (var current = type as INamedTypeSymbol; current != null; current = current.BaseType)
            {
                switch (current.OriginalDefinition.ToDisplayString())
                {
                    case "System.Collections.Generic.List<T>":
                    case "System.Collections.Generic.Dictionary<TKey, TValue>":
                    case "System.Collections.Generic.SortedDictionary<TKey, TValue>":
                    case "System.Collections.Generic.SortedList<TKey, TValue>":
                    case "System.Collections.Generic.HashSet<T>":
                    case "System.Collections.Generic.Queue<T>":
                    case "System.Collections.Generic.Stack<T>":
                        return false;
                }
            }

            return true;
        }

        private List<ConfigNode> ReadFields(
            IEnumerable<IFieldSymbol> fields,
            string prefix,
            Action<Diagnostic> report,
            bool canReadOwner = true
        )
        {
            var nodes = new List<ConfigNode>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in fields.OrderBy(x => LogicalName(x), StringComparer.Ordinal))
            {
                var tracksChildren = HasAttribute(field, ChildrenAttribute);
                var name = LogicalName(field);
                var path = prefix + name;
                var location = field.Locations.FirstOrDefault();
                if (!IsSerializedField(field))
                {
                    if (tracksChildren)
                    {
                        report(Diagnostic.Create(InvalidBranch, location, path,
                            "[TrackChildren] requires a serialized instance field."));
                    }

                    continue;
                }

                var isStruct = IsUserStruct(field.Type);
                var isManagedReference = HasAttribute(field, "UnityEngine.SerializeReference");
                if (isManagedReference && (tracksChildren || !IsManagedReferenceField(field.Type)))
                {
                    report(Diagnostic.Create(tracksChildren ? InvalidBranch : UnsupportedField, location, path,
                        tracksChildren
                            ? "[SerializeReference] is tracked as one field and cannot use [TrackChildren]."
                            : "[SerializeReference] requires a managed class or interface, or a one-dimensional array or List of them."));
                    continue;
                }

                var snapshotKind = SnapshotKind.Value;
                if (isManagedReference)
                {
                    snapshotKind = SnapshotKind.SerializedProperty;
                }
                else if (field.Type is IArrayTypeSymbol array)
                {
                    if (tracksChildren)
                    {
                        report(Diagnostic.Create(InvalidBranch, location, path,
                            "An array is tracked as one field and cannot use [TrackChildren]."));
                        continue;
                    }

                    var isValueArray = IsValueLeaf(array.ElementType);
                    if (!array.IsSZArray || (!isValueArray && !IsInlineArrayElement(array.ElementType)))
                    {
                        report(Diagnostic.Create(UnsupportedField, location, path,
                            $"'{field.Type.ToDisplayString()}' requires a one-dimensional array of Unity-serializable elements."));
                        continue;
                    }

                    snapshotKind = isValueArray ? SnapshotKind.ValueArray : SnapshotKind.SerializedProperty;
                }
                else if (!isStruct && !IsValueLeaf(field.Type))
                {
                    report(Diagnostic.Create(tracksChildren ? InvalidBranch : UnsupportedField, location, path,
                        $"'{field.Type.ToDisplayString()}' is unsupported. Use serialized values or Unity object references."));
                    continue;
                }

                if (tracksChildren && !isStruct)
                {
                    report(Diagnostic.Create(InvalidBranch, location, path,
                        "[TrackChildren] requires a custom [Serializable] struct."));
                    continue;
                }

                if (!names.Add(name))
                {
                    report(Diagnostic.Create(InvalidBranch, location, path,
                        "multiple serialized fields resolve to this name."));
                    continue;
                }

                // Serialized paths can traverse private types that the generated config cannot name.
                // Descendants still contribute their regular bits even if a parent requires this fallback.
                var canReadField = canReadOwner && _compilation.IsSymbolAccessibleWithin(field.Type, Type);
                if (!canReadField)
                {
                    snapshotKind = SnapshotKind.SerializedProperty;
                }

                var children = !isManagedReference && isStruct
                    ? ReadFields(field.Type.GetMembers().OfType<IFieldSymbol>(), path + ".", report, canReadField)
                    : null;
                if (children != null && children.Count == 0)
                {
                    report(Diagnostic.Create(tracksChildren ? InvalidBranch : UnsupportedField, location, path,
                        "the struct has no supported serialized fields."));
                    continue;
                }

                nodes.Add(new ConfigNode(field, name, path, children, tracksChildren, snapshotKind, canReadField));
            }

            return nodes;
        }

        private void AssignBits(List<ConfigNode> nodes)
        {
            foreach (var node in nodes)
            {
                node.Bit = _paths.Count;
                _paths.Add(node.LogicalPath, node);
            }

            foreach (var node in nodes.Where(x => x.TracksChildren))
            {
                AssignBits(node.Children);
            }
        }
    }

    internal enum SnapshotKind
    {
        Value,
        ValueArray,
        SerializedProperty
    }

    internal sealed class ConfigNode
    {
        internal IFieldSymbol Symbol
        {
            get;
        }

        internal string Name
        {
            get;
        }

        internal string LogicalPath
        {
            get;
        }

        internal List<ConfigNode> Children
        {
            get;
        }

        internal bool TracksChildren
        {
            get;
        }

        internal SnapshotKind SnapshotKind
        {
            get;
        }

        internal bool CanReadField
        {
            get;
        }

        internal int Bit
        {
            get;
            set;
        } = -1;

        internal string ReaderName
        {
            get;
            set;
        }

        internal ConfigNode(
            IFieldSymbol symbol,
            string name,
            string logicalPath,
            List<ConfigNode> children,
            bool tracksChildren,
            SnapshotKind snapshotKind,
            bool canReadField
        )
        {
            Symbol = symbol;
            Name = name;
            LogicalPath = logicalPath;
            Children = children;
            TracksChildren = tracksChildren;
            SnapshotKind = snapshotKind;
            CanReadField = canReadField;
        }
    }
}