using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;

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

        private static readonly List<WeakReference<IConfigTracker>>
            Trackers = new List<WeakReference<IConfigTracker>>();

        private static readonly List<IConfigTracker> Batch = new List<IConfigTracker>();
        private static HashSet<ScriptableObject> _processing = new HashSet<ScriptableObject>(ConfigIdentity.Instance);
        private static double _nextSweep;
        private static int _lastPlayFrame = -1;
        private static bool _isUpdating;
        private static bool _hasPreparedPlayMode;

        internal static long CurrentTick
        {
            get;
            private set;
        }

        private struct LiveConfigUpdate
        {
        }

        static ConfigUpdateLoop()
        {
            EditorApplication.update += UpdateEditor;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.quitting += RemovePlayerLoop;
            AssemblyReloadEvents.beforeAssemblyReload += RemovePlayerLoop;
            Undo.undoRedoPerformed += RequestAll;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // A new domain has no old trackers; their constructors will capture the fresh baseline.
                _hasPreparedPlayMode = true;
                InstallPlayerLoop();
            }
        }

        internal static void RequireMainThread()
        {
            if (Environment.CurrentManagedThreadId != MainThreadId)
            {
                throw new InvalidOperationException("LiveConfig tracking must be accessed on the Editor thread.");
            }
        }

        internal static void Register(IConfigTracker tracker)
        {
            RequireMainThread();
            Trackers.Add(new WeakReference<IConfigTracker>(tracker));
        }

        [InitializeOnEnterPlayMode]
        private static void InitializePlayMode(EnterPlayModeOptions options)
        {
            PreparePlayMode();
            InstallPlayerLoop();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            switch (state)
            {
                case PlayModeStateChange.ExitingEditMode:
                    PreparePlayMode();
                    InstallPlayerLoop();
                    break;
                case PlayModeStateChange.EnteredPlayMode:
                    InstallPlayerLoop();
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    RemovePlayerLoop();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    _hasPreparedPlayMode = false;
                    RemovePlayerLoop();
                    break;
            }
        }

        private static void PreparePlayMode()
        {
            if (_hasPreparedPlayMode)
            {
                return;
            }

            _hasPreparedPlayMode = true;
            _lastPlayFrame = -1;
            CurrentTick++;
            // Drop Edit Mode requests before capture so requests made during or after reset remain pending.
            ConfigUpdates.DiscardRequests();
            SweepDeadTrackers();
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

        private static void RequestAll()
        {
            SweepDeadTrackers();
            foreach (var reference in Trackers)
            {
                if (reference.TryGetTarget(out var tracker))
                {
                    ConfigUpdates.RequestDiff(tracker.Owner);
                }
            }
        }

        private static void UpdateEditor()
        {
            // Editor updates also run while Play Mode is paused. They must not expire the game's current snapshot.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Update();
            }
        }

        private static void UpdatePlayerLoop()
        {
            if (!EditorApplication.isPlaying || _isUpdating || _lastPlayFrame == Time.frameCount)
            {
                return;
            }

            // Do not check isPaused: Unity keeps it true during a single-frame Step.
            _lastPlayFrame = Time.frameCount;
            Update();
        }

        private static void Update()
        {
            if (_isUpdating)
            {
                return;
            }

            CurrentTick++;
            if (EditorApplication.timeSinceStartup >= _nextSweep)
            {
                SweepDeadTrackers();
                _nextSweep = EditorApplication.timeSinceStartup + SweepInterval;
            }

            if (!ConfigUpdates.TryTakeRequests(ref _processing))
            {
                return;
            }

            _isUpdating = true;
            try
            {
                foreach (var reference in Trackers)
                {
                    if (reference.TryGetTarget(out var tracker) && tracker.Owner != null &&
                        _processing.Contains(tracker.Owner))
                    {
                        Batch.Add(tracker);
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

        private static void SweepDeadTrackers()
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

        private static void InstallPlayerLoop()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var removed = RemoveLiveConfigUpdate(ref loop);
            if (InsertLiveConfigUpdate(ref loop))
            {
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }

            if (removed)
            {
                PlayerLoop.SetPlayerLoop(loop);
            }

            Debug.LogWarning("LiveConfig could not find ScriptRunBehaviourUpdate in the current PlayerLoop. " +
                             "Keep that phase in the custom loop to enable LiveConfig updates in Play Mode.");
        }

        private static bool InsertLiveConfigUpdate(ref PlayerLoopSystem loop)
        {
            var systems = loop.subSystemList;
            if (systems == null)
            {
                return false;
            }

            for (var index = 0; index < systems.Length; index++)
            {
                if (systems[index].type == typeof(UnityEngine.PlayerLoop.Update.ScriptRunBehaviourUpdate))
                {
                    var expanded = new PlayerLoopSystem[systems.Length + 1];
                    Array.Copy(systems, 0, expanded, 0, index);
                    expanded[index] = new PlayerLoopSystem
                    {
                        type = typeof(LiveConfigUpdate),
                        updateDelegate = UpdatePlayerLoop
                    };
                    Array.Copy(systems, index, expanded, index + 1, systems.Length - index);
                    loop.subSystemList = expanded;
                    return true;
                }

                var child = systems[index];
                if (InsertLiveConfigUpdate(ref child))
                {
                    systems[index] = child;
                    return true;
                }
            }

            return false;
        }

        private static void RemovePlayerLoop()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (RemoveLiveConfigUpdate(ref loop))
            {
                PlayerLoop.SetPlayerLoop(loop);
            }
        }

        private static bool RemoveLiveConfigUpdate(ref PlayerLoopSystem loop)
        {
            var systems = loop.subSystemList;
            if (systems == null)
            {
                return false;
            }

            var removed = false;
            var remaining = new List<PlayerLoopSystem>(systems.Length);
            foreach (var system in systems)
            {
                if (system.type == typeof(LiveConfigUpdate))
                {
                    removed = true;
                    continue;
                }

                var child = system;
                removed |= RemoveLiveConfigUpdate(ref child);
                remaining.Add(child);
            }

            if (removed)
            {
                loop.subSystemList = remaining.ToArray();
            }

            return removed;
        }
    }
}