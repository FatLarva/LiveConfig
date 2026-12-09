using UnityEditor;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    [InitializeOnLoad]
    internal static class ConfigUpdateLoop
    {
        private const double SweepInterval = 1;

        private static double _nextSweep;
        private static int _lastPlayFrame = -1;
        private static bool _hasPreparedPlayMode;

        internal static long CurrentTick
        {
            get;
            private set;
        }

        static ConfigUpdateLoop()
        {
            EditorApplication.update += UpdateEditor;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.quitting += Shutdown;
            AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
            ConfigObjectChangeListener.Initialize();
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // A new domain has no old trackers; their constructors capture the fresh baseline.
                _hasPreparedPlayMode = true;
                ConfigPlayerLoop.Install(UpdatePlayerLoop);
            }
        }

        internal static void Register(IConfigTracker tracker)
        {
            ConfigThread.RequireMainThread();
            ConfigTrackerRegistry.Register(tracker);
        }

        [InitializeOnEnterPlayMode]
        private static void InitializePlayMode(EnterPlayModeOptions options)
        {
            PreparePlayMode();
            ConfigPlayerLoop.Install(UpdatePlayerLoop);
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            switch (state)
            {
                case PlayModeStateChange.ExitingEditMode:
                    PreparePlayMode();
                    ConfigPlayerLoop.Install(UpdatePlayerLoop);
                    break;
                case PlayModeStateChange.EnteredPlayMode:
                    ConfigPlayerLoop.Install(UpdatePlayerLoop);
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    ConfigPlayerLoop.Remove();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    _hasPreparedPlayMode = false;
                    ConfigPlayerLoop.Remove();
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
            // Clear Edit requests before capture so requests during or after reset remain pending.
            ConfigUpdates.DiscardRequests();
            ConfigTrackerRegistry.ResetBaselines();
        }

        private static void UpdateEditor()
        {
            // Editor callbacks keep running while paused; only a game frame may expire its snapshot.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Update();
            }
        }

        private static void UpdatePlayerLoop()
        {
            if (!EditorApplication.isPlaying || ConfigChangeDispatcher.IsDispatching ||
                _lastPlayFrame == Time.frameCount)
            {
                return;
            }

            // Do not check isPaused: Unity keeps it true during a single-frame Step.
            _lastPlayFrame = Time.frameCount;
            Update();
        }

        private static void Update()
        {
            if (ConfigChangeDispatcher.IsDispatching)
            {
                return;
            }

            CurrentTick++;
            if (EditorApplication.timeSinceStartup >= _nextSweep)
            {
                ConfigTrackerRegistry.Sweep();
                ConfigBindingWatcher.Sweep();
                _nextSweep = EditorApplication.timeSinceStartup + SweepInterval;
            }

            // A change to the consumer's Inspector can switch assets in the same batch as a config edit.
            ConfigBindingWatcher.RefreshPending();
            ConfigChangeDispatcher.DispatchPending();
        }

        private static void Shutdown()
        {
            EditorApplication.update -= UpdateEditor;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.quitting -= Shutdown;
            AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
            ConfigObjectChangeListener.Shutdown();
            ConfigPlayerLoop.Remove();
        }
    }
}
