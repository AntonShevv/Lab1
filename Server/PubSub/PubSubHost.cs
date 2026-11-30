using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Server.PubSub.Subscribers;

namespace Server.PubSub
{
    public static class PubSubHost
    {
        private static readonly object _sync = new();
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private static bool _initialized;
        private static readonly List<DynamicSubscriber> _dynamicSubscribers = new();
        private static BrokerCluster? _cluster;
        private static EventPublisher? _publisher;
        private static CancellationTokenSource? _cts;

        public static AnalyticsServiceSubscriber? Analytics { get; private set; }

        public static BrokerCluster Cluster =>
            _cluster ?? throw new InvalidOperationException("Pub/Sub не инициализирован");

        public static EventPublisher Publisher =>
            _publisher ?? throw new InvalidOperationException("Pub/Sub не инициализирован");

        public static bool IsInitialized => _initialized;

        public static void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                var cluster = new BrokerCluster();
                cluster.AddBroker("Broker-1");
                cluster.AddBroker("Broker-2");

                cluster.RegisterSubscriber(new LoggerSubscriber());
                cluster.RegisterSubscriber(new FloristServiceSubscriber());
                cluster.RegisterSubscriber(new NotificationServiceSubscriber());

                Analytics = new AnalyticsServiceSubscriber();
                cluster.RegisterSubscriber(Analytics);

                _cluster = cluster;
                _publisher = new EventPublisher(cluster);
                _initialized = true;

                EventJournal.Write($"PubSub → START: брокеров {cluster.Brokers.Count}, " +
                                   $"подписчиков {cluster.GetAllSubscribers().Count} " +
                                   $"({string.Join(", ", cluster.GetAllSubscribers().Select(s => s.Name))})");

                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _ = Task.Run(() => RetryLoop(token));
            }
        }

        public static void Publish(Event evt)
        {
            if (!_initialized || _publisher == null)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await _publisher.PublishAsync(evt);
                }
                catch (Exception ex)
                {
                    EventJournal.Write($"PubSub → PUBLISH ERROR: {ex.Message}");
                }
            });
        }

        private static async Task RetryLoop(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(2000, token);

                    try
                    {
                        await Cluster.FlushQueuesAsync();
                    }
                    catch (Exception ex)
                    {
                        EventJournal.Write($"PubSub → RETRY LOOP ERROR: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public static string GetStatus()
        {
            if (!_initialized || _cluster == null || _publisher == null)
            {
                return JsonSerializer.Serialize(
                    new { Success = false, Message = "Pub/Sub не инициализирован" }, JsonOptions);
            }

            var brokers = _cluster.Brokers.Select(broker => new
            {
                broker.Name,
                broker.IsAvailable,
                QueueSize = broker.QueueSize,
                broker.PublishedCount,
                broker.DeliveredCount,
                broker.FailedDeliveryCount,
                broker.QueueFlushedCount,
                Subscribers = broker.GetAllSubscribers().Select(subscriber => new
                {
                    subscriber.Name,
                    subscriber.IsAvailable,
                    subscriber.ProcessingDelayMs,
                    subscriber.ProcessedCount,
                    subscriber.FailedCount,
                    SubscribedEvents = subscriber.SubscribedEvents.ToArray(),
                    HandledByType = (subscriber as SubscriberBase)?.HandledByType
                }).ToArray()
            }).ToArray();

            var status = new
            {
                Publisher = new
                {
                    _publisher.Name,
                    _publisher.PublishedCount,
                    _publisher.FailedCount
                },
                Brokers = brokers,
                ClusterQueue = _cluster.PendingCount,
                ClusterQueueItems = _cluster.GetPendingSnapshot(),
                Analytics = Analytics?.GetStatistics(),
                DynamicSubscribers = GetDynamicSnapshot(),
                Journal = EventJournal.Tail(20)
            };

            return JsonSerializer.Serialize(status, JsonOptions);
        }

        public static string ToggleSubscriber(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new Exception("Не указано имя Subscriber");

            var subscriber = Cluster.FindSubscriber(name.Trim())
                ?? throw new Exception($"Subscriber '{name}' не зарегистрирован");

            subscriber.IsAvailable = !subscriber.IsAvailable;

            EventJournal.Write($"{subscriber.Name} → {(subscriber.IsAvailable ? "AVAILABLE" : "UNAVAILABLE")} (переключено вручную)");

            return JsonSerializer.Serialize(new
            {
                Subscriber = subscriber.Name,
                subscriber.IsAvailable,
                Message = subscriber.IsAvailable ? "Subscriber доступен" : "Subscriber недоступен"
            }, JsonOptions);
        }

        public static string ToggleBroker(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new Exception("Не указано имя Broker");

            var broker = Cluster.FindBroker(name.Trim())
                ?? throw new Exception($"Broker '{name}' не найден");

            broker.IsAvailable = !broker.IsAvailable;

            EventJournal.Write($"{broker.Name} → {(broker.IsAvailable ? "AVAILABLE" : "UNAVAILABLE")} (переключено вручную)");

            return JsonSerializer.Serialize(new
            {
                Broker = broker.Name,
                broker.IsAvailable,
                QueueSize = broker.QueueSize,
                Message = broker.IsAvailable ? "Broker доступен" : "Broker недоступен, события будут копиться в очереди"
            }, JsonOptions);
        }

        public static string FailSubscriber(string data)
        {
            var parts = (data ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length < 2)
                throw new Exception("Формат данных: имя_подписчика;количество_сбоев, например Logger;2");

            var subscriber = Cluster.FindSubscriber(parts[0])
                ?? throw new Exception($"Subscriber '{parts[0]}' не зарегистрирован");

            if (!int.TryParse(parts[1], out int attempts) || attempts <= 0)
                throw new Exception("Количество сбоев должно быть положительным числом");

            if (subscriber is not SubscriberBase subscriberBase)
                throw new Exception($"Subscriber '{subscriber.Name}' не поддерживает имитацию сбоя");

            subscriberBase.FailNextAttempts = attempts;

            EventJournal.Write($"{subscriber.Name} → FAIL x{attempts} (имитация сбоя)");

            return JsonSerializer.Serialize(new
            {
                Subscriber = subscriber.Name,
                FailNextAttempts = attempts,
                Message = $"следующие {attempts} обработок завершатся ошибкой, затем Broker доставит событие повторно"
            }, JsonOptions);
        }

        public static string RegisterSubscriber(string data)
        {
            if (!_initialized || _cluster == null)
                throw new Exception("Pub/Sub не инициализирован");

            var parts = (data ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length < 2)
                throw new Exception("Формат данных: имя;типы_событий[;задержка], например Metrics;OrderCreated,DeliveryArranged;500");

            string name = parts[0];
            if (string.IsNullOrWhiteSpace(name))
                throw new Exception("Не указано имя Subscriber");

            if (_cluster.FindSubscriber(name) != null)
                throw new Exception($"Subscriber '{name}' уже зарегистрирован");

            var requested = parts[1].Split(new[] { ',', ' ' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            string[] eventTypes;

            if (requested.Length == 1 &&
                (requested[0].Equals("all", StringComparison.OrdinalIgnoreCase) ||
                 requested[0].Equals("все", StringComparison.OrdinalIgnoreCase)))
            {
                eventTypes = Event.KnownTypes;
            }
            else
            {
                var unknown = requested
                    .Where(t => !Event.KnownTypes.Contains(t, StringComparer.OrdinalIgnoreCase))
                    .ToArray();

                if (unknown.Length > 0)
                    throw new Exception($"Неизвестный тип события: {string.Join(", ", unknown)}. " +
                                        $"Доступны: {string.Join(", ", Event.KnownTypes)} или all");

                eventTypes = requested
                    .Select(t => Event.KnownTypes.First(k => k.Equals(t, StringComparison.OrdinalIgnoreCase)))
                    .ToArray();
            }

            int delayMs = 1000;
            if (parts.Length > 2 && (!int.TryParse(parts[2], out delayMs) || delayMs < 0))
                throw new Exception("Задержка обработки должна быть неотрицательным числом, мс");

            var subscriber = new DynamicSubscriber(name, delayMs, eventTypes);
            var broker = _cluster.RegisterSubscriber(subscriber);

            lock (_sync) _dynamicSubscribers.Add(subscriber);

            EventJournal.Write($"REGISTERED {name} → {string.Join(", ", eventTypes)} ({broker.Name})");

            return JsonSerializer.Serialize(new
            {
                Subscriber = subscriber.Name,
                Broker = broker.Name,
                EventTypes = eventTypes,
                subscriber.ProcessingDelayMs,
                Message = $"Subscriber {subscriber.Name} подписан на {string.Join(", ", eventTypes)}; Publisher не изменялся"
            }, JsonOptions);
        }

        private static object[] GetDynamicSnapshot()
        {
            lock (_sync)
            {
                return _dynamicSubscribers.Select(subscriber => (object)new
                {
                    subscriber.Name,
                    subscriber.ProcessingDelayMs,
                    subscriber.ProcessedCount,
                    subscriber.FailedCount,
                    SubscribedEvents = subscriber.SubscribedEvents.ToArray(),
                    HandledByType = subscriber.HandledByType,
                    subscriber.ReceivedEvents
                }).ToArray();
            }
        }
    }
}
