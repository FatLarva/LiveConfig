using System;
using System.Diagnostics;

namespace FatLarva.LiveConfig
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    [Conditional("UNITY_EDITOR")]
    public sealed class LiveConfigAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    [Conditional("UNITY_EDITOR")]
    public sealed class TrackChildrenAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Method, Inherited = false)]
    [Conditional("UNITY_EDITOR")]
    public sealed class TrackChangeAttribute : Attribute
    {
        public string ConfigMember
        {
            get;
        }

        public string Path
        {
            get;
        }

        public string[] AdditionalPaths
        {
            get;
        } = Array.Empty<string>();

        public TrackChangeAttribute(string configMember, string path)
        {
            ConfigMember = configMember;
            Path = path;
        }

        public TrackChangeAttribute(string configMember, string path, params string[] additionalPaths)
            : this(configMember, path)
        {
            AdditionalPaths = additionalPaths;
        }
    }
}
