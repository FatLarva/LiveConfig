using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal interface IConfigTracker
    {
        ScriptableObject Owner
        {
            get;
        }

        void CollectChanges();
        void DispatchBeforeCallbacks();
        void DispatchCallbacks();
        void ResetBaseline();
    }
}