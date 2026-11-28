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

        public static void Emit(GeneratorExecutionContext context, INamedTypeSymbol consumer)
        {
            var consumerLocation = consumer.Locations.FirstOrDefault();
            if (!EmitterHelpers.IsSupportedPartial(consumer))
            {
                Report(context, InvalidConsumer, consumerLocation,
                    $"TrackChange consumer '{consumer.Name}' must be a top-level, non-generic, partial instance class.");
                return;
            }

            if (consumer.GetMembers("BindConfigChanges").Any(member =>
                    !(member is IMethodSymbol method) || (method.Arity == 0 && method.Parameters.Length == 0)))
            {
                Report(context, InvalidConsumer, consumerLocation,
                    $"'{consumer.Name}' already declares a member that conflicts with BindConfigChanges().");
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

                if (!TryAddBinding(context, consumer, member, attributes, schemas, sources))
                {
                    isValid = false;
                }
            }

            if (isValid && sources.Count != 0)
            {
                var hintName = consumer.ToDisplayString() + ".LiveConfig.Bindings.g.cs";
                context.AddSource(hintName, EmitterHelpers.Wrap(consumer, WriteBindingMethod(sources.Values)));
            }
        }

        private static bool TryAddBinding(
            GeneratorExecutionContext context,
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
            var source = FindConfigSource(context.Compilation, consumer, sourceName);
            if (source == null)
            {
                Report(context, InvalidSource, location,
                    $"'{sourceName}' must name an accessible instance field or readable property of a [LiveConfig] type.");
                return false;
            }

            if (!TryFindPath(context.Compilation, source, path, schemas, out var valueType, out var bit))
            {
                Report(context, InvalidPath, location,
                    $"'{path}' is not a tracked serialized field path on '{source.ToDisplayString()}'. " +
                    "Mark a serialized struct field with [TrackChildren] to use its child paths.");
                return false;
            }

            if (!SymbolEqualityComparer.Default.Equals(targetType, valueType))
            {
                Report(context, InvalidType, location,
                    $"'{member.Name}' has type '{targetType.ToDisplayString()}', but '{path}' on " +
                    $"'{source.ToDisplayString()}' has type '{valueType.ToDisplayString()}'.");
                return false;
            }

            if (!sources.TryGetValue(sourceName, out var bindingSource))
            {
                bindingSource = new BindingSource(sourceName, $"__liveConfigSource{sources.Count}");
                sources.Add(sourceName, bindingSource);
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
            out int bit
        )
        {
            valueType = null;
            bit = 0;
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            if (config.DeclaringSyntaxReferences.Length == 0)
            {
                return TryFindExportedPath(config, path, out valueType, out bit);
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
            return true;
        }

        private static bool TryFindExportedPath(
            INamedTypeSymbol config, string path, out ITypeSymbol valueType, out int bit
        )
        {
            foreach (var member in config.GetMembers().OfType<IMethodSymbol>())
            {
                foreach (var attribute in member.GetAttributes())
                {
                    if (IsAttribute(attribute, PathAttributeName) && attribute.ConstructorArguments.Length == 2 &&
                        attribute.ConstructorArguments[0].Value is string candidate && candidate == path &&
                        attribute.ConstructorArguments[1].Value is int fieldBit)
                    {
                        valueType = member.ReturnType;
                        bit = fieldBit;
                        return true;
                    }
                }
            }

            valueType = null;
            bit = 0;
            return false;
        }

        private static string WriteBindingMethod(IEnumerable<BindingSource> sources)
        {
            var source = new StringBuilder();
            source.AppendLine("public global::System.IDisposable BindConfigChanges()");
            source.AppendLine("{");
            foreach (var binding in sources)
            {
                source.AppendLine($"    var {binding.LocalName} = this.{EmitterHelpers.Id(binding.MemberName)};");
                source.AppendLine($"    if ((global::UnityEngine.Object){binding.LocalName} == null)");
                source.AppendLine("    {");
                source.AppendLine("        throw new global::System.InvalidOperationException(" +
                                  $"\"Assign '{binding.MemberName}' before calling BindConfigChanges().\");");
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
                        $"    {EmitterHelpers.TypeName(method.Type)} {MethodValue(binding, method)} = default;");
                }
            }

            source.AppendLine("    var subscriptions = new global::FatLarva.LiveConfig.DisposableGroup();");
            source.AppendLine("    try");
            source.AppendLine("    {");
            foreach (var binding in sources)
            {
                WriteSubscriptionStart(source, binding);
                foreach (var field in binding.Fields)
                {
                    WriteChangeCheck(source, field.Bit, AssignField(binding, field));
                }

                foreach (var method in binding.MethodValues())
                {
                    WriteChangeCheck(source, method.Bit, $"{MethodValue(binding, method)} = {ReadValue(binding, method)};");
                }

                WriteSubscriptionEnd(source, true);
                if (binding.Methods.Count != 0)
                {
                    WriteSubscriptionStart(source, binding);
                    foreach (var method in binding.Methods)
                    {
                        WriteChangeCheck(source, method.Bit,
                            $"this.{EmitterHelpers.Id(method.MemberName)}({MethodValue(binding, method)});");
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
            source.AppendLine($"        subscriptions.Add({binding.LocalName}.__LiveConfigSubscribe(");
            source.AppendLine("            changes =>");
            source.AppendLine("            {");
        }

        private static void WriteChangeCheck(StringBuilder source, int bit, string statement)
        {
            source.AppendLine($"                if (changes.__HasChanged({bit}))");
            source.AppendLine("                {");
            source.AppendLine($"                    {statement}");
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
            return $"{binding.LocalName}.__LiveConfigRead{target.Bit}()";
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
