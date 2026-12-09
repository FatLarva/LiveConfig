using System;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    // A generated consumer owns one slot for each config source.
    public sealed class ConfigBindingSlot<T> : IDisposable where T : ScriptableObject
    {
        private readonly Action<T, DisposableGroup> _bind;
        private T _current;
        private DisposableGroup _subscriptions;
        private bool _initialized;
        private bool _disposed;

        public ConfigBindingSlot(Action<T, DisposableGroup> bind)
        {
            _bind = bind ?? throw new ArgumentNullException(nameof(bind));
        }

        public void Refresh(T source)
        {
            // Destroyed Unity objects can still have a managed wrapper.
            if (source == null)
            {
                source = null;
            }

            if (_disposed || (_initialized && ReferenceEquals(_current, source)))
            {
                return;
            }

            _initialized = false;
            _current = null;
            _subscriptions?.Dispose();
            _subscriptions = null;
            var next = source == null ? null : new DisposableGroup();
            try
            {
                _bind(source, next);
            }
            catch
            {
                next?.Dispose();
                throw;
            }

            if (_disposed)
            {
                next?.Dispose();
                return;
            }

            _subscriptions = next;
            _current = source;
            _initialized = true;
        }

        public void Dispose()
        {
            _disposed = true;
            _current = null;
            _subscriptions?.Dispose();
            _subscriptions = null;
        }
    }
}
