using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Server.PubSub
{
    public class BrokerPublishResult
    {
        public string Broker { get; set; } = "";
        public string EventId { get; set; } = "";
        public int Recipients { get; set; }
        public int Delivered { get; set; }
        public int Failed { get; set; }
        public int Queued { get; set; }
        public string Message { get; set; } = "";

        public bool Success => Failed == 0 && (Delivered > 0 || Queued > 0);
    }

    public class QueuedDelivery
    {
        public Event Event { get; set; } = new();
        public IEventSubscriber Subscriber { get; set; }
        public string Reason { get; set; } = "";

        public QueuedDelivery(Event evt, IEventSubscriber subscriber, string reason)
        {
            Event = evt;
            Subscriber = subscriber;
            Reason = reason;
        }
    }

    public class EventBroker
    {
        public const int MaxAttempts = 3;

        private readonly Dictionary<string, List<IEventSubscriber>> _subscriptions =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly List<QueuedDelivery> _queue = new();
        private readonly object _sync = new();

        public EventBroker(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public bool IsAvailable { get; set; } = true;

        public int RetryDelayMs { get; set; } = 300;

        public int PublishedCount { get; private set; }
        public int DeliveredCount { get; private set; }
        public int FailedDeliveryCount { get; private set; }
        public int QueueFlushedCount { get; private set; }

        public int QueueSize
        {
            get { lock (_sync) return _queue.Count; }
        }

        public void Subscribe(IEventSubscriber subscriber)
        {
            foreach (var eventType in subscriber.SubscribedEvents)
            {
                lock (_sync)
                {
                    if (!_subscriptions.TryGetValue(eventType, out var list))
                    {
                        list = new List<IEventSubscriber>();
                        _subscriptions[eventType] = list;
                    }

                    if (!list.Contains(subscriber))
                        list.Add(subscriber);
                }
            }
        }

        public IReadOnlyList<IEventSubscriber> GetSubscribers(string eventType)
        {
            lock (_sync)
            {
                if (eventType != null && _subscriptions.TryGetValue(eventType, out var list))
                    return list.ToArray();

                return Array.Empty<IEventSubscriber>();
            }
        }

        public IReadOnlyList<IEventSubscriber> GetAllSubscribers()
        {
            lock (_sync)
            {
                return _subscriptions.Values.SelectMany(list => list).Distinct().ToArray();
            }
        }

        public async Task<BrokerPublishResult> PublishAsync(Event evt)
        {
            if (!IsAvailable)
                throw new BrokerUnavailableException(Name);

            if (evt == null || !evt.IsValid)
                throw new InvalidEventException("Некорректное событие: отсутствует тип события");

            PublishedCount++;

            var result = new BrokerPublishResult { Broker = Name, EventId = evt.EventId };
            var subscribers = GetSubscribers(evt.EventType);

            result.Recipients = subscribers.Count;

            if (subscribers.Count == 0)
            {
                result.Message = $"нет подписчиков на событие {evt.EventType}";
                EventJournal.Write($"{Name} → NO SUBSCRIBERS ({evt.EventType})");
                return result;
            }

            foreach (var subscriber in subscribers)
            {
                bool delivered = await DeliverAsync(evt, subscriber);
                if (delivered)
                    result.Delivered++;
                else
                    result.Failed++;
            }

            result.Queued = QueueSize;
            result.Message = $"доставлено {result.Delivered}, ошибок {result.Failed}";
            return result;
        }

        private async Task<bool> DeliverAsync(Event evt, IEventSubscriber subscriber)
        {
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                try
                {
                    EventJournal.Write(attempt == 1
                        ? $"{Name} → {subscriber.Name}"
                        : $"{Name} → {subscriber.Name} (retry {attempt})");

                    var result = await subscriber.HandleAsync(evt);

                    if (result.Success)
                    {
                        DeliveredCount++;
                        EventJournal.Write($"{subscriber.Name} → SUCCESS");
                        return true;
                    }

                    EventJournal.Write($"{subscriber.Name} → FAIL: {result.Message}");
                }
                catch (SubscriberUnavailableException)
                {
                    EventJournal.Write($"{subscriber.Name} → UNAVAILABLE");
                    Enqueue(evt, subscriber, "Subscriber недоступен");
                    return false;
                }
                catch (Exception ex)
                {
                    EventJournal.Write($"{subscriber.Name} → FAIL: {ex.Message}");
                }

                if (attempt < MaxAttempts)
                    await Task.Delay(RetryDelayMs);
            }

            FailedDeliveryCount++;
            Enqueue(evt, subscriber, "исчерпаны попытки доставки");
            return false;
        }

        private void Enqueue(Event evt, IEventSubscriber subscriber, string reason)
        {
            lock (_sync)
            {
                _queue.Add(new QueuedDelivery(evt, subscriber, reason));
                EventJournal.Write($"{Name} → QUEUE ({evt.EventType} → {subscriber.Name}, в очереди {_queue.Count})");
            }
        }

        public async Task<int> FlushQueueAsync()
        {
            if (!IsAvailable)
                return 0;

            List<QueuedDelivery> pending;
            lock (_sync)
            {
                if (_queue.Count == 0)
                    return 0;

                pending = _queue.ToList();
                _queue.Clear();
            }

            int delivered = 0;

            foreach (var item in pending)
            {
                if (!item.Subscriber.IsAvailable)
                {
                    lock (_sync) _queue.Add(item);
                    continue;
                }

                try
                {
                    EventJournal.Write($"{Name} → {item.Subscriber.Name} (из очереди)");
                    var result = await item.Subscriber.HandleAsync(item.Event);

                    if (result.Success)
                    {
                        delivered++;
                        DeliveredCount++;
                        QueueFlushedCount++;
                        EventJournal.Write($"{item.Subscriber.Name} → SUCCESS");
                    }
                    else
                    {
                        lock (_sync) _queue.Add(item);
                    }
                }
                catch (SubscriberUnavailableException)
                {
                    EventJournal.Write($"{item.Subscriber.Name} → UNAVAILABLE");
                    lock (_sync) _queue.Add(item);
                }
                catch (Exception ex)
                {
                    EventJournal.Write($"{item.Subscriber.Name} → FAIL: {ex.Message}");
                    lock (_sync) _queue.Add(item);
                }
            }

            return delivered;
        }

        public IReadOnlyList<object> GetQueueSnapshot()
        {
            lock (_sync)
            {
                return _queue
                    .Select(item => (object)new
                    {
                        EventId = item.Event.EventId,
                        item.Event.EventType,
                        item.Event.EntityId,
                        Subscriber = item.Subscriber.Name,
                        Reason = item.Reason
                    })
                    .ToArray();
            }
        }
    }
}
