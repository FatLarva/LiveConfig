using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace FatLarva.LiveConfig.Generator
{
    internal sealed class ConfigEmitter
    {
        private const string Library = "global::FatLarva.LiveConfig.";
        private const string Disposable = "global::System.IDisposable";

        private readonly ConfigSchema _schema;
        private readonly Compilation _compilation;
        private readonly StringBuilder _code = new StringBuilder();

        private readonly Dictionary<IFieldSymbol, string> _privateReaders =
            new Dictionary<IFieldSymbol, string>(SymbolEqualityComparer.Default);

        private readonly List<SnapshotLeaf> _leaves = new List<SnapshotLeaf>();
        private readonly List<Branch> _branches = new List<Branch>();
        private int _captureIndex;
        private int _indent;

        private sealed class SnapshotLeaf
        {
            internal bool CompareByReference
            {
                get;
            }

            internal string Name
            {
                get;
            }

            internal int[] Bits
            {
                get;
            }

            internal string SnapshotType
            {
                get;
            }

            internal SnapshotLeaf(ITypeSymbol type, string name, int[] bits, SnapshotKind kind)
            {
                CompareByReference = kind == SnapshotKind.Value && ConfigSchema.IsUnityObject(type);
                Name = name;
                Bits = bits;
                switch (kind)
                {
                    case SnapshotKind.SerializedProperty:
                        SnapshotType = Library + "ManagedReferenceSnapshot";
                        break;
                    case SnapshotKind.ValueCollection:
                        SnapshotType = EmitterHelpers.TypeName(ConfigSchema.CollectionElement(type)) + "[]";
                        break;
                    default:
                        SnapshotType = EmitterHelpers.TypeName(type);
                        break;
                }
            }
        }

        private sealed class Branch
        {
            internal ConfigNode Node
            {
                get;
            }

            internal string Name
            {
                get;
            }

            internal string EnumName => Name + "Field";
            internal string ViewType => $"{Library}ChangeSet<{EnumName}>";

            internal Branch(ConfigNode node, string name)
            {
                Node = node;
                Name = name;
            }
        }

        private ConfigEmitter(ConfigSchema schema, Compilation compilation)
        {
            _schema = schema;
            _compilation = compilation;
        }

        internal static void Emit(GeneratorExecutionContext context, Compilation compilation, ConfigSchema schema)
        {
            var emitter = new ConfigEmitter(schema, compilation);
            emitter.WriteConfig();
            context.AddSource(schema.Type.ToDisplayString() + ".LiveConfig.g.cs",
                EmitterHelpers.Wrap(schema.Type, emitter._code.ToString()));
        }

        private void WriteConfig()
        {
            Line("[global::System.NonSerialized]");
            Line("private LiveConfigApi _liveConfigApi;");
            Line();
            Line("public LiveConfigApi Live");
            Line("{");
            Line("    get");
            Line("    {");
            Line("        return _liveConfigApi ??= new LiveConfigApi(this);");
            Line("    }");
            Line("}");
            Line();
            Line("private void InitializeLiveConfig()");
            Line("{");
            Line("    if (_liveConfigApi == null)");
            Line("    {");
            Line("        _liveConfigApi = new LiveConfigApi(this);");
            Line("    }");
            Line("    else");
            Line("    {");
            Line("        _liveConfigApi.Initialize();");
            Line("    }");
            Line("}");
            if (!_schema.HasOwnOnEnable && !_schema.HasInheritedOnEnable)
            {
                Line();
                Line("private void OnEnable()");
                Line("{");
                Line("    InitializeLiveConfig();");
                Line("}");
            }

            Line();
            Line("private void MarkLiveConfigDirty()");
            Line("{");
            Line($"    {Library}ConfigUpdates.RequestDiff(this);");
            Line("}");

            if (!_schema.HasOwnOnValidate && !_schema.HasInheritedOnValidate)
            {
                Line();
                Line("private void OnValidate()");
                Line("{");
                Line("    MarkLiveConfigDirty();");
                Line("}");
            }

            WriteEnum("Field", _schema.Roots);
            var usedBranchNames = new HashSet<string>(StringComparer.Ordinal)
            {
                "ChangeSet", "GetChanges", "HasChanges", "HasChanged", "Intersects", "Root", "_mask"
            };
            CollectBranches(_schema.Roots, usedBranchNames);
            foreach (var branch in _branches)
            {
                WriteEnum(branch.EnumName, branch.Node.Children);
            }

            WriteChangeSet();
            WriteLiveApi();
        }

        private void WriteLiveApi()
        {
            Line();
            Line("public sealed class LiveConfigApi");
            Line("{");
            _indent++;
            Line($"private readonly {EmitterHelpers.TypeName(_schema.Type)} _owner;");
            Line($"private readonly {Library}ConfigTracker<ChangeSet> _liveConfigTracker;");
            Line("private LiveConfigSnapshot _liveConfigBaseline;");
            Line();
            Line("public ChangeSet Changes => _liveConfigTracker.CurrentChanges;");
            Line("public bool HasChanges => Changes.HasChanges;");
            Line();
            Line($"internal LiveConfigApi({EmitterHelpers.TypeName(_schema.Type)} owner)");
            Line("{");
            Line("    _owner = owner;");
            Line(
                $"    _liveConfigTracker = new {Library}ConfigTracker<ChangeSet>(owner, CaptureLiveConfigBaseline, DiffLiveConfig);");
            Line("}");
            Line();
            Line("internal void Initialize()");
            Line("{");
            Line("    _liveConfigTracker.ResetBaseline();");
            Line("}");
            WritePollingMethods();
            Line();
            Line("public void RequestDiff()");
            Line("{");
            Line($"    {Library}ConfigUpdates.RequestDiff(_owner);");
            Line("}");
            Line();
            Line(
                "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            Line("public bool HasChanged(ChangeSet changes, int bit)");
            Line("{");
            Line("    return changes.HasChanged(bit);");
            Line("}");
            WriteTrackingMethods();
            WriteSubscriptions();
            foreach (var node in _schema.Roots)
            {
                WritePathReaders(node, "_owner", _schema.Type);
            }

            WriteSnapshot();
            foreach (var reader in _privateReaders)
            {
                var declaringType = EmitterHelpers.TypeName(reader.Key.ContainingType);
                var fieldType = EmitterHelpers.TypeName(reader.Key.Type);
                var fieldName = EmitterHelpers.Literal(reader.Key.MetadataName);
                Line($"private static readonly global::System.Func<{declaringType}, {fieldType}> {reader.Value} =");
                Line($"    {Library}SerializedFieldReader.Create<{declaringType}, {fieldType}>({fieldName});");
            }

            _indent--;
            Line("}");
        }

        private void WriteTrackingMethods()
        {
            Line();
            Line(
                "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            Line($"public {Disposable} Subscribe(global::System.Action<ChangeSet> callback, bool beforeCallbacks)");
            Line("{");
            Line("    return _liveConfigTracker.Subscribe(callback, beforeCallbacks);");
            Line("}");
        }

        private void WritePollingMethods()
        {
            Line();
            Line("public bool HasChanged(Field field)");
            Line("{");
            Line("    return Changes.HasChanged(field);");
            Line("}");
            foreach (var branch in _branches)
            {
                Line();
                Line($"public bool HasChanged({branch.EnumName} field)");
                Line("{");
                Line($"    return Changes.{EmitterHelpers.Id(branch.Name)}.HasChanged(field);");
                Line("}");
            }

            Line();
            Line($"public {Library}ChangeSet<Field>.ChangedFields GetChanges()");
            Line("{");
            Line("    return Changes.GetChanges();");
            Line("}");
        }

        private void WriteEnum(string name, List<ConfigNode> nodes)
        {
            Line();
            Line($"public enum {EmitterHelpers.Id(name)}");
            Line("{");
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (node.ReaderName == null || ReaderAccessibility(node.Symbol.Type) != "public")
                {
                    // Parameterless consumers in another assembly only need the path and its change bit.
                    Line(
                        $"    [{Library}LiveConfigPathAttribute({EmitterHelpers.Literal(node.LogicalPath)}, {node.Bit})]");
                }

                Line($"    {EmitterHelpers.Id(node.Name)} = {i},");
            }

            Line("}");
        }

        private void CollectBranches(List<ConfigNode> nodes, HashSet<string> usedNames)
        {
            foreach (var node in nodes.Where(x => x.TracksChildren))
            {
                var name = node.LogicalPath.Replace('.', '_');
                if (!usedNames.Add(name))
                {
                    name += "_" + node.Bit;
                    while (!usedNames.Add(name))
                    {
                        name += "_";
                    }
                }

                _branches.Add(new Branch(node, name));
                CollectBranches(node.Children, usedNames);
            }
        }

        private void WriteChangeSet()
        {
            Line();
            Line("public readonly struct ChangeSet");
            Line("{");
            Line($"    private readonly {Library}ChangeMask _mask;");
            Line(
                $"    private {Library}ChangeSet<Field> Root => new {Library}ChangeSet<Field>(_mask, 0, {_schema.Roots.Count});");
            Line("    public bool HasChanges => !_mask.IsEmpty;");
            foreach (var branch in _branches)
            {
                var childStart = branch.Node.Children[0].Bit;
                Line($"    public {branch.ViewType} {EmitterHelpers.Id(branch.Name)} =>");
                Line($"        new {branch.ViewType}(_mask, {childStart}, {branch.Node.Children.Count});");
            }

            Line();
            Line($"    internal ChangeSet({Library}ChangeMask mask)");
            Line("    {");
            Line("        _mask = mask;");
            Line("    }");
            Line();
            Line($"    public {Library}ChangeSet<Field>.ChangedFields GetChanges()");
            Line("    {");
            Line("        return Root.GetChanges();");
            Line("    }");
            Line();
            Line("    public bool HasChanged(Field field)");
            Line("    {");
            Line("        return Root.HasChanged(field);");
            Line("    }");
            Line();
            Line("    internal bool HasChanged(int bit)");
            Line("    {");
            Line("        return _mask.Contains(bit);");
            Line("    }");
            Line();
            Line($"    internal bool Intersects({Library}ChangeMask mask)");
            Line("    {");
            Line("        return _mask.Intersects(mask);");
            Line("    }");
            Line("}");
        }

        private void WriteSubscriptions()
        {
            Line();
            Line($"public {Disposable} Subscribe(global::System.Action<ChangeSet> callback)");
            Line("{");
            Line("    return Subscribe(callback, false);");
            Line("}");
            Line();
            Line($"public {Disposable} Subscribe(Field field, global::System.Action<ChangeSet> callback)");
            Line("{");
            WriteCallbackCheck();
            Line("    return Subscribe(changes =>");
            Line("    {");
            Line("        if (changes.HasChanged(field))");
            Line("        {");
            Line("            callback(changes);");
            Line("        }");
            Line("    });");
            Line("}");
            WriteGroupSubscription("Subscribe", "Field", "ChangeSet", "changes", 0, _schema.Roots.Count);

            foreach (var branch in _branches)
            {
                Line();
                Line($"public {Disposable} Subscribe{branch.Name}(global::System.Action<{branch.ViewType}> callback)");
                Line("{");
                WriteCallbackCheck();
                Line("    return Subscribe(changes =>");
                Line("    {");
                Line($"        if (changes.HasChanged({branch.Node.Bit}))");
                Line("        {");
                Line($"            callback(changes.{EmitterHelpers.Id(branch.Name)});");
                Line("        }");
                Line("    });");
                Line("}");
                Line();
                Line(
                    $"public {Disposable} Subscribe({branch.EnumName} field, global::System.Action<{branch.ViewType}> callback)");
                Line("{");
                WriteCallbackCheck();
                Line($"    return Subscribe{branch.Name}(changes =>");
                Line("    {");
                Line("        if (changes.HasChanged(field))");
                Line("        {");
                Line("            callback(changes);");
                Line("        }");
                Line("    });");
                Line("}");
                WriteGroupSubscription("Subscribe" + branch.Name, branch.EnumName, branch.ViewType,
                    $"changes.{EmitterHelpers.Id(branch.Name)}", branch.Node.Children[0].Bit,
                    branch.Node.Children.Count);
            }
        }

        private void WriteGroupSubscription(
            string method,
            string enumName,
            string changeSet,
            string view,
            int firstBit,
            int fieldCount
        )
        {
            Line();
            Line(
                $"public {Disposable} {method}(global::System.Action<{changeSet}> callback, params {enumName}[] fields)");
            Line("{");
            WriteCallbackCheck();
            Line("    if (fields == null)");
            Line("    {");
            Line("        throw new global::System.ArgumentNullException(nameof(fields));");
            Line("    }");
            Line($"    var builder = new {Library}ChangeMaskBuilder({firstBit + fieldCount});");
            Line("    foreach (var field in fields)");
            Line("    {");
            Line($"        if ((uint)field >= {fieldCount}u)");
            Line("        {");
            Line("            throw new global::System.ArgumentOutOfRangeException(nameof(fields));");
            Line("        }");
            var bit = firstBit == 0 ? "(int)field" : $"{firstBit} + (int)field";
            Line($"        builder.Set({bit});");
            Line("    }");
            Line("    var interest = builder.MoveToMask();");
            Line("    return Subscribe(changes =>");
            Line("    {");
            Line("        if (changes.Intersects(interest))");
            Line("        {");
            Line($"            callback({view});");
            Line("        }");
            Line("    });");
            Line("}");
        }

        private void WriteCallbackCheck()
        {
            Line("    if (callback == null)");
            Line("    {");
            Line("        throw new global::System.ArgumentNullException(nameof(callback));");
            Line("    }");
        }

        private void WritePathReaders(ConfigNode node, string instance, INamedTypeSymbol ownerType)
        {
            if (node.ReaderName == null)
            {
                return;
            }

            var guardOwner = instance != "_owner" && ownerType.IsReferenceType;
            var expression = ReadField(guardOwner ? "parent" : instance, ownerType, node.Symbol);
            var type = node.Symbol.Type;
            var path = EmitterHelpers.Literal(node.LogicalPath);
            Line();
            Line($"[{Library}LiveConfigPathAttribute({path}, {node.Bit})]");
            Line(
                "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            Line($"{ReaderAccessibility(type)} {EmitterHelpers.TypeName(type)} {EmitterHelpers.Id(node.ReaderName)}()");
            Line("{");
            if (guardOwner)
            {
                Line($"    var parent = {instance};");
                Line($"    return parent is null ? default : {expression};");
            }
            else
            {
                Line($"    return {expression};");
            }

            Line("}");
            if (node.TracksChildren)
            {
                var childOwner = guardOwner ? EmitterHelpers.Id(node.ReaderName) + "()" : expression;
                foreach (var child in node.Children)
                {
                    WritePathReaders(child, childOwner, (INamedTypeSymbol)type);
                }
            }
        }

        private static string ReaderAccessibility(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
            {
                return ReaderAccessibility(array.ElementType);
            }

            var accessibility = "public";
            for (var current = type; current != null; current = current.ContainingType)
            {
                switch (current.DeclaredAccessibility)
                {
                    case Accessibility.Private:
                    case Accessibility.Protected:
                    case Accessibility.ProtectedAndInternal:
                    case Accessibility.ProtectedOrInternal:
                        return "private";
                    case Accessibility.Internal:
                        accessibility = "internal";
                        break;
                }

                if (current is INamedTypeSymbol named)
                {
                    foreach (var argument in named.TypeArguments)
                    {
                        var argumentAccessibility = ReaderAccessibility(argument);
                        if (argumentAccessibility == "private")
                        {
                            return "private";
                        }

                        if (argumentAccessibility == "internal")
                        {
                            accessibility = "internal";
                        }
                    }
                }
            }

            return accessibility;
        }

        private string ReadField(string instance, INamedTypeSymbol ownerType, IFieldSymbol field)
        {
            if (ConfigSchema.AutoProperty(field) is IPropertySymbol property && property.GetMethod != null &&
                !property.GetMethod.IsVirtual && !property.GetMethod.IsOverride &&
                _compilation.IsSymbolAccessibleWithin(property.GetMethod, _schema.Type))
            {
                var owner = QualifyFieldOwner(instance, ownerType, property.GetMethod, property.Name);
                if (owner != null)
                {
                    return owner + "." + EmitterHelpers.Id(property.Name);
                }
            }

            if (field.CanBeReferencedByName && _compilation.IsSymbolAccessibleWithin(field, _schema.Type))
            {
                var owner = QualifyFieldOwner(instance, ownerType, field, field.Name);
                if (owner != null)
                {
                    return owner + "." + EmitterHelpers.Id(field.Name);
                }
            }

            if (!_privateReaders.TryGetValue(field, out var reader))
            {
                var name = "_readLiveConfig" + field.ContainingType.Name + "_" + ConfigSchema.LogicalName(field);
                reader = name;
                var suffix = 2;
                while (_privateReaders.ContainsValue(reader) || HasMemberInHierarchy(reader))
                {
                    reader = name + suffix++;
                }

                _privateReaders.Add(field, reader);
            }

            return reader + "(" + instance + ")";
        }

        private bool HasMemberInHierarchy(string name)
        {
            for (var type = _schema.Type; type != null; type = type.BaseType)
            {
                if (type.GetMembers(name).Length != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private string QualifyFieldOwner(string instance, INamedTypeSymbol ownerType, ISymbol member, string name)
        {
            for (var type = ownerType;
                 !SymbolEqualityComparer.Default.Equals(type, member.ContainingType);
                 type = type.BaseType)
            {
                if (type.GetMembers(name).Length != 0)
                {
                    if (!_compilation.IsSymbolAccessibleWithin(member, _schema.Type, member.ContainingType))
                    {
                        return null;
                    }

                    return $"(({EmitterHelpers.TypeName(member.ContainingType)}){instance})";
                }
            }

            return instance;
        }

        private void WriteSnapshot()
        {
            Line();
            Line("private LiveConfigSnapshot CaptureLiveConfig()");
            Line("{");
            Line("    var snapshot = new LiveConfigSnapshot();");
            if (NeedsSerializedObject(_schema.Roots))
            {
                // A fresh serialized view sees direct writes as well as Inspector changes.
                // Its native resources live only for this capture, not for the config's lifetime.
                Line("    using var serialized = new global::UnityEditor.SerializedObject(_owner);");
            }

            var bits = new List<int>();
            foreach (var root in _schema.Roots)
            {
                WriteCapture(root, "_owner", _schema.Type, root.Symbol.MetadataName, bits, false);
            }

            Line("    return snapshot;");
            Line("}");
            Line();
            Line("private void CaptureLiveConfigBaseline()");
            Line("{");
            Line("    _liveConfigBaseline = CaptureLiveConfig();");
            Line("}");
            Line();
            Line("private void DiffLiveConfig()");
            Line("{");
            Line("    var next = CaptureLiveConfig();");
            Line($"    var builder = new {Library}ChangeMaskBuilder({_schema.BitCount});");
            foreach (var leaf in _leaves)
            {
                var next = "next." + leaf.Name;
                var prior = "_liveConfigBaseline." + leaf.Name;
                var comparison = leaf.CompareByReference
                    ? $"global::System.Object.ReferenceEquals({next}, {prior})"
                    : $"global::System.Collections.Generic.EqualityComparer<{leaf.SnapshotType}>.Default.Equals({next}, {prior})";
                Line($"    if (!{comparison})");
                Line("    {");
                foreach (var bit in leaf.Bits)
                {
                    Line($"        builder.Set({bit});");
                }

                Line("    }");
            }

            Line("    _liveConfigBaseline = next;");
            Line("    var mask = builder.MoveToMask();");
            Line("    if (!mask.IsEmpty)");
            Line("    {");
            Line("        _liveConfigTracker.Publish(new ChangeSet(mask));");
            Line("    }");
            Line("}");
            Line();
            Line("private struct LiveConfigSnapshot");
            Line("{");
            foreach (var leaf in _leaves)
            {
                Line($"    public {leaf.SnapshotType} {leaf.Name};");
            }

            Line("}");
        }

        private static bool NeedsSerializedObject(IEnumerable<ConfigNode> nodes)
        {
            return nodes.Any(node => node.SnapshotKind == SnapshotKind.SerializedProperty ||
                                     (node.Children != null && NeedsSerializedObject(node.Children)));
        }

        private void WriteCapture(
            ConfigNode node,
            string instance,
            INamedTypeSymbol ownerType,
            string serializedPath,
            List<int> bits,
            bool insideInlineClass
        )
        {
            if (node.Bit >= 0)
            {
                bits.Add(node.Bit);
            }

            string serializedStruct = null;
            if (node.Children == null || node.SnapshotKind == SnapshotKind.SerializedProperty)
            {
                var leaf = new SnapshotLeaf(node.Symbol.Type, "Value" + _leaves.Count, bits.ToArray(),
                    node.SnapshotKind);
                _leaves.Add(leaf);
                string read;
                switch (node.SnapshotKind)
                {
                    case SnapshotKind.SerializedProperty:
                        // Unity may omit an entire struct whose fields it cannot serialize.
                        if (node.Symbol.Type.IsValueType)
                        {
                            serializedStruct = $"snapshot.{leaf.Name}";
                        }

                        var allowMissing = insideInlineClass || serializedStruct != null ? ", allowMissing: true" : "";
                        read = $"{Library}ManagedReferenceSnapshot.Capture(serialized, " +
                               $"{EmitterHelpers.Literal(serializedPath)}{allowMissing})";
                        break;
                    case SnapshotKind.ValueCollection:
                        var capture = node.Symbol.Type is IArrayTypeSymbol ? "Capture" : "CaptureList";
                        read = $"{Library}ArraySnapshot.{capture}({ReadField(instance, ownerType, node.Symbol)}, " +
                               $"_liveConfigBaseline.{leaf.Name})";
                        break;
                    default:
                        read = ReadField(instance, ownerType, node.Symbol);
                        break;
                }

                Line($"    snapshot.{leaf.Name} = {read};");
            }

            if (node.Children != null)
            {
                var branchType = (INamedTypeSymbol)node.Symbol.Type;
                string value = null;
                if (node.CanReadField)
                {
                    value = "value" + _captureIndex++;
                    Line($"    var {value} = {ReadField(instance, ownerType, node.Symbol)};");
                }

                var present = serializedStruct ?? (branchType.IsReferenceType ? value : null);
                if (present != null)
                {
                    Line($"    if ({present} is object)");
                    Line("    {");
                    _indent++;
                }

                foreach (var child in node.Children)
                {
                    WriteCapture(child, value, branchType, serializedPath + "." + child.Symbol.MetadataName,
                        bits, insideInlineClass || branchType.IsReferenceType);
                }

                if (present != null)
                {
                    _indent--;
                    Line("    }");
                }
            }

            if (node.Bit >= 0)
            {
                bits.RemoveAt(bits.Count - 1);
            }
        }

        private void Line(string line = "")
        {
            if (line.Length != 0)
            {
                _code.Append(' ', _indent * 4);
            }

            _code.AppendLine(line);
        }
    }
}
