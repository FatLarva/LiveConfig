using System.Linq;
using NUnit.Framework;

namespace FatLarva.LiveConfig.Tests
{
    public sealed partial class BindingDiagnosticTests
    {
        [TestCase("private float _value;")]
        [TestCase("private void Refresh(float value) { }")]
        public void MultiplePathsRequireAParameterlessMethod(string target)
        {
            var diagnostics =
                GetBindingDiagnostics(false, "[TrackChange(nameof(_config), \"Aim\", \"Delays\")] " + target);
            Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { "LCFG102" }));
            Assert.That(diagnostics.Single().GetMessage(), Does.Contain("parameterless"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReportsMistypedAdditionalPath(bool referenced)
        {
            var diagnostics = GetBindingDiagnostics(referenced,
                "[TrackChange(nameof(_config), \"Delays\", \"Aim.Reciol.Kick\")] private void Refresh() { }");
            Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { "LCFG104" }));
            Assert.That(diagnostics.Single().GetMessage(), Does.Contain("Reciol").And.Contain("Recoil"));
        }

        [Test]
        public void ParameterlessCallbackCanUseMetadataWithoutAValueReader()
        {
            var diagnostics = GetBindingDiagnostics(true,
                "[TrackChange(nameof(_config), \"Hidden\", \"HipFire\")] private void Refresh() { }");
            Assert.That(diagnostics, Is.Empty);
            Assert.That(GetDiagnostic(true, "Hidden", "float", "LCFG104"), Does.Contain("inaccessible type"));
        }
    }
}
