using System;
using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    public sealed class ConfigTracker<TChange> : IConfigTracker
    {
        private const long NoChangeTick = -1;

        private readonly ScriptableObject _owner;
        private readonly Action _captureBaseline;
        private readonly Action _diff;
        private readonly List<ConfigSubscription<TChange>> _beforeCallbacks = new List<ConfigSubscription<TChange>>();
        private readonly List<ConfigSubscription<TChange>> _callbacks = new List<ConfigSubscription<TChange>>();

        private TChange _change;
        private long _changeTick = NoChangeTick;
        private int _beforeLimit;
        private int _callbackLimit;
        private bool _isCollecting;
        private bool _isPublishing;
        private bool _needsCompaction;
        private bool _needsBaselineReset;

        ScriptableObject IConfigTracker.Owner => _owner;

        public TChange CurrentChanges
        {
            get
            {
                ConfigThread.RequireMainThread();
                return _changeTick == ConfigUpdateLoop.CurrentTick ? _change : default;
            }
        }

        public ConfigTracker(ScriptableObject owner, Action captureBaseline, Action diff)
        {
            ConfigThread.RequireMainThread();
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            _owner = owner;
            _captureBaseline = captureBaseline ?? throw new ArgumentNullException(nameof(captureBaseline));
            _diff = diff ?? throw new ArgumentNullException(nameof(diff));
            _captureBaseline();
            ConfigUpdateLoop.Register(this);
        }

        public void ResetBaseline()
        {
            ConfigThread.RequireMainThread();
            if (_isCollecting || _isPublishing)
            {
                // Keep the current snapshot available until both callback phases have finished.
                _needsBaselineReset = true;
                return;
            }

            if (_owner != null)
            {
                _captureBaseline();
            }

            ClearCurrentChanges();
        }

        public IDisposable Subscribe(Action<TChange> callback, bool beforeCallbacks = false)
        {
            ConfigThread.RequireMainThread();
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (_owner == null)
            {
                throw new InvalidOperationException("Cannot subscribe to a destroyed LiveConfig.");
            }

            var subscriptions = beforeCallbacks ? _beforeCallbacks : _callbacks;
            var subscription = new ConfigSubscription<TChange>(this, subscriptions, callback);
            subscriptions.Add(subscription);
            return subscription;
        }

        public void Publish(TChange change)
        {
            ConfigThread.RequireMainThread();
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

        internal void Unsubscribe(
            ConfigSubscription<TChange> subscription,
            List<ConfigSubscription<TChange>> subscriptions
        )
        {
            if (_isPublishing)
            {
                // Leave indices stable through both callback phases. Disposed callbacks are already cleared.
                _needsCompaction = true;
                return;
            }

            subscriptions.Remove(subscription);
        }

        void IConfigTracker.CollectChanges()
        {
            if (_owner == null)
            {
                return;
            }

            ClearCurrentChanges();
            _isCollecting = true;
            try
            {
                _diff();
            }
            catch (Exception exception)
            {
                ClearCurrentChanges();
                EndPublish();
                Debug.LogException(exception, _owner);
            }
            finally
            {
                _isCollecting = false;
                ApplyDeferredBaselineReset();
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
                ApplyDeferredBaselineReset();
            }
        }

        private void Dispatch(List<ConfigSubscription<TChange>> subscriptions, int limit)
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

        private void ApplyDeferredBaselineReset()
        {
            if (!_needsBaselineReset || _isPublishing)
            {
                return;
            }

            _needsBaselineReset = false;
            try
            {
                ResetBaseline();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, _owner);
            }
        }

        private void ClearCurrentChanges()
        {
            _change = default;
            _changeTick = NoChangeTick;
        }
    }
}