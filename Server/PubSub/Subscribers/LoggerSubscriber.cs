using System;
using System.Collections.Generic;

namespace Server.PubSub.Subscribers
{
    public class LoggerSubscriber : SubscriberBase
    {
        private const int KeepEntries = 20;

        private readonly List<string> _journalEntries = new();
        private readonly object _sync = new();

        public LoggerSubscriber()
            : base("Logger", 1000, Event.OrderCreated, Event.BouquetPrepared, Event.FloristAssigned, Event.DeliveryArranged)
        {
        }

        public IReadOnlyList<string> JournalEntries
        {
            get { lock (_sync) return _journalEntries.ToArray(); }
        }

        protected override SubscriberResult Process(Event evt)
        {
            string entry = $"[{evt.Timestamp:HH:mm:ss.fff}] client={evt.ClientId} {evt.EventType} entity={evt.EntityId}";

            lock (_sync)
            {
                _journalEntries.Add(entry);
                if (_journalEntries.Count > KeepEntries)
                    _journalEntries.RemoveAt(0);
            }

            return SubscriberResult.Ok($"событие {evt.EventType} записано в журнал (заказ {evt.EntityId})");
        }
    }
}
