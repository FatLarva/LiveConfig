using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace FatLarva.LiveConfig.Generator
{
    internal static class BindingEmitter
    {
        private const string PathAttributeName = "FatLarva.LiveConfig.LiveConfigPathAttribute";

        private static readonly DiagnosticDescriptor InvalidConsumer = new DiagnosticDescriptor(
            "LCFG101", "Unsupported LiveConfig consumer", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);
        private static readonly DiagnosticDescriptor InvalidTarget = new DiagnosticDescriptor(
            "LCFG102", "Unsupported TrackChange target", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);
        private static readonly DiagnosticDescriptor InvalidSource = new DiagnosticDescriptor(
            "LCFG103", "Invalid TrackChange source", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);
        private static readonly DiagnosticDescriptor InvalidPath = new DiagnosticDescriptor(
            "LCFG104", "Unknown LiveConfig path", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);
        private static readonly DiagnosticDescriptor InvalidType = new DiagnosticDescriptor(
            "LCFG105", "TrackChange type mismatch", "{0}", "LiveConfig", DiagnosticSeverity.Error, true);

        public static void Emit(GeneratorExecutionContext context, Compilation compilation, INamedTypeSymbol consumer)
        {
            var consumerLocation = consumer.Locations.FirstOrDefault();
            if (!EmitterHelpers.IsSupportedPartial(consumer))
            {
                Report(context, InvalidConsumer, consumerLocation,
                    $"TrackChange consumer '{consumer.Name}' must be a top-level partial instance class.");
                return;
            }

            var generatedMembers = new[] { "SetupLiveConfig", "DisposeLiveConfig", "CreateLiveConfigSubscriptions", "_liveConfigSubscriptions" };
            var conflictingMember = generatedMembers.FirstOrDefault(name => consumer.GetMembers(name).Length != 0);
            if (conflictingMember != null)
            {
                Report(context, InvalidConsumer, consumerLocation,
                    $"'{consumer.Name}' already declares a member that conflicts with generated member '{conflictingMember}'.");
                return;
            }

            var sources = new Dictionary<string, BindingSource>(StringComparer.Ordinal);
            var schemas = new Dictionary<INamedTypeSymbol, ConfigSchema>(SymbolEqualityComparer.Default);
            var isValid = true;
            foreach (var member in consumer.GetMembers())
            {
                var attributes = member.GetAttributes()
                    .Where(attribute => IsAttribute(attribute, ConfigSchema.BindingAttribute)).ToArray();
                if (attributes.Length == 0)
                {
                    continue;
                }

                if (!TryAddBinding(context, compilation, consumer, member, attributes, schemas, sources))
                {
                    isValid = false;
                }
            }

            if (isValid && sources.Count != 0)
            {
                var ns = consumer.ContainingNamespace;
                var typeName = ns.IsGlobalNamespace ? consumer.MetadataName : $"{ns.ToDisplayString()}.{consumer.MetadataName}";
                var hintName = typeName + ".LiveConfig.Bindings.g.cs";
                context.AddSource(hintName, EmitterHelpers.Wrap(consumer, WriteBindingMethod(sources.Values)));
            }
        }

        private static bool TryAddBinding(
            GeneratorExecutionContext context,
            Compilation compilation,
            INamedTypeSymbol consumer,
            ISymbol member,
            AttributeData[] attributes,
            Dictionary<INamedTypeSymbol, ConfigSchema> schemas,
            Dictionary<string, BindingSource> sources
        )
        {
            var attribute = attributes[0];
            var location = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                           ?? member.Locations.FirstOrDefault();
            var targetType = GetTargetType(member);
            if (attributes.Length != 1 || targetType == null)
            {
                Report(context, InvalidTarget, location,
                    $"'{member.Name}' must be a writable instance field or a non-generic instance void method " +
                    "with one by-value parameter and a single TrackChange attribute.");
                return false;
            }

            if (attribute.ConstructorArguments.Length != 2)
            {
                return false;
            }

            var sourceName = attribute.ConstructorArguments[0].Value as string;
            var path = attribute.ConstructorArguments[1].Value as string;
            var source = FindConfigSource(compilation, consumer, sourceName);
            if (source == null)
            {
                Report(context, InvalidSource, location,
                    $"'{sourceName}' must name an accessible instance field or readable property of a [LiveConfig] type.");
                return false;
            }

            if (!TryFindPath(compilation, source, path, schemas, out var valueType, out var bit, out var readerName))
            {
                var useMetadata = !SymbolEqualityComparer.Default.Equals(source.ContainingAssembly, compilation.Assembly);
                var paths = useMetadata
                    ? ExportedPaths(source).Select(export => export.Path)
                    : schemas.TryGetValue(source, out var schema) ? schema?.Paths : null;
                Report(context, InvalidPath, location, BindingPathDiagnostic.Describe(source, path, paths, useMetadata));
                return false;
            }

            if (!ConfigReadAccess.CanBindAs(compilation, valueType, targetType))
            {
                Report(context, InvalidType, location,
                    $"'{member.Name}' has type '{targetType.ToDisplayString()}', but '{path}' on " +
                    $"'{source.ToDisplayString()}' has type '{valueType.ToDisplayString()}'.");
                return false;
            }

            if (!ConfigReadAccess.TryGetPath(compilation, consumer, source, path, valueType, targetType,
                    out var readSuffix, out var readType))
            {
                if (readerName == null || !compilation.IsSymbolAccessibleWithin(valueType, consumer.ContainingAssembly))
                {
                    Report(context, InvalidPath, location,
                        $"'{path}' can be tracked, but its generated reader would require an inaccessible type.");
                    return false;
                }

                readSuffix = ".Live." + EmitterHelpers.Id(readerName) + "()";
                readType = valueType;
            }

            if (!sources.TryGetValue(sourceName, out var bindingSource))
            {
                bindingSource = new BindingSource(sourceName, EmitterHelpers.Id(sourceName + "Source"));
                sources.Add(sourceName, bindingSource);
            }

            // An exact binding can require the original collection even if another target uses a read-only getter.
            // That original value can also supply every compatible interface target on the same bit.
            if (!bindingSource.Reads.ContainsKey(bit) || SymbolEqualityComparer.Default.Equals(readType, valueType))
            {
                bindingSource.Reads[bit] = (readType, readSuffix);
            }

            var assignment = new BindingTarget(member.Name, bit, targetType);
            if (member is IFieldSymbol)
            {
                bindingSource.Fields.Add(assignment);
            }
            else
            {
                bindingSource.Methods.Add(assignment);
            }

            return true;
        }

        private static ITypeSymbol GetTargetType(ISymbol member)
        {
            if (member is IFieldSymbol field && !field.IsStatic && !field.IsReadOnly && !field.IsFixedSizeBuffer)
            {
                return field.Type;
            }

            if (member is IMethodSymbol method && method.MethodKind == MethodKind.Ordinary &&
                !method.IsStatic && method.Arity == 0 && method.ReturnsVoid &&
                method.Parameters.Length == 1 && method.Parameters[0].RefKind == RefKind.None)
            {
                return method.Parameters[0].Type;
            }

            return null;
        }

        private static INamedTypeSymbol FindConfigSource(Compilation compilation, INamedTypeSymbol consumer, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            for (var current = consumer; current != null; current = current.BaseType)
            {
                var members = current.GetMembers(name);
                if (members.IsEmpty)
                {
                    continue;
                }

                foreach (var member in members)
                {
                    if (member.IsStatic || !compilation.IsSymbolAccessibleWithin(member, consumer))
                    {
                        continue;
                    }

                    ITypeSymbol sourceType = null;
                    if (member is IFieldSymbol field)
                    {
                        sourceType = field.Type;
                    }
                    else if (member is IPropertySymbol property && !property.IsIndexer && property.GetMethod != null &&
                             compilation.IsSymbolAccessibleWithin(property.GetMethod, consumer))
                    {
                        sourceType = property.Type;
                    }

                    if (sourceType is INamedTypeSymbol config &&
                        ConfigSchema.HasAttribute(config, ConfigSchema.ConfigAttribute))
                    {
                        return config;
                    }
                }

                return null;
            }

            return null;
        }

        private static bool TryFindPath(
            Compilation compilation,
            INamedTypeSymbol config,
            string path,
            Dictionary<INamedTypeSymbol, ConfigSchema> schemas,
            out ITypeSymbol valueType,
            out int bit,
            out string readerName
        )
        {
            valueType = null;
            bit = 0;
            readerName = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            // A project reference may expose both source declarations and generated members in the IDE.
            if (!SymbolEqualityComparer.Default.Equals(config.ContainingAssembly, compilation.Assembly))
            {
                return TryFindExportedPath(config, path, out valueType, out bit, out readerName);
            }

            if (!schemas.TryGetValue(config, out var schema))
            {
                schema = ConfigSchema.Build(compilation, config, _ => { });
                schemas.Add(config, schema);
            }

            var node = schema?.Find(path);
            if (node == null)
            {
                return false;
            }

            valueType = node.Symbol.Type;
            bit = node.Bit;
            readerName = node.ReaderName;
            return true;
        }

        private static bool TryFindExportedPath(
            INamedTypeSymbol config, string path, out ITypeSymbol valueType, out int bit, out string readerName
        )
        {
            valueType = null;
            bit = 0;
            readerName = null;
            foreach (var entry in ExportedPaths(config))
            {
                if (entry.Path == path)
                {
                    valueType = entry.Method.ReturnType;
                    bit = entry.Bit;
                    readerName = entry.Method.Name;
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<(string Path, int Bit, IMethodSymbol Method)> ExportedPaths(INamedTypeSymbol config)
        {
            var liveProperty = config.GetMembers("Live").OfType<IPropertySymbol>()
                .FirstOrDefault(property => !property.IsStatic && property.GetMethod != null);
            if (!(liveProperty?.Type is INamedTypeSymbol liveApi))
            {
                yield break;
            }

            foreach (var member in liveApi.GetMembers().OfType<IMethodSymbol>())
            {
                foreach (var attribute in member.GetAttributes())
                {
                    if (IsAttribute(attribute, PathAttributeName) && attribute.ConstructorArguments.Length == 2 &&
                        attribute.ConstructorArguments[0].Value is string path &&
                        attribute.ConstructorArguments[1].Value is int bit)
                    {
                        yield return (path, bit, member);
                    }
                }
            }
        }

        private static string WriteBindingMethod(IEnumerable<BindingSource> sources)
        {
            var source = new StringBuilder();
            source.AppendLine("private global::System.IDisposable _liveConfigSubscriptions;");
            source.AppendLine();
            source.AppendLine("private void SetupLiveConfig()");
            source.AppendLine("{");
            source.AppendLine("    DisposeLiveConfig();");
            source.AppendLine("    _liveConfigSubscriptions = CreateLiveConfigSubscriptions();");
            source.AppendLine("}");
            source.AppendLine();
            source.AppendLine("private void DisposeLiveConfig()");
            source.AppendLine("{");
            source.AppendLine("    _liveConfigSubscriptions?.Dispose();");
            source.AppendLine("    _liveConfigSubscriptions = null;");
            source.AppendLine("}");
            source.AppendLine();
            source.AppendLine("private global::System.IDisposable CreateLiveConfigSubscriptions()");
            source.AppendLine("{");
            foreach (var binding in sources)
            {
                source.AppendLine($"    var {binding.LocalName} = this.{EmitterHelpers.Id(binding.MemberName)};");
                source.AppendLine($"    if ((global::UnityEngine.Object){binding.LocalName} == null)");
                source.AppendLine("    {");
                source.AppendLine("        throw new global::System.InvalidOperationException(" +
                                  $"\"Assign '{binding.MemberName}' before calling SetupLiveConfig().\");");
                source.AppendLine("    }");
            }

            source.AppendLine();
            foreach (var binding in sources)
            {
                foreach (var field in binding.Fields)
                {
                    source.AppendLine($"    {AssignField(binding, field)}");
                }

                foreach (var method in binding.MethodValues())
                {
                    source.AppendLine(
                        $"    {EmitterHelpers.TypeName(binding.Reads[method.Bit].Type)} {MethodValue(binding, method)} = default;");
                }
            }

            source.AppendLine("    var subscriptions = new global::FatLarva.LiveConfig.DisposableGroup();");
            source.AppendLine("    try");
            source.AppendLine("    {");
            foreach (var binding in sources)
            {
                WriteSubscriptionStart(source, binding);
                WriteValueUpdates(source, binding);
                WriteSubscriptionEnd(source, true);
                if (binding.Methods.Count != 0)
                {
                    WriteSubscriptionStart(source, binding);
                    foreach (var method in binding.Methods)
                    {
                        var argument = MethodValue(binding, method);
                        if (!SymbolEqualityComparer.Default.Equals(binding.Reads[method.Bit].Type, method.Type))
                        {
                            // Select the annotated overload even when a concrete-collection overload also exists.
                            argument = $"({EmitterHelpers.TypeName(method.Type)}){argument}";
                        }

                        WriteChangeCheck(source, binding, method.Bit,
                            $"this.{EmitterHelpers.Id(method.MemberName)}({argument});");
                    }

                    WriteSubscriptionEnd(source, false);
                }
            }

            source.AppendLine("        return subscriptions;");
            source.AppendLine("    }");
            source.AppendLine("    catch");
            source.AppendLine("    {");
            source.AppendLine("        subscriptions.Dispose();");
            source.AppendLine("        throw;");
            source.AppendLine("    }");
            source.AppendLine("}");
            return source.ToString();
        }

        private static void WriteSubscriptionStart(StringBuilder source, BindingSource binding)
        {
            source.AppendLine($"        subscriptions.Add({binding.LocalName}.Live.Subscribe(");
            source.AppendLine("            changes =>");
            source.AppendLine("            {");
        }

        private static void WriteValueUpdates(StringBuilder source, BindingSource binding)
        {
            var assignments = binding.Fields.Select(field =>
                    new { Target = field, Destination = "this." + EmitterHelpers.Id(field.MemberName) })
                .Concat(binding.MethodValues().Select(method =>
                    new { Target = method, Destination = MethodValue(binding, method) }));
            foreach (var group in assignments.GroupBy(assignment => assignment.Target.Bit))
            {
                var targets = group.ToArray();
                var value = ReadValue(binding, targets[0].Target);
                var statements = new List<string>();
                if (targets.Length > 1)
                {
                    statements.Add($"var value = {value};");
                    value = "value";
                }

                statements.AddRange(targets.Select(target => $"{target.Destination} = {value};"));
                WriteChangeCheck(source, binding, group.Key, statements.ToArray());
            }
        }

        private static void WriteChangeCheck(
            StringBuilder source,
            BindingSource binding,
            int bit,
            params string[] statements
        )
        {
            source.AppendLine($"                if ({binding.LocalName}.Live.HasChanged(changes, {bit}))");
            source.AppendLine("                {");
            foreach (var statement in statements)
            {
                source.AppendLine($"                    {statement}");
            }

            source.AppendLine("                }");
        }

        private static void WriteSubscriptionEnd(StringBuilder source, bool beforeCallbacks)
        {
            source.AppendLine("            },");
            source.AppendLine(beforeCallbacks ? "            true));" : "            false));");
        }

        private static string AssignField(BindingSource binding, BindingTarget target)
        {
            return $"this.{EmitterHelpers.Id(target.MemberName)} = {ReadValue(binding, target)};";
        }

        private static string MethodValue(BindingSource binding, BindingTarget target)
        {
            return $"{binding.LocalName}Value{target.Bit}";
        }

        private static string ReadValue(BindingSource binding, BindingTarget target)
        {
            return binding.LocalName + binding.Reads[target.Bit].Suffix;
        }

        private static bool IsAttribute(AttributeData attribute, string metadataName)
        {
            return attribute.AttributeClass?.ToDisplayString() == metadataName;
        }

        private static void Report(
            GeneratorExecutionContext context, DiagnosticDescriptor descriptor, Location location, string message
        )
        {
            context.ReportDiagnostic(Diagnostic.Create(descriptor, location, message));
        }

        private sealed class BindingSource
        {
            public BindingSource(string memberName, string localName)
            {
                MemberName = memberName;
                LocalName = localName;
            }

            public string MemberName { get; }
            public string LocalName { get; }
            public List<BindingTarget> Fields { get; } = new List<BindingTarget>();
            public List<BindingTarget> Methods { get; } = new List<BindingTarget>();
            public Dictionary<int, (ITypeSymbol Type, string Suffix)> Reads { get; } =
                new Dictionary<int, (ITypeSymbol, string)>();

            public IEnumerable<BindingTarget> MethodValues()
            {
                return Methods.GroupBy(method => method.Bit).Select(group => group.First());
            }
        }

        private sealed class BindingTarget
        {
            public BindingTarget(string memberName, int bit, ITypeSymbol type)
            {
                MemberName = memberName;
                Bit = bit;
                Type = type;
            }

            public string MemberName { get; }
            public int Bit { get; }
            public ITypeSymbol Type { get; }
        }
    }
}
