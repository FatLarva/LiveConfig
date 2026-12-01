using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal sealed class ConfigIdentity : IEqualityComparer<ScriptableObject>
    {
        public static readonly ConfigIdentity Instance = new ConfigIdentity();

        public bool Equals(ScriptableObject first, ScriptableObject second)
        {
            return ReferenceEquals(first, second);
        }

        public int GetHashCode(ScriptableObject owner)
        {
            return RuntimeHelpers.GetHashCode(owner);
        }
    }
}