using System;
using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal static class ConfigTrackerRegistry
    {
        private static readonly List<WeakReference<IConfigTracker>>
            Trackers = new List<WeakReference<IConfigTracker>>();

        internal static void Register(IConfigTracker tracker)
        {
            Trackers.Add(new WeakReference<IConfigTracker>(tracker));
        }

        internal static void CollectDirtyTrackers(HashSet<ScriptableObject> owners, List<IConfigTracker> batch)
        {
            foreach (var reference in Trackers)
            {
                if (reference.TryGetTarget(out var tracker) && tracker.Owner != null && owners.Contains(tracker.Owner))
                {
                    batch.Add(tracker);
                }
            }
        }

        internal static void ResetBaselines()
        {
            Sweep();
            var trackers = new List<IConfigTracker>(Trackers.Count);
            foreach (var reference in Trackers)
            {
                if (reference.TryGetTarget(out var tracker))
                {
                    trackers.Add(tracker);
                }
            }

            foreach (var tracker in trackers)
            {
                try
                {
                    tracker.ResetBaseline();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, tracker.Owner);
                }
            }
        }

        internal static void Sweep()
        {
            var writeIndex = 0;
            for (var index = 0; index < Trackers.Count; index++)
            {
                var reference = Trackers[index];
                if (reference.TryGetTarget(out var tracker) && tracker.Owner != null)
                {
                    Trackers[writeIndex++] = reference;
                }
            }

            if (writeIndex < Trackers.Count)
            {
                Trackers.RemoveRange(writeIndex, Trackers.Count - writeIndex);
            }
        }
    }
}