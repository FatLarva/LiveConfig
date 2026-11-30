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
    public sealed class LiveConfigLifecycleAnalyzer : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor MissingSetup = new DiagnosticDescriptor(
            "LCFG106", "LiveConfig setup call is missing", "{0}",
            "LiveConfig", DiagnosticSeverity.Warning, true);
        private static readonly DiagnosticDescriptor MissingDisposal = new DiagnosticDescriptor(
            "LCFG107", "LiveConfig disposal call is missing", "{0}",
            "LiveConfig", DiagnosticSeverity.Warning, true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(MissingSetup, MissingDisposal);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolStartAction(AnalyzeConsumer, SymbolKind.NamedType);
        }

        private static void AnalyzeConsumer(SymbolStartAnalysisContext context)
        {
            var consumer = (INamedTypeSymbol)context.Symbol;
            var setup = FindGeneratedMethod(consumer, "SetupLiveConfig");
            var disposal = FindGeneratedMethod(consumer, "DisposeLiveConfig");
            if (setup == null || disposal == null)
            {
                return;
            }

            var hasSetup = 0;
            var hasDisposal = 0;
            context.RegisterOperationBlockStartAction(block =>
            {
                if (!(block.OwningSymbol is IMethodSymbol method) || method.IsStatic ||
                    method.MethodKind == MethodKind.LocalFunction || method.MethodKind == MethodKind.AnonymousFunction ||
                    !SymbolEqualityComparer.Default.Equals(method.ContainingType, consumer))
                {
                    return;
                }

                block.RegisterOperationAction(operation =>
                {
                    var call = (IInvocationOperation)operation.Operation;
                    var callsSetup = SymbolEqualityComparer.Default.Equals(call.TargetMethod, setup);
                    var callsDisposal = SymbolEqualityComparer.Default.Equals(call.TargetMethod, disposal);
                    if ((!callsSetup && !callsDisposal) || !IsDirectInstanceCall(call))
                    {
                        return;
                    }

                    if (callsSetup)
                    {
                        Interlocked.Exchange(ref hasSetup, 1);
                    }

                    if (callsDisposal)
                    {
                        Interlocked.Exchange(ref hasDisposal, 1);
                    }
                }, OperationKind.Invocation);
            });

            context.RegisterSymbolEndAction(end => ReportMissingCalls(
                end, consumer, Volatile.Read(ref hasSetup) != 0, Volatile.Read(ref hasDisposal) != 0));
        }

        private static void ReportMissingCalls(
            SymbolAnalysisContext context, INamedTypeSymbol consumer, bool hasSetup, bool hasDisposal
        )
        {
            var location = consumer.Locations.FirstOrDefault(location =>
                location.IsInSource && !IsGeneratedBindings(location.SourceTree));
            var isUnityObject = IsUnityObject(consumer);
            if (!hasSetup)
            {
                var guidance = isUnityObject
                    ? "Call SetupLiveConfig() in OnEnable after assigning the config references"
                    : "Call SetupLiveConfig() from initialization after assigning the config references";
                context.ReportDiagnostic(Diagnostic.Create(MissingSetup, location,
                    $"'{consumer.Name}' has no direct call to its generated SetupLiveConfig() in its instance members. {guidance}."));
            }

            if (!hasDisposal)
            {
                var guidance = isUnityObject
                    ? "Call DisposeLiveConfig() in OnDisable to release the subscriptions"
                    : "Call DisposeLiveConfig() from Dispose or the consumer's teardown method to release the subscriptions";
                context.ReportDiagnostic(Diagnostic.Create(MissingDisposal, location,
                    $"'{consumer.Name}' has no direct call to its generated DisposeLiveConfig() in its instance members. {guidance}."));
            }
        }

        private static IMethodSymbol FindGeneratedMethod(INamedTypeSymbol consumer, string name)
        {
            return consumer.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(method =>
                !method.IsStatic && method.Parameters.IsEmpty &&
                method.DeclaringSyntaxReferences.Any(reference => IsGeneratedBindings(reference.SyntaxTree)));
        }

        private static bool IsGeneratedBindings(SyntaxTree tree)
        {
            return tree != null && tree.FilePath.EndsWith(".LiveConfig.Bindings.g.cs", StringComparison.Ordinal);
        }

        private static bool IsDirectInstanceCall(IInvocationOperation call)
        {
            for (var parent = call.Parent; parent != null; parent = parent.Parent)
            {
                if (parent is IAnonymousFunctionOperation || parent is ILocalFunctionOperation || parent is INameOfOperation)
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

        private static bool IsUnityObject(INamedTypeSymbol type)
        {
            for (var current = type.BaseType; current != null; current = current.BaseType)
            {
                var name = current.ToDisplayString();
                if (name == "UnityEngine.MonoBehaviour" || name == "UnityEngine.ScriptableObject")
                {
                    return true;
                }
            }

            return false;
        }
    }
}
