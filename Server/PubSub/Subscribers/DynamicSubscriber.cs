using System.Collections.Generic;
using System.Linq;

namespace Server.PubSub.Subscribers
{
    public class DynamicSubscriber : SubscriberBase
    {
        private const int KeepReceived = 10;

        private readonly List<string> _received = new();
        private readonly object _sync = new();

        public DynamicSubscriber(string name, int processingDelayMs, params string[] eventTypes)
            : base(name, processingDelayMs, eventTypes)
        {
        }
        public IReadOnlyList<string> ReceivedEvents
        {
            get { lock (_sync) return _received.ToArray(); }
        }

        protected override SubscriberResult Process(Event evt)
        {
            string entry = $"{evt.EventType} (заказ {evt.EntityId})";

            lock (_sync)
            {
                _received.Add(entry);
                if (_received.Count > KeepReceived)
                    _received.RemoveAt(0);
            }

            return SubscriberResult.Ok(entry);
        }
    }
}
