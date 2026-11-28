using System;
using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal interface IConfigTracker
    {
        void CollectChanges();
        void DispatchBeforeCallbacks();
        void DispatchCallbacks();
    }

    public sealed class ConfigTracker<TChange> : IConfigTracker
    {
        private readonly ScriptableObject _owner;
        private readonly Action _captureBaseline;
        private readonly Action _diff;
        private readonly List<Subscription> _beforeCallbacks = new List<Subscription>();
        private readonly List<Subscription> _callbacks = new List<Subscription>();

        private TChange _change;
        private int _subscriptionCount;
        private int _beforeLimit;
        private int _callbackLimit;
        private bool _isCollecting;
        private bool _isPublishing;
        private bool _needsCompaction;

        public ConfigTracker(ScriptableObject owner, Action captureBaseline, Action diff)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _captureBaseline = captureBaseline ?? throw new ArgumentNullException(nameof(captureBaseline));
            _diff = diff ?? throw new ArgumentNullException(nameof(diff));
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

            if (_subscriptionCount == 0)
            {
                _captureBaseline();
                ConfigUpdateLoop.Register(_owner, this);
            }

            var subscriptions = beforeCallbacks ? _beforeCallbacks : _callbacks;
            var subscription = new Subscription(this, subscriptions, callback);
            subscriptions.Add(subscription);
            _subscriptionCount++;
            return subscription;
        }

        public void Publish(TChange change)
        {
            if (!_isCollecting || _isPublishing)
            {
                throw new InvalidOperationException("LiveConfig can publish one ChangeSet during each diff.");
            }

            _change = change;
            _beforeLimit = _beforeCallbacks.Count;
            _callbackLimit = _callbacks.Count;
            _isPublishing = true;
        }

        void IConfigTracker.CollectChanges()
        {
            if (_subscriptionCount == 0 || _owner == null)
            {
                return;
            }

            _isCollecting = true;
            try
            {
                _diff();
            }
            catch (Exception exception)
            {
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
            _subscriptionCount--;
            if (_subscriptionCount == 0)
            {
                ConfigUpdateLoop.Unregister(_owner, this);
            }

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
            _change = default;
            _isPublishing = false;
            if (_needsCompaction)
            {
                _beforeCallbacks.RemoveAll(subscription => subscription.Callback == null);
                _callbacks.RemoveAll(subscription => subscription.Callback == null);
                _needsCompaction = false;
            }
        }

        private sealed class Subscription : IDisposable
        {
            private ConfigTracker<TChange> _tracker;
            private List<Subscription> _subscriptions;

            public Action<TChange> Callback { get; private set; }

            public Subscription(ConfigTracker<TChange> tracker, List<Subscription> subscriptions, Action<TChange> callback)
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
    }
}
