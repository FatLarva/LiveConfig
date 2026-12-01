using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal static class ConfigChangeDispatcher
    {
        private static readonly List<IConfigTracker> Batch = new List<IConfigTracker>();
        private static HashSet<ScriptableObject> _processing = new HashSet<ScriptableObject>(ConfigIdentity.Instance);

        internal static bool IsDispatching
        {
            get;
            private set;
        }

        internal static void DispatchPending()
        {
            if (IsDispatching || !ConfigUpdates.TryTakeRequests(ref _processing))
            {
                return;
            }

            IsDispatching = true;
            try
            {
                ConfigTrackerRegistry.CollectDirtyTrackers(_processing, Batch);
                foreach (var tracker in Batch)
                {
                    tracker.CollectChanges();
                }

                // Every consumer's cached fields must be current before any change callback runs.
                foreach (var tracker in Batch)
                {
                    tracker.DispatchBeforeCallbacks();
                }

                foreach (var tracker in Batch)
                {
                    tracker.DispatchCallbacks();
                }
            }
            finally
            {
                Batch.Clear();
                _processing.Clear();
                IsDispatching = false;
            }
        }
    }
}