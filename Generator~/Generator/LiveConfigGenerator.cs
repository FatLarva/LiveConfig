using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FatLarva.LiveConfig.Generator
{
    [Generator]
    public sealed class LiveConfigGenerator : ISourceGenerator
    {
        public void Initialize(GeneratorInitializationContext context)
        {
            context.RegisterForSyntaxNotifications(() => new Candidates());
        }

        public void Execute(GeneratorExecutionContext context)
        {
            if (!(context.SyntaxReceiver is Candidates candidates) ||
                !(context.Compilation is CSharpCompilation original) ||
                original.GetTypeByMetadataName(ConfigSchema.ConfigAttribute) == null)
            {
                return;
            }

            var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            CSharpCompilation compilation = null;
            foreach (var declaration in candidates.Types)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (!(declaration.SyntaxTree.Options is CSharpParseOptions options) ||
                    !options.PreprocessorSymbolNames.Contains("UNITY_EDITOR"))
                {
                    continue;
                }

                var semanticModel = original.GetSemanticModel(declaration.SyntaxTree);
                if (!(semanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is INamedTypeSymbol type) ||
                    !seen.Add(type))
                {
                    continue;
                }

                var isConfig = ConfigSchema.HasAttribute(type, ConfigSchema.ConfigAttribute);
                var isConsumer = type.GetMembers().Any(member =>
                    ConfigSchema.HasAttribute(member, ConfigSchema.BindingAttribute));
                if (!isConfig && !isConsumer)
                {
                    continue;
                }

                // Unity serializes private fields from referenced asmdefs. Use one symbol model for the
                // schema, access checks and bindings, and create it only for assemblies that use LiveConfig.
                compilation ??= original.WithOptions(original.Options.WithMetadataImportOptions(MetadataImportOptions.All));
                if (compilation != original)
                {
                    type = (INamedTypeSymbol)compilation.GetSemanticModel(declaration.SyntaxTree)
                        .GetDeclaredSymbol(declaration, context.CancellationToken);
                }

                if (isConfig)
                {
                    var schema = ConfigSchema.Build(compilation, type, context.ReportDiagnostic);
                    if (schema != null)
                    {
                        ConfigEmitter.Emit(context, compilation, schema);
                    }
                }

                if (isConsumer)
                {
                    BindingEmitter.Emit(context, compilation, type);
                }
            }
        }

        private sealed class Candidates : ISyntaxReceiver
        {
            public List<TypeDeclarationSyntax> Types { get; } = new List<TypeDeclarationSyntax>();

            public void OnVisitSyntaxNode(SyntaxNode syntaxNode)
            {
                if (syntaxNode is TypeDeclarationSyntax declaration &&
                    (declaration.AttributeLists.Count != 0 || declaration.Members.Any(HasAttributes)))
                {
                    Types.Add(declaration);
                }
            }

            private static bool HasAttributes(MemberDeclarationSyntax member)
            {
                return member is FieldDeclarationSyntax field && field.AttributeLists.Count != 0 ||
                    member is MethodDeclarationSyntax method && method.AttributeLists.Count != 0;
            }
        }
    }

    internal static class EmitterHelpers
    {
        internal static bool IsSupportedPartial(INamedTypeSymbol type)
        {
            return type.TypeKind == TypeKind.Class && !type.IsStatic && !type.IsRecord &&
                type.ContainingType == null && type.DeclaringSyntaxReferences.Any(reference =>
                    reference.GetSyntax() is ClassDeclarationSyntax declaration &&
                    declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
                    !declaration.Modifiers.Any(modifier => modifier.ValueText == "file"));
        }

        internal static string TypeName(ITypeSymbol type)
        {
            return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        internal static string Id(string name)
        {
            return "@" + name;
        }

        internal static string Literal(string value)
        {
            return SymbolDisplay.FormatLiteral(value, true);
        }

        internal static string Wrap(INamedTypeSymbol type, string members)
        {
            var builder = new StringBuilder("// <auto-generated/>\n#if UNITY_EDITOR\n");
            var ns = type.ContainingNamespace;
            var indent = "";
            if (!ns.IsGlobalNamespace)
            {
                builder.AppendLine($"namespace {ns.ToDisplayString()}");
                builder.AppendLine("{");
                indent = "    ";
            }

            var parameters = type.Arity == 0
                ? ""
                : "<" + string.Join(", ", type.TypeParameters.Select(parameter => Id(parameter.Name))) + ">";
            builder.AppendLine($"{indent}partial class {Id(type.Name)}{parameters}");
            builder.AppendLine(indent + "{");
            foreach (var line in members.TrimEnd().Split('\n'))
            {
                var content = line.TrimEnd('\r');
                builder.AppendLine(content.Length == 0 ? "" : indent + "    " + content);
            }

            builder.AppendLine(indent + "}");
            if (!ns.IsGlobalNamespace)
            {
                builder.AppendLine("}");
            }

            builder.AppendLine("#endif");
            return builder.ToString();
        }
    }
}
