using System;
using System.Linq.Expressions;
using System.Reflection;

namespace FatLarva.LiveConfig
{
    public static class SerializedFieldReader
    {
        public static Func<TDeclaring, TValue> Create<TDeclaring, TValue>(string fieldName)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var field = typeof(TDeclaring).GetField(fieldName, flags);
            if (field == null || field.FieldType != typeof(TValue))
            {
                throw new MissingFieldException(typeof(TDeclaring).FullName, fieldName);
            }

            var instance = Expression.Parameter(typeof(TDeclaring), "instance");
            return Expression.Lambda<Func<TDeclaring, TValue>>(Expression.Field(instance, field), instance).Compile();
        }
    }
}
