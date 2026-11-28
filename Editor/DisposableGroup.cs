using System;
using System.Collections.Generic;

namespace FatLarva.LiveConfig
{
    public sealed class DisposableGroup : IDisposable
    {
        private List<IDisposable> _subscriptions = new List<IDisposable>();

        public void Add(IDisposable subscription)
        {
            if (subscription == null)
            {
                throw new ArgumentNullException(nameof(subscription));
            }

            if (_subscriptions == null)
            {
                subscription.Dispose();
                return;
            }

            ConfigUpdateLoop.RequireMainThread();
            _subscriptions.Add(subscription);
        }

        public void Dispose()
        {
            var subscriptions = _subscriptions;
            if (subscriptions == null)
            {
                return;
            }

            ConfigUpdateLoop.RequireMainThread();
            _subscriptions = null;
            List<Exception> failures = null;
            for (int index = subscriptions.Count - 1; index >= 0; index--)
            {
                try
                {
                    subscriptions[index].Dispose();
                }
                catch (Exception exception)
                {
                    (failures ??= new List<Exception>()).Add(exception);
                }
            }

            if (failures != null)
            {
                throw new AggregateException(failures);
            }
        }
    }
}
