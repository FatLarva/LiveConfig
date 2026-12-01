using System;
using System.Collections.Generic;

namespace FatLarva.LiveConfig
{
    internal sealed class ConfigSubscription<TChange> : IDisposable
    {
        private ConfigTracker<TChange> _tracker;
        private List<ConfigSubscription<TChange>> _subscriptions;

        public Action<TChange> Callback
        {
            get;
            private set;
        }

        public ConfigSubscription(
            ConfigTracker<TChange> tracker,
            List<ConfigSubscription<TChange>> subscriptions,
            Action<TChange> callback
        )
        {
            _tracker = tracker;
            _subscriptions = subscriptions;
            Callback = callback;
        }

        public void Dispose()
        {
            var tracker = _tracker;
            if (tracker == null)
            {
                return;
            }

            ConfigThread.RequireMainThread();
            var subscriptions = _subscriptions;
            _tracker = null;
            _subscriptions = null;
            Callback = null;
            tracker.Unsubscribe(this, subscriptions);
        }
    }
}