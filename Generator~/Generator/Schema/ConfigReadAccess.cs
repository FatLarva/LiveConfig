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
            ITypeSymbol targetType,
            out string suffix,
            out ITypeSymbol readType
        )
        {
            var expression = new StringBuilder();
            ITypeSymbol current = config;
            var hasNullableReceiver = false;
            var segments = path.Split('.');
            for (var index = 0; index < segments.Length; index++)
            {
                var leafTarget = index == segments.Length - 1 ? targetType : null;
                var member = FindReadableMember(compilation, consumer, current as INamedTypeSymbol, segments[index],
                    leafTarget);
                if (member == null)
                {
                    suffix = null;
                    readType = null;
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
            readType = current;
            return CanBindAs(compilation, valueType, current) && CanBindAs(compilation, current, targetType);
        }

        internal static bool CanBindAs(Compilation compilation, ITypeSymbol source, ITypeSymbol target)
        {
            if (SymbolEqualityComparer.Default.Equals(source, target))
            {
                return true;
            }

            if (!(target is INamedTypeSymbol named) || named.TypeKind != TypeKind.Interface)
            {
                return false;
            }

            var definition = named.OriginalDefinition;
            switch (definition.MetadataName)
            {
                case "IReadOnlyList`1":
                case "IReadOnlyCollection`1":
                case "IReadOnlyDictionary`2":
                    var frameworkType = compilation.GetTypeByMetadataName("System.Collections.Generic." + definition.MetadataName);
                    if (!SymbolEqualityComparer.Default.Equals(definition, frameworkType))
                    {
                        return false;
                    }

                    var conversion = compilation.ClassifyCommonConversion(source, target);
                    return conversion.IsImplicit && conversion.IsReference;
                default:
                    return false;
            }
        }

        private static ISymbol FindReadableMember(
            Compilation compilation,
            INamedTypeSymbol consumer,
            INamedTypeSymbol owner,
            string name,
            ITypeSymbol leafTarget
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
                    (field == null || SymbolEqualityComparer.Default.Equals(property.Type, field.Type) ||
                     (leafTarget != null && CanBindAs(compilation, field.Type, property.Type) &&
                      CanBindAs(compilation, property.Type, leafTarget))) &&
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

        internal static IFieldSymbol FindSerializedField(INamedTypeSymbol owner, string name)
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
