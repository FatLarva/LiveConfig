using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor;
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
    }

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

    [InitializeOnLoad]
    internal static class ConfigUpdateLoop
    {
        private const double SweepInterval = 1;

        private static readonly int MainThreadId = Environment.CurrentManagedThreadId;
        private static readonly Dictionary<ScriptableObject, List<IConfigTracker>> Trackers =
            new Dictionary<ScriptableObject, List<IConfigTracker>>(ConfigIdentity.Instance);

        private static readonly List<IConfigTracker> Batch = new List<IConfigTracker>();
        private static readonly List<ScriptableObject> DestroyedOwners = new List<ScriptableObject>();
        private static HashSet<ScriptableObject> _processing = new HashSet<ScriptableObject>(ConfigIdentity.Instance);
        private static double _nextSweep;
        private static bool _isUpdating;

        static ConfigUpdateLoop()
        {
            EditorApplication.update += Update;
            Undo.undoRedoPerformed += RequestAll;
        }

        internal static void RequireMainThread()
        {
            if (Environment.CurrentManagedThreadId != MainThreadId)
            {
                throw new InvalidOperationException("LiveConfig subscriptions must be managed on the Editor thread.");
            }
        }

        internal static void Register(ScriptableObject owner, IConfigTracker tracker)
        {
            if (!Trackers.TryGetValue(owner, out var trackers))
            {
                trackers = new List<IConfigTracker>(1);
                Trackers.Add(owner, trackers);
            }

            trackers.Add(tracker);
        }

        internal static void Unregister(ScriptableObject owner, IConfigTracker tracker)
        {
            if (Trackers.TryGetValue(owner, out var trackers) && trackers.Remove(tracker) && trackers.Count == 0)
            {
                Trackers.Remove(owner);
            }
        }

        private static void RequestAll()
        {
            foreach (var owner in Trackers.Keys)
            {
                ConfigUpdates.RequestDiff(owner);
            }
        }

        private static void Update()
        {
            if (_isUpdating)
            {
                return;
            }

            SweepDestroyedOwners();
            if (!ConfigUpdates.TryTakeRequests(ref _processing))
            {
                return;
            }

            _isUpdating = true;
            try
            {
                foreach (var owner in _processing)
                {
                    if (owner != null && Trackers.TryGetValue(owner, out var trackers))
                    {
                        Batch.AddRange(trackers);
                    }
                }

                foreach (var tracker in Batch)
                {
                    tracker.CollectChanges();
                }

                // Consumer fields across the whole update must be current when methods are called.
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
                _isUpdating = false;
            }
        }

        private static void SweepDestroyedOwners()
        {
            if (Trackers.Count == 0 || EditorApplication.timeSinceStartup < _nextSweep)
            {
                return;
            }

            _nextSweep = EditorApplication.timeSinceStartup + SweepInterval;
            foreach (var owner in Trackers.Keys)
            {
                if (owner == null)
                {
                    DestroyedOwners.Add(owner);
                }
            }

            foreach (var owner in DestroyedOwners)
            {
                Trackers.Remove(owner);
            }

            DestroyedOwners.Clear();
        }
    }
}
