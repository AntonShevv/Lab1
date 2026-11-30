using System.Collections.Generic;

namespace Server.PubSub.Subscribers
{
    public class FloristServiceSubscriber : SubscriberBase
    {
        private readonly Dictionary<int, string> _orderStates = new();
        private readonly object _sync = new();

        public FloristServiceSubscriber()
            : base("FloristService", 3000, Event.BouquetPrepared, Event.FloristAssigned)
        {
        }
        public IReadOnlyDictionary<int, string> OrderStates
        {
            get { lock (_sync) return new Dictionary<int, string>(_orderStates); }
        }

        protected override SubscriberResult Process(Event evt)
        {
            string state;
            string message;

            if (evt.EventType == Event.BouquetPrepared)
            {
                state = "Букет подготовлен флористом";
                message = $"заказ {evt.EntityId}: букет принят в сборку, новый состав — {evt.Get("Composition")}";
            }
            else
            {
                state = $"Закреплён флорист {evt.Get("FloristName")}";
                message = $"заказ {evt.EntityId}: назначен флорист {evt.Get("FloristName")}";
            }

            lock (_sync) _orderStates[evt.EntityId] = state;

            return SubscriberResult.Ok(message);
        }
    }
}
