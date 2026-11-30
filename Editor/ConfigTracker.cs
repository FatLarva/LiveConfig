using System;
using System.Collections.Generic;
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
    }

    public sealed class ConfigTracker<TChange> : IConfigTracker
    {
        private const long NoChangeTick = -1;

        private readonly ScriptableObject _owner;
        private readonly Action _diff;
        private readonly List<Subscription> _beforeCallbacks = new List<Subscription>();
        private readonly List<Subscription> _callbacks = new List<Subscription>();

        private TChange _change;
        private long _changeTick = NoChangeTick;
        private int _beforeLimit;
        private int _callbackLimit;
        private bool _isCollecting;
        private bool _isPublishing;
        private bool _needsCompaction;

        ScriptableObject IConfigTracker.Owner => _owner;

        public TChange CurrentChanges
        {
            get
            {
                ConfigUpdateLoop.RequireMainThread();
                return _changeTick == ConfigUpdateLoop.CurrentTick ? _change : default;
            }
        }

        private sealed class Subscription : IDisposable
        {
            private ConfigTracker<TChange> _tracker;
            private List<Subscription> _subscriptions;

            public Action<TChange> Callback
            {
                get;
                private set;
            }

            public Subscription(
                ConfigTracker<TChange> tracker,
                List<Subscription> subscriptions,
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

                ConfigUpdateLoop.RequireMainThread();
                var subscriptions = _subscriptions;
                _tracker = null;
                _subscriptions = null;
                Callback = null;
                tracker.Unsubscribe(this, subscriptions);
            }
        }

        public ConfigTracker(ScriptableObject owner, Action captureBaseline, Action diff)
        {
            ConfigUpdateLoop.RequireMainThread();
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            _owner = owner;
            if (captureBaseline == null)
            {
                throw new ArgumentNullException(nameof(captureBaseline));
            }

            _diff = diff ?? throw new ArgumentNullException(nameof(diff));
            captureBaseline();
            ConfigUpdateLoop.Register(this);
        }

        public IDisposable Subscribe(Action<TChange> callback, bool beforeCallbacks = false)
        {
            ConfigUpdateLoop.RequireMainThread();
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (_owner == null)
            {
                throw new InvalidOperationException("Cannot subscribe to a destroyed LiveConfig.");
            }

            var subscriptions = beforeCallbacks ? _beforeCallbacks : _callbacks;
            var subscription = new Subscription(this, subscriptions, callback);
            subscriptions.Add(subscription);
            return subscription;
        }

        public void Publish(TChange change)
        {
            ConfigUpdateLoop.RequireMainThread();
            if (!_isCollecting || _isPublishing)
            {
                throw new InvalidOperationException("LiveConfig can publish one ChangeSet during each diff.");
            }

            _change = change;
            _changeTick = ConfigUpdateLoop.CurrentTick;
            _beforeLimit = _beforeCallbacks.Count;
            _callbackLimit = _callbacks.Count;
            _isPublishing = true;
        }

        void IConfigTracker.CollectChanges()
        {
            if (_owner == null)
            {
                return;
            }

            _change = default;
            _changeTick = NoChangeTick;
            _isCollecting = true;
            try
            {
                _diff();
            }
            catch (Exception exception)
            {
                _change = default;
                _changeTick = NoChangeTick;
                EndPublish();
                Debug.LogException(exception, _owner);
            }
            finally
            {
                _isCollecting = false;
            }
        }

        void IConfigTracker.DispatchBeforeCallbacks()
        {
            if (_isPublishing)
            {
                Dispatch(_beforeCallbacks, _beforeLimit);
            }
        }

        void IConfigTracker.DispatchCallbacks()
        {
            if (!_isPublishing)
            {
                return;
            }

            try
            {
                Dispatch(_callbacks, _callbackLimit);
            }
            finally
            {
                EndPublish();
            }
        }

        private void Dispatch(List<Subscription> subscriptions, int limit)
        {
            for (int index = 0; index < limit && _owner != null; index++)
            {
                try
                {
                    subscriptions[index].Callback?.Invoke(_change);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, _owner);
                }
            }
        }

        private void Unsubscribe(Subscription subscription, List<Subscription> subscriptions)
        {
            if (_isPublishing)
            {
                // Leave indices stable through both callback phases. Disposed callbacks are already cleared.
                _needsCompaction = true;
                return;
            }

            subscriptions.Remove(subscription);
        }

        private void EndPublish()
        {
            _isPublishing = false;
            if (_needsCompaction)
            {
                _beforeCallbacks.RemoveAll(subscription => subscription.Callback == null);
                _callbacks.RemoveAll(subscription => subscription.Callback == null);
                _needsCompaction = false;
            }
        }
    }
}