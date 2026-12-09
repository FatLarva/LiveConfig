using System;

namespace FatLarva.LiveConfig
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Field, Inherited = false)]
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
