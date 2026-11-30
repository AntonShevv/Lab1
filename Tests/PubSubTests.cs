using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Server.PubSub;
using Xunit;

namespace Tests
{
    public class PubSubTests
    {
        public List<(string Name, Func<Task> Run)> GetAll()
        {
            return new List<(string, Func<Task>)>
            {
                ("Pub/Sub: корректное создание события", (Func<Task>)EventCreation),
                ("Pub/Sub: регистрация подписки в Broker", (Func<Task>)SubscriptionRegistration),
                ("Pub/Sub: доставка события подписанному Subscriber", (Func<Task>)SingleSubscriberDelivery),
                ("Pub/Sub: отсутствие доставки неподписанному Subscriber", (Func<Task>)NotSubscribedSubscriberGetsNothing),
                ("Pub/Sub: одно событие нескольким Subscriber", (Func<Task>)MultipleSubscribersReceiveEvent),
                ("Pub/Sub: фильтрация по типам событий", (Func<Task>)EventTypeFiltering),
                ("Pub/Sub: отказ Subscriber не останавливает Broker", (Func<Task>)SubscriberFailureDoesNotStopBroker),
                ("Pub/Sub: недоступный Subscriber получает событие из очереди", (Func<Task>)UnavailableSubscriberQueuesEvent),
                ("Pub/Sub: повторная доставка после двух сбоев", (Func<Task>)RetryDeliversAfterTwoFailures),
                ("Pub/Sub: новый Subscriber без изменения Publisher", (Func<Task>)NewSubscriberReceivesWithoutPublisherChange),
                ("Pub/Sub: некорректное событие отклоняется", (Func<Task>)InvalidEventRejected),
                ("Pub/Sub: недоступный Broker не роняет Publisher", (Func<Task>)BrokerUnavailableReturnsError)
            };
        }


        private class TestSubscriber : SubscriberBase
        {
            public List<Event> Received { get; } = new();

            public TestSubscriber(string name, int delay, params string[] eventTypes)
                : base(name, delay, eventTypes) { }

            protected override SubscriberResult Process(Event evt)
            {
                Received.Add(evt);
                return SubscriberResult.Ok($"{Name} обработал {evt.EventType}");
            }
        }

        private class FailingSubscriber : SubscriberBase
        {
            public FailingSubscriber(string name, params string[] eventTypes)
                : base(name, 0, eventTypes) { }

            protected override SubscriberResult Process(Event evt)
            {
                throw new InvalidOperationException("сбой обработки (тест)");
            }
        }

        private static BrokerCluster CreateCluster(int brokersCount)
        {
            var cluster = new BrokerCluster();

            for (int i = 1; i <= brokersCount; i++)
            {
                var broker = cluster.AddBroker($"Broker-{i}");
                broker.RetryDelayMs = 5;
            }

            return cluster;
        }


        [Fact]
        public Task EventCreation()
        {
            var evt = new Event(Event.OrderCreated, 125, "Client_1").With("TotalPrice", "400.00");

            Assert.Equal("OrderCreated", evt.EventType);
            Assert.Equal(125, evt.EntityId);
            Assert.Equal("Client_1", evt.ClientId);
            Assert.Equal("400.00", evt.Get("TotalPrice"));
            Assert.False(string.IsNullOrEmpty(evt.EventId));
            Assert.True(evt.IsValid);
            Assert.True((DateTime.Now - evt.Timestamp).TotalSeconds < 5);

            Assert.False(new Event().IsValid);

            return Task.CompletedTask;
        }

        [Fact]
        public Task SubscriptionRegistration()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("Logger", 0, Event.OrderCreated, Event.BouquetPrepared);

            cluster.RegisterSubscriber(subscriber);
            var broker = cluster.Brokers[0];

            Assert.Single(broker.GetSubscribers(Event.OrderCreated));
            Assert.Single(broker.GetSubscribers(Event.BouquetPrepared));
            Assert.Empty(broker.GetSubscribers(Event.DeliveryArranged));
            Assert.Single(broker.GetAllSubscribers());

            return Task.CompletedTask;
        }

        [Fact]
        public async Task SingleSubscriberDelivery()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("Logger", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(subscriber);

            var result = await cluster.PublishAsync(new Event(Event.OrderCreated, 1, "Client_1"));

            Assert.Equal(1, result.Delivered);
            Assert.True(result.Success);
            Assert.Single(subscriber.Received);
            Assert.Equal(1, subscriber.Received[0].EntityId);
        }

        [Fact]
        public async Task NotSubscribedSubscriberGetsNothing()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("NotificationService", 0, Event.BouquetPrepared);
            cluster.RegisterSubscriber(subscriber);

            var result = await cluster.PublishAsync(new Event(Event.OrderCreated, 1, "Client_1"));

            Assert.Empty(subscriber.Received);
            Assert.Equal(0, result.Delivered);
            Assert.False(result.Success);
        }

        [Fact]
        public async Task MultipleSubscribersReceiveEvent()
        {
            var cluster = CreateCluster(2);

            var logger = new TestSubscriber("Logger", 0, Event.OrderCreated);
            var florist = new TestSubscriber("FloristService", 0, Event.OrderCreated);
            var notification = new TestSubscriber("NotificationService", 0, Event.OrderCreated);

            cluster.RegisterSubscriber(logger);
            cluster.RegisterSubscriber(florist);
            cluster.RegisterSubscriber(notification);

            var result = await cluster.PublishAsync(new Event(Event.OrderCreated, 7, "Client_2"));

            Assert.Single(logger.Received);
            Assert.Single(florist.Received);
            Assert.Single(notification.Received);
            Assert.Equal(3, result.Delivered);
        }

        [Fact]
        public async Task EventTypeFiltering()
        {
            var cluster = CreateCluster(2);

            var logger = new TestSubscriber("Logger", 0, Event.OrderCreated, Event.DeliveryArranged);
            var florist = new TestSubscriber("FloristService", 0, Event.BouquetPrepared);

            cluster.RegisterSubscriber(logger);
            cluster.RegisterSubscriber(florist);

            await cluster.PublishAsync(new Event(Event.OrderCreated, 1, "Client_1"));
            await cluster.PublishAsync(new Event(Event.BouquetPrepared, 1, "Client_1"));
            await cluster.PublishAsync(new Event(Event.DeliveryArranged, 1, "Client_1"));

            Assert.Equal(2, logger.Received.Count);
            Assert.All(logger.Received, e => Assert.NotEqual(Event.BouquetPrepared, e.EventType));

            Assert.Single(florist.Received);
            Assert.Equal(Event.BouquetPrepared, florist.Received[0].EventType);
        }

        [Fact]
        public async Task SubscriberFailureDoesNotStopBroker()
        {
            var cluster = CreateCluster(1);

            var failing = new FailingSubscriber("BrokenService", Event.OrderCreated);
            var healthy = new TestSubscriber("Logger", 0, Event.OrderCreated);

            cluster.RegisterSubscriber(failing);
            cluster.RegisterSubscriber(healthy);

            var result = await cluster.PublishAsync(new Event(Event.OrderCreated, 3, "Client_1"));

            Assert.Single(healthy.Received);
            Assert.Equal(1, result.Delivered);
            Assert.Equal(1, result.Failed);

            Assert.Equal(1, cluster.Brokers[0].QueueSize);
        }

        [Fact]
        public async Task UnavailableSubscriberQueuesEvent()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("NotificationService", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(subscriber);

            var broker = cluster.Brokers[0];
            subscriber.IsAvailable = false;

            await cluster.PublishAsync(new Event(Event.OrderCreated, 4, "Client_1"));

            Assert.Empty(subscriber.Received);
            Assert.Equal(1, broker.QueueSize);

            subscriber.IsAvailable = true;
            int delivered = await cluster.FlushQueuesAsync();

            Assert.Equal(1, delivered);
            Assert.Single(subscriber.Received);
            Assert.Equal(0, broker.QueueSize);
        }

        [Fact]
        public async Task RetryDeliversAfterTwoFailures()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("Logger", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(subscriber);

            subscriber.FailNextAttempts = 2;

            var result = await cluster.PublishAsync(new Event(Event.OrderCreated, 5, "Client_1"));

            Assert.Equal(1, result.Delivered);
            Assert.Single(subscriber.Received);
            Assert.Equal(2, subscriber.FailedCount);
            Assert.Equal(0, cluster.Brokers[0].QueueSize);
        }

        [Fact]
        public async Task NewSubscriberReceivesWithoutPublisherChange()
        {
            var cluster = CreateCluster(2);
            var logger = new TestSubscriber("Logger", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(logger);

            var publisher = new EventPublisher(cluster);
            await publisher.PublishAsync(new Event(Event.OrderCreated, 6, "Client_1"));
            Assert.Single(logger.Received);

            var analytics = new TestSubscriber("AnalyticsService", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(analytics);

            await publisher.PublishAsync(new Event(Event.OrderCreated, 7, "Client_1"));

            Assert.Equal(2, logger.Received.Count);
            Assert.Single(analytics.Received);
            Assert.Equal(7, analytics.Received[0].EntityId);
            Assert.Equal(2, publisher.PublishedCount);
        }

        [Fact]
        public async Task InvalidEventRejected()
        {
            var cluster = CreateCluster(1);
            cluster.RegisterSubscriber(new TestSubscriber("Logger", 0, Event.OrderCreated));

            await Assert.ThrowsAsync<InvalidEventException>(
                () => cluster.Brokers[0].PublishAsync(new Event()));

            var publisher = new EventPublisher(cluster);
            var result = await publisher.PublishAsync(null);

            Assert.False(result.Success);
            Assert.False(string.IsNullOrEmpty(result.Error));
        }

        [Fact]
        public async Task BrokerUnavailableReturnsError()
        {
            var cluster = CreateCluster(1);
            var subscriber = new TestSubscriber("Logger", 0, Event.OrderCreated);
            cluster.RegisterSubscriber(subscriber);

            var publisher = new EventPublisher(cluster);
            var broker = cluster.Brokers[0];

            broker.IsAvailable = false;

            var failed = await publisher.PublishAsync(new Event(Event.OrderCreated, 8, "Client_1"));

            Assert.False(failed.Success);
            Assert.False(string.IsNullOrEmpty(failed.Error));
            Assert.Equal(1, cluster.PendingCount);
            Assert.Empty(subscriber.Received);

            broker.IsAvailable = true;
            await cluster.FlushQueuesAsync();

            Assert.Single(subscriber.Received);
            Assert.Equal(0, cluster.PendingCount);
        }
    }
}
