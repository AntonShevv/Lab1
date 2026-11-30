using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Server.PubSub
{
    public class ClusterPublishResult
    {
        public string EventId { get; set; } = "";
        public int Recipients { get; set; }
        public int Delivered { get; set; }
        public int Failed { get; set; }
        public int Queued { get; set; }
        public string Message { get; set; } = "";

        public bool Success => Failed == 0 && Delivered > 0;
    }

    public class PendingBrokerEvent
    {
        public EventBroker Broker { get; set; }
        public Event Event { get; set; }

        public PendingBrokerEvent(EventBroker broker, Event evt)
        {
            Broker = broker;
            Event = evt;
        }
    }

    public class BrokerCluster
    {
        private readonly List<EventBroker> _brokers = new();
        private readonly List<PendingBrokerEvent> _pending = new();
        private readonly object _sync = new();
        private int _nextBroker;

        public string Name { get; } = "Cluster";

        public IReadOnlyList<EventBroker> Brokers => _brokers;

        public int PendingCount
        {
            get { lock (_sync) return _pending.Count; }
        }

        public EventBroker AddBroker(string name)
        {
            var broker = new EventBroker(name);
            _brokers.Add(broker);
            return broker;
        }
        public EventBroker RegisterSubscriber(IEventSubscriber subscriber)
        {
            if (_brokers.Count == 0)
                throw new InvalidOperationException("В кластере нет ни одного Broker");

            var broker = _brokers[_nextBroker % _brokers.Count];
            _nextBroker++;

            broker.Subscribe(subscriber);
            return broker;
        }

        public EventBroker? FindBroker(string name)
        {
            return _brokers.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public IEventSubscriber? FindSubscriber(string name)
        {
            return _brokers
                .SelectMany(b => b.GetAllSubscribers())
                .FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public IReadOnlyList<IEventSubscriber> GetAllSubscribers()
        {
            return _brokers.SelectMany(b => b.GetAllSubscribers()).Distinct().ToArray();
        }

        public async Task<ClusterPublishResult> PublishAsync(Event evt)
        {
            var result = new ClusterPublishResult();

            if (evt == null || !evt.IsValid)
            {
                EventJournal.Write($"{Name} → INVALID EVENT");
                result.Message = "Некорректное событие: отсутствует тип события";
                result.Failed = 1;
                return result;
            }

            result.EventId = evt.EventId;

            if (_brokers.Count == 0)
            {
                result.Failed = 1;
                result.Message = "В кластере нет ни одного Broker";
                return result;
            }

            EventJournal.Write($"Event received ({evt.EventType})");

            foreach (var broker in _brokers)
            {
                if (!broker.IsAvailable)
                {
                    lock (_sync) _pending.Add(new PendingBrokerEvent(broker, evt));
                    result.Queued++;
                    EventJournal.Write($"{broker.Name} → UNAVAILABLE (в очередь кластера)");
                    continue;
                }

                try
                {
                    var brokerResult = await broker.PublishAsync(evt);
                    result.Recipients += brokerResult.Recipients;
                    result.Delivered += brokerResult.Delivered;
                    result.Failed += brokerResult.Failed;
                }
                catch (BrokerUnavailableException)
                {
                    lock (_sync) _pending.Add(new PendingBrokerEvent(broker, evt));
                    result.Queued++;
                    EventJournal.Write($"{broker.Name} → UNAVAILABLE (в очередь кластера)");
                }
                catch (InvalidEventException)
                {
                    result.Failed++;
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    EventJournal.Write($"{broker.Name} → ERROR: {ex.Message}");
                }
            }

            if (result.Recipients == 0 && result.Queued == 0)
            {
                result.Failed = 1;
                result.Message = $"нет подписчиков на событие {evt.EventType}";
                return result;
            }

            result.Message = $"получателей {result.Recipients}, доставлено {result.Delivered}, " +
                             $"ошибок {result.Failed}, в очереди кластера {PendingCount}";

            if (result.Delivered == 0 && result.Failed == 0)
            {
                result.Message = $"все Broker недоступны, событие сохранено в очередь (ожидает: {PendingCount})";
            }

            return result;
        }

        public async Task<int> FlushQueuesAsync()
        {
            int delivered = 0;

            List<PendingBrokerEvent> pending;
            lock (_sync)
            {
                pending = _pending.ToList();
                _pending.Clear();
            }

            foreach (var item in pending)
            {
                if (!item.Broker.IsAvailable)
                {
                    lock (_sync) _pending.Add(item);
                    continue;
                }

                try
                {
                    EventJournal.Write($"{item.Broker.Name} → RETRY ({item.Event.EventType})");
                    var brokerResult = await item.Broker.PublishAsync(item.Event);
                    delivered += brokerResult.Delivered;
                }
                catch (Exception ex)
                {
                    EventJournal.Write($"{item.Broker.Name} → RETRY FAIL: {ex.Message}");
                    lock (_sync) _pending.Add(item);
                }
            }

            foreach (var broker in _brokers)
            {
                try
                {
                    delivered += await broker.FlushQueueAsync();
                }
                catch (Exception ex)
                {
                    EventJournal.Write($"{broker.Name} → FLUSH ERROR: {ex.Message}");
                }
            }

            return delivered;
        }

        public IReadOnlyList<object> GetPendingSnapshot()
        {
            lock (_sync)
            {
                return _pending
                    .Select(item => (object)new
                    {
                        Broker = item.Broker.Name,
                        item.Event.EventId,
                        item.Event.EventType,
                        item.Event.EntityId
                    })
                    .ToArray();
            }
        }
    }
}
