using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FatLarva.LiveConfig.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace FatLarva.LiveConfig.Tests
{
    [TestFixture]
    public sealed partial class BindingDiagnosticTests
    {
        // The metadata fixture exposes the path readers used by already-built config assemblies.
        private const string Config = """
            using System;
            using System.Collections.Generic;
            using FatLarva.LiveConfig;
            using UnityEngine;

            namespace UnityEngine
            {
                public class ScriptableObject { }
                public sealed class SerializeReference : Attribute { }
            }

            [Serializable] public struct RecoilSettings { public float Kick; }
            [Serializable] public class AimSettings { [TrackChildren] public RecoilSettings Recoil; }
            [LiveConfig] public sealed partial class Config : ScriptableObject
            {
                [TrackChildren] public AimSettings Aim;
                public AimSettings HipFire;
                public List<float> Delays;
                [SerializeReference] public AimSettings Pattern;
            #if PUBLISHED_CONFIG
                public enum Field
                {
                    [LiveConfigPath("Hidden", 6)] Hidden
                }
                public Api Live => null;
                public sealed class Api
                {
                    [LiveConfigPath("Aim", 0)] public AimSettings ReadAim() => default;
                    [LiveConfigPath("Delays", 1)] public List<float> ReadDelays() => default;
                    [LiveConfigPath("HipFire", 2)] public AimSettings ReadHipFire() => default;
                    [LiveConfigPath("Pattern", 3)] public AimSettings ReadPattern() => default;
                    [LiveConfigPath("Aim.Recoil", 4)] public RecoilSettings ReadRecoil() => default;
                    [LiveConfigPath("Aim.Recoil.Kick", 5)] public float ReadKick() => default;
                }
            #endif
            }
            """;

        private static readonly CSharpParseOptions Editor = new CSharpParseOptions(
            LanguageVersion.CSharp10, preprocessorSymbols: new[] { "UNITY_EDITOR" });

        private static readonly MetadataReference[] References =
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Append(typeof(TrackChangeAttribute).Assembly.Location)
            .Append(typeof(LiveConfigPathAttribute).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();

        [TestCase(false)]
        [TestCase(true)]
        public void TypoIdentifiesFirstInvalidSegmentAndSuggestsSibling(bool referenced)
        {
            var message = GetDiagnostic(referenced, "Aim.Reciol.Kick", "float", "LCFG104");
            Assert.That(message, Does.Contain("segment 'Reciol' under 'Aim'").And.Contain("Did you mean 'Recoil'?"));
            Assert.That(message, Does.Not.Contain("[TrackChildren]"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HiddenBranchNamesFieldToAnnotate(bool referenced)
        {
            var message = GetDiagnostic(referenced, "HipFire.Recoil.Kick", "float", "LCFG104");
            Assert.That(message, Does.Contain("HipFire").And.Contain("[TrackChildren]"));
        }

        [TestCase(false, "Delays.0", "whole collection")]
        [TestCase(true, "Delays[0]", "whole collection")]
        [TestCase(false, "Pattern.Recoil", "[SerializeReference] graph")]
        [TestCase(true, "Pattern.Recoil", "[SerializeReference] graph")]
        public void AtomicFieldReportsBoundary(bool referenced, string path, string expected)
        {
            var message = GetDiagnostic(referenced, path, "float", "LCFG104");
            Assert.That(message, Does.Contain(expected));
            Assert.That(message, Does.Not.Contain("[TrackChildren]"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncompatibleReadOnlyBindingIsRejected(bool referenced)
        {
            var message = GetDiagnostic(referenced, "Delays", "IReadOnlyList<string>", "LCFG105");
            Assert.That(message, Does.Contain("Delays"));
        }

        private static string GetDiagnostic(bool referenced, string path, string target, string id)
        {
            var member = $"[TrackChange(nameof(_config), \"{path}\")] private {target} _value;";
            var diagnostics = GetBindingDiagnostics(referenced, member);
            Assert.That(diagnostics.Select(d => d.Id), Is.EqualTo(new[] { id }),
                string.Join("\n", diagnostics.Select(d => d.ToString())));
            return diagnostics.Single().GetMessage();
        }

        private static Diagnostic[] GetBindingDiagnostics(bool referenced, string member)
        {
            var consumer = $$"""
                using FatLarva.LiveConfig;
                using System.Collections.Generic;
                public sealed partial class Consumer
                {
                    private Config _config;
                    {{member}}
                }
                """;
            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
            var compilation = CSharpCompilation.Create("TestConsumer",
                new[] { CSharpSyntaxTree.ParseText(consumer, Editor) }, References, options);
            if (referenced)
            {
                var published = Editor.WithPreprocessorSymbols("UNITY_EDITOR", "PUBLISHED_CONFIG");
                var model = CSharpCompilation.Create("PublishedConfig",
                    new[] { CSharpSyntaxTree.ParseText(Config, published) }, References, options);
                using var image = new MemoryStream();
                var result = model.Emit(image);
                Assert.That(result.Success, Is.True, string.Join("\n", result.Diagnostics));
                compilation = compilation.AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
            }
            else
            {
                compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Config, Editor));
            }

            Assert.That(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new LiveConfigGenerator() }, parseOptions: Editor);
            return driver.RunGenerators(compilation).GetRunResult().Diagnostics.ToArray();
        }
    }
}
