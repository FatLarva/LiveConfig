using System;
using UnityEditorInternal;

namespace FatLarva.LiveConfig
{
    internal static class ConfigThread
    {
        internal static void RequireMainThread()
        {
            if (!InternalEditorUtility.CurrentThreadIsMainThread())
            {
                throw new InvalidOperationException("LiveConfig tracking must be accessed on the Editor thread.");
            }
        }
    }
}