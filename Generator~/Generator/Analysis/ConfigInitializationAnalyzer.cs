using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace FatLarva.LiveConfig.Generator
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ConfigInitializationAnalyzer : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor MissingInitialization = new DiagnosticDescriptor(
            "LCFG005", "LiveConfig initialization call is missing", "{0}",
            "LiveConfig", DiagnosticSeverity.Error, true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(MissingInitialization);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolStartAction(AnalyzeConfig, SymbolKind.NamedType);
        }

        private static void AnalyzeConfig(SymbolStartAnalysisContext context)
        {
            var config = (INamedTypeSymbol)context.Symbol;
            var initializer = config.GetMembers("InitializeLiveConfig").OfType<IMethodSymbol>().FirstOrDefault(method =>
                !method.IsStatic && method.Arity == 0 && method.Parameters.IsEmpty && method.ReturnsVoid &&
                IsGeneratedMethod(method));
            if (initializer == null)
            {
                return;
            }

            var onEnable = config.GetMembers("OnEnable").OfType<IMethodSymbol>()
                .FirstOrDefault(ConfigSchema.IsOnEnable);
            onEnable = onEnable?.PartialImplementationPart ?? onEnable;
            if (onEnable != null && IsGeneratedMethod(onEnable))
            {
                return;
            }

            var hasInitialization = 0;
            context.RegisterOperationBlockStartAction(block =>
            {
                if (onEnable == null || !SymbolEqualityComparer.Default.Equals(block.OwningSymbol, onEnable))
                {
                    return;
                }

                block.RegisterOperationAction(operation =>
                {
                    var call = (IInvocationOperation)operation.Operation;
                    if (SymbolEqualityComparer.Default.Equals(call.TargetMethod, initializer) &&
                        IsDirectInstanceCall(call))
                    {
                        Interlocked.Exchange(ref hasInitialization, 1);
                    }
                }, OperationKind.Invocation);
            });

            context.RegisterSymbolEndAction(end =>
            {
                if (Volatile.Read(ref hasInitialization) != 0)
                {
                    return;
                }

                var location = (onEnable ?? (ISymbol)config).Locations.FirstOrDefault(source =>
                    source.IsInSource && !IsGeneratedConfig(source.SourceTree));
                var guidance = onEnable == null
                    ? $"'{config.Name}' inherits OnEnable. Declare an OnEnable() on this class that preserves the base " +
                      "initialization behavior and directly calls InitializeLiveConfig() on this instance to capture the loaded config baseline."
                    : $"'{config.Name}.OnEnable()' has no direct call to its generated InitializeLiveConfig() on this instance. " +
                      "Call InitializeLiveConfig() inside OnEnable() to capture the loaded config baseline.";
                end.ReportDiagnostic(Diagnostic.Create(MissingInitialization, location, guidance));
            });
        }

        private static bool IsGeneratedMethod(IMethodSymbol method)
        {
            return method.DeclaringSyntaxReferences.Any(reference => IsGeneratedConfig(reference.SyntaxTree));
        }

        private static bool IsGeneratedConfig(SyntaxTree tree)
        {
            return tree != null && tree.FilePath.EndsWith(".LiveConfig.g.cs", StringComparison.Ordinal);
        }

        private static bool IsDirectInstanceCall(IInvocationOperation call)
        {
            for (IOperation current = call; current.Parent != null; current = current.Parent)
            {
                var parent = current.Parent;
                if (parent is IAnonymousFunctionOperation || parent is ILocalFunctionOperation ||
                    parent is INameOfOperation)
                {
                    return false;
                }

                if (parent is IConditionalOperation conditional &&
                    TryGetBooleanConstant(conditional.Condition, out var condition) &&
                    ((!condition && current == conditional.WhenTrue) ||
                     (condition && current == conditional.WhenFalse)))
                {
                    return false;
                }

                if (parent is IWhileLoopOperation whileLoop && whileLoop.ConditionIsTop && current == whileLoop.Body &&
                    TryGetBooleanConstant(whileLoop.Condition, out var whileCondition) && !whileCondition)
                {
                    return false;
                }

                if (parent is IForLoopOperation forLoop &&
                    (current == forLoop.Body || forLoop.AtLoopBottom.Contains(current)) &&
                    TryGetBooleanConstant(forLoop.Condition, out var forCondition) && !forCondition)
                {
                    return false;
                }
            }

            var instance = call.Instance;
            while (instance is IConversionOperation conversion && conversion.OperatorMethod == null)
            {
                instance = conversion.Operand;
            }

            return instance is IInstanceReferenceOperation reference &&
                   reference.ReferenceKind == InstanceReferenceKind.ContainingTypeInstance;
        }

        private static bool TryGetBooleanConstant(IOperation operation, out bool value)
        {
            if (operation != null && operation.ConstantValue.HasValue && operation.ConstantValue.Value is bool constant)
            {
                value = constant;
                return true;
            }

            value = false;
            return false;
        }
    }
}