using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace FatLarva.LiveConfig.Generator
{
    internal static class ConfigReadAccess
    {
        internal static bool TryGetPath(
            Compilation compilation,
            INamedTypeSymbol consumer,
            INamedTypeSymbol config,
            string path,
            ITypeSymbol valueType,
            out string suffix
        )
        {
            var expression = new StringBuilder();
            ITypeSymbol current = config;
            var hasNullableReceiver = false;
            foreach (var segment in path.Split('.'))
            {
                var member = FindReadableMember(compilation, consumer, current as INamedTypeSymbol, segment);
                if (member == null)
                {
                    suffix = null;
                    return false;
                }

                if (expression.Length != 0 && current.IsReferenceType)
                {
                    expression.Append('?');
                    hasNullableReceiver = true;
                }

                expression.Append('.').Append(EmitterHelpers.Id(member.Name));
                current = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
            }

            if (hasNullableReceiver && current.IsValueType)
            {
                expression.Append(" ?? default");
            }

            suffix = expression.ToString();
            return SymbolEqualityComparer.Default.Equals(current, valueType);
        }

        private static ISymbol FindReadableMember(
            Compilation compilation,
            INamedTypeSymbol consumer,
            INamedTypeSymbol owner,
            string name
        )
        {
            if (owner == null)
            {
                return null;
            }

            var field = FindSerializedField(owner, name);
            var autoProperty = field == null ? null : ConfigSchema.AutoProperty(field);
            if (field != null && (IsHidden(owner, field) ||
                                  (autoProperty != null && IsHidden(owner, autoProperty))))
            {
                return null;
            }

            var propertyName = autoProperty?.Name ?? name;
            for (var type = field?.ContainingType ?? owner; type != null; type = type.BaseType)
            {
                var property = type.GetMembers(propertyName).OfType<IPropertySymbol>().FirstOrDefault();
                if (property != null && !property.IsStatic && !property.IsIndexer && property.GetMethod != null &&
                    (field == null || SymbolEqualityComparer.Default.Equals(property.Type, field.Type)) &&
                    !IsHidden(owner, property) &&
                    compilation.IsSymbolAccessibleWithin(property.GetMethod, consumer, owner))
                {
                    return property;
                }
            }

            if (field != null && field.CanBeReferencedByName &&
                compilation.IsSymbolAccessibleWithin(field, consumer, owner))
            {
                return field;
            }

            return null;
        }

        private static IFieldSymbol FindSerializedField(INamedTypeSymbol owner, string name)
        {
            for (var type = owner; type != null; type = type.BaseType)
            {
                foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
                {
                    if (ConfigSchema.LogicalName(field) == name && ConfigSchema.IsSerializedField(field))
                    {
                        return field;
                    }
                }
            }

            return null;
        }

        private static bool IsHidden(INamedTypeSymbol owner, ISymbol member)
        {
            for (var type = owner;
                 !SymbolEqualityComparer.Default.Equals(type, member.ContainingType);
                 type = type.BaseType)
            {
                if (type.GetMembers(member.Name).Length != 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
