using System;
using System.Collections.Generic;

namespace Server.PubSub.Subscribers
{

    public class AnalyticsServiceSubscriber : SubscriberBase
    {
        private readonly Dictionary<string, int> _eventCounts = new();
        private readonly Dictionary<string, double> _totalLatencyMs = new();
        private readonly Dictionary<string, double> _maxLatencyMs = new();
        private readonly object _sync = new();

        public AnalyticsServiceSubscriber()
            : base("AnalyticsService", 500, Event.OrderCreated, Event.BouquetPrepared, Event.FloristAssigned, Event.DeliveryArranged)
        {
        }

        protected override SubscriberResult Process(Event evt)
        {
            double latencyMs = (DateTime.Now - evt.Timestamp).TotalMilliseconds;

            lock (_sync)
            {
                _eventCounts[evt.EventType] = (_eventCounts.TryGetValue(evt.EventType, out int count) ? count : 0) + 1;
                _totalLatencyMs[evt.EventType] = (_totalLatencyMs.TryGetValue(evt.EventType, out double total) ? total : 0) + latencyMs;

                double max = _maxLatencyMs.TryGetValue(evt.EventType, out double current) ? current : 0;
                if (latencyMs > max)
                    _maxLatencyMs[evt.EventType] = latencyMs;
            }

            return SubscriberResult.Ok($"статистика обновлена: {evt.EventType}, задержка {latencyMs:F0} мс");
        }

        public object GetStatistics()
        {
            lock (_sync)
            {
                var items = new List<object>();

                foreach (var pair in _eventCounts)
                {
                    double total = _totalLatencyMs.TryGetValue(pair.Key, out double t) ? t : 0;
                    double max = _maxLatencyMs.TryGetValue(pair.Key, out double m) ? m : 0;

                    items.Add(new
                    {
                        EventType = pair.Key,
                        Count = pair.Value,
                        AvgLatencyMs = Math.Round(total / pair.Value, 1),
                        MaxLatencyMs = Math.Round(max, 1)
                    });
                }

                return new
                {
                    TotalEvents = ProcessedCount,
                    ByType = items
                };
            }
        }
    }
}
