using System.Text;

namespace FatLarva.LiveConfig.Generator
{
    internal static partial class BindingEmitter
    {
        private static string WriteBindingMethod(BindingSource[] bindings, bool watchOwner)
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
            for (var i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                var type = EmitterHelpers.TypeName(binding.ConfigType);
                source.AppendLine(
                    $"    var slot{i} = new global::FatLarva.LiveConfig.ConfigBindingSlot<{type}>(Bind{i});");
            }

            source.AppendLine("    var lifetime = new global::FatLarva.LiveConfig.DisposableGroup();");
            source.AppendLine("    try");
            source.AppendLine("    {");
            for (var i = 0; i < bindings.Length; i++)
            {
                source.AppendLine($"        lifetime.Add(slot{i});");
            }

            source.AppendLine("        RefreshSources();");
            if (watchOwner)
            {
                source.AppendLine(
                    "        lifetime.Add(global::FatLarva.LiveConfig.ConfigBindingWatcher.Watch(this, RefreshSources));");
            }

            source.AppendLine("        return lifetime;");
            source.AppendLine("    }");
            source.AppendLine("    catch");
            source.AppendLine("    {");
            source.AppendLine("        lifetime.Dispose();");
            source.AppendLine("        throw;");
            source.AppendLine("    }");
            source.AppendLine();
            source.AppendLine("    void RefreshSources()");
            source.AppendLine("    {");
            for (var i = 0; i < bindings.Length; i++)
            {
                source.AppendLine($"        slot{i}.Refresh(this.{EmitterHelpers.Id(bindings[i].MemberName)});");
            }

            source.AppendLine("    }");
            for (var i = 0; i < bindings.Length; i++)
            {
                WriteBindSlot(source, bindings[i], i);
            }

            source.AppendLine("}");
            return source.ToString();
        }

        private static void WriteBindSlot(StringBuilder source, BindingSource binding, int index)
        {
            var type = EmitterHelpers.TypeName(binding.ConfigType);
            source.AppendLine();
            source.AppendLine(
                $"    void Bind{index}({type} {binding.LocalName}, global::FatLarva.LiveConfig.DisposableGroup subscriptions)");
            source.AppendLine("    {");
            source.AppendLine($"        if ({binding.LocalName} == null)");
            source.AppendLine("        {");
            foreach (var field in binding.Fields)
            {
                source.AppendLine($"            this.{EmitterHelpers.Id(field.MemberName)} = default;");
            }

            source.AppendLine("            return;");
            source.AppendLine("        }");
            foreach (var field in binding.Fields)
            {
                source.AppendLine($"        {AssignField(binding, field)}");
            }

            foreach (var method in binding.MethodValues())
            {
                source.AppendLine(
                    $"        {EmitterHelpers.TypeName(binding.Reads[method.Bit].Type)} {MethodValue(binding, method)} = default;");
            }

            WriteSubscriptions(source, binding);
            source.AppendLine("    }");
        }
    }
}
