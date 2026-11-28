using System;

namespace FatLarva.LiveConfig
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class LiveConfigAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    public sealed class TrackChildrenAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Method, Inherited = false)]
    public sealed class TrackChangeAttribute : Attribute
    {
        public string ConfigMember { get; }
        public string Path { get; }

        public TrackChangeAttribute(string configMember, string path)
        {
            ConfigMember = configMember;
            Path = path;
        }
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class LiveConfigPathAttribute : Attribute
    {
        public string Path { get; }
        public int Bit { get; }

        public LiveConfigPathAttribute(string path, int bit)
        {
            Path = path;
            Bit = bit;
        }
    }
}
