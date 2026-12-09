using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FatLarva.LiveConfig
{
    public sealed class ConfigBindingWatcher : IDisposable
    {
        private static readonly Dictionary<EntityId, List<WeakReference<ConfigBindingWatcher>>> Watchers =
            new Dictionary<EntityId, List<WeakReference<ConfigBindingWatcher>>>();

        private static readonly List<EntityId> EmptyBuckets = new List<EntityId>();
        private static readonly List<Transform> PrefabTransforms = new List<Transform>();

        private static HashSet<WeakReference<ConfigBindingWatcher>> _pending =
            new HashSet<WeakReference<ConfigBindingWatcher>>();

        private static HashSet<WeakReference<ConfigBindingWatcher>> _processing =
            new HashSet<WeakReference<ConfigBindingWatcher>>();

        private readonly EntityId _ownerId;
        private readonly EntityId? _gameObjectId;
        private readonly WeakReference<ConfigBindingWatcher> _registration;
        private Object _owner;
        private Action _refresh;

        private ConfigBindingWatcher(Object owner, Action refresh)
        {
            _owner = owner;
            _refresh = refresh;
            _registration = new WeakReference<ConfigBindingWatcher>(this);
            _ownerId = owner.GetEntityId();
            Add(_ownerId);
            if (owner is Component component)
            {
                _gameObjectId = component.gameObject.GetEntityId();
                Add(_gameObjectId.Value);
            }
        }

        public static IDisposable Watch(Object owner, Action refresh)
        {
            ConfigThread.RequireMainThread();
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            return new ConfigBindingWatcher(owner, refresh ?? throw new ArgumentNullException(nameof(refresh)));
        }

        public void Dispose()
        {
            ConfigThread.RequireMainThread();
            if (_refresh == null)
            {
                return;
            }

            _refresh = null;
            _owner = null;
            _pending.Remove(_registration);
            Remove(_ownerId);
            if (_gameObjectId.HasValue)
            {
                Remove(_gameObjectId.Value);
            }
        }

        internal static void Queue(EntityId id)
        {
            if (Watchers.TryGetValue(id, out var registrations))
            {
                _pending.UnionWith(registrations);
            }
        }

        internal static void QueuePrefabInstance(EntityId id)
        {
            if (Watchers.Count == 0 || !(EditorUtility.EntityIdToObject(id) is GameObject root))
            {
                return;
            }

            // Unity reports an instance root even when the modified binding lives on a nested component.
            root.GetComponentsInChildren(true, PrefabTransforms);
            foreach (var child in PrefabTransforms)
            {
                Queue(child.gameObject.GetEntityId());
            }

            PrefabTransforms.Clear();
        }

        internal static void RefreshPending()
        {
            if (_pending.Count == 0 || _processing.Count != 0)
            {
                return;
            }

            (_processing, _pending) = (_pending, _processing);
            try
            {
                foreach (var registration in _processing)
                {
                    if (registration.TryGetTarget(out var watcher) && watcher._owner != null)
                    {
                        try
                        {
                            watcher._refresh();
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception, watcher._owner);
                        }
                    }
                }
            }
            finally
            {
                _processing.Clear();
            }
        }

        internal static void Sweep()
        {
            foreach (var bucket in Watchers)
            {
                bucket.Value.RemoveAll(item => !item.TryGetTarget(out var watcher) || watcher._owner == null);
                if (bucket.Value.Count == 0)
                {
                    EmptyBuckets.Add(bucket.Key);
                }
            }

            foreach (var id in EmptyBuckets)
            {
                Watchers.Remove(id);
            }

            EmptyBuckets.Clear();
        }

        private void Add(EntityId id)
        {
            if (!Watchers.TryGetValue(id, out var registrations))
            {
                registrations = new List<WeakReference<ConfigBindingWatcher>>();
                Watchers.Add(id, registrations);
            }

            registrations.Add(_registration);
        }

        private void Remove(EntityId id)
        {
            if (Watchers.TryGetValue(id, out var registrations))
            {
                registrations.Remove(_registration);
                if (registrations.Count == 0)
                {
                    Watchers.Remove(id);
                }
            }
        }
    }
}
