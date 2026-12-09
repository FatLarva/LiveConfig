using System;
using System.IO;
using System.Linq;
using FatLarva.LiveConfig.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace FatLarva.LiveConfig.Tests
{
    public sealed class StructSnapshotTests
    {
        private static readonly CSharpParseOptions Editor =
            CSharpParseOptions.Default.WithPreprocessorSymbols("UNITY_EDITOR");

        [Test]
        public void FiniteGenericNestingExpandsAndRecursiveArraysStopAtTheCollection()
        {
            var compilation = Compile("""
                using FatLarva.LiveConfig;
                namespace UnityEngine { public class ScriptableObject { } }
                [System.Serializable] public struct Box<T> { [TrackChildren] public T Value; }
                [System.Serializable] public struct Interval { public float Max; }
                [System.Serializable] public struct Node { public Node[] Children; }
                [LiveConfig] public sealed partial class Config : UnityEngine.ScriptableObject
                {
                    [TrackChildren] public Box<Box<Interval>> Bounds;
                    [TrackChildren] public Node Tree;
                }
                """);
            Assert.That(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
            var generated = Generate(compilation);
            Assert.That(generated.Diagnostics, Is.Empty);
            var source = generated.GeneratedTrees.Single().ToString();
            Assert.That(source, Does.Contain("\"Bounds.Value.Value.Max\""));
            Assert.That(source, Does.Contain("\"Tree.Children\""));
        }

        [Test]
        public void InvalidSelfContainingGenericStructLeavesTheCompilerDiagnosticIntact()
        {
            var compilation = Compile("""
                using FatLarva.LiveConfig;
                namespace UnityEngine { public class ScriptableObject { } }
                [System.Serializable] public struct Recursive<T> { public Recursive<Recursive<T>> Next; }
                [LiveConfig] public sealed partial class Config : UnityEngine.ScriptableObject
                {
                    public Recursive<int> Incomplete;
                }
                """);
            var generated = Generate(compilation);
            Assert.That(generated.Results.Single().Exception, Is.Null);
            Assert.That(compilation.GetDiagnostics().Select(d => d.Id), Does.Contain("CS0523"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncompleteStructUsesWholeSerializedSnapshotAndPreservesExposedChildren(bool externalLayout)
        {
            const string value = """
                [System.Serializable] public struct Tuning
                {
                    public int Known;
                    public decimal Unsupported;
                }
                """;
            const string config = """
                using FatLarva.LiveConfig;
                namespace UnityEngine { public class ScriptableObject { } }
                [LiveConfig] public sealed partial class Config : UnityEngine.ScriptableObject
                {
                    public Tuning Whole;
                    [TrackChildren] public Tuning Expanded;
                }
                """;
            var compilation = Compile(config);
            var valueTree = CSharpSyntaxTree.ParseText(value, Editor);
            if (externalLayout)
            {
                using var image = new MemoryStream();
                var result = compilation.RemoveAllSyntaxTrees().WithAssemblyName("Values").AddSyntaxTrees(valueTree)
                    .Emit(image);
                Assert.That(result.Success, Is.True, string.Join("\n", result.Diagnostics));
                compilation = compilation.AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
            }
            else
            {
                compilation = compilation.AddSyntaxTrees(valueTree);
            }

            Assert.That(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
            var generated = Generate(compilation);
            Assert.That(generated.Diagnostics.Select(d => d.Id), Is.EqualTo(new[] { "LCFG002" }));
            Assert.That(generated.Diagnostics.Single().GetMessage(), Does.Contain("Expanded.Unsupported"));
            var source = generated.GeneratedTrees.Single().ToString();
            Assert.That(source, Does.Contain("Capture(serialized, \"Whole\", allowMissing: true)"));
            Assert.That(source, Does.Contain("Capture(serialized, \"Expanded\", allowMissing: true)"));
            Assert.That(source, Does.Contain("\"Expanded.Known\""));
            Assert.That(source, Does.Not.Contain("\"Whole.Known\""));
        }

        private static CSharpCompilation Compile(string text)
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
                .Append(typeof(TrackChangeAttribute).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            return CSharpCompilation.Create("ConfigTests",
                new[] { CSharpSyntaxTree.ParseText(text, Editor) }, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        }

        private static GeneratorDriverRunResult Generate(CSharpCompilation compilation)
        {
            GeneratorDriver driver =
                CSharpGeneratorDriver.Create(new[] { new LiveConfigGenerator() }, parseOptions: Editor);
            return driver.RunGenerators(compilation).GetRunResult();
        }
    }
}
