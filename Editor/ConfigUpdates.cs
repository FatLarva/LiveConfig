using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    public static class ConfigUpdates
    {
        private static readonly object Sync = new object();
        private static HashSet<ScriptableObject> _pending = new HashSet<ScriptableObject>(ConfigIdentity.Instance);
        private static volatile bool _hasRequests;

        public static void RequestDiff(ScriptableObject owner)
        {
            // OnValidate may run on a loading thread. Use managed reference identity and no Unity API here.
            if (ReferenceEquals(owner, null))
            {
                return;
            }

            lock (Sync)
            {
                _pending.Add(owner);
                _hasRequests = true;
            }
        }

        internal static bool TryTakeRequests(ref HashSet<ScriptableObject> processing)
        {
            if (!_hasRequests)
            {
                return false;
            }

            lock (Sync)
            {
                (processing, _pending) = (_pending, processing);
                _hasRequests = false;
                return true;
            }
        }

        internal static void DiscardRequests()
        {
            lock (Sync)
            {
                _pending.Clear();
                _hasRequests = false;
            }
        }
    }
}