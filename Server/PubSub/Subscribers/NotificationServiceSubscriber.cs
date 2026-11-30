using System.Collections.Generic;

namespace Server.PubSub.Subscribers
{
    public class NotificationServiceSubscriber : SubscriberBase
    {
        private const int KeepNotifications = 20;

        private readonly List<string> _notifications = new();
        private readonly object _sync = new();

        public NotificationServiceSubscriber()
            : base("NotificationService", 2000, Event.OrderCreated, Event.DeliveryArranged)
        {
        }

        public IReadOnlyList<string> Notifications
        {
            get { lock (_sync) return _notifications.ToArray(); }
        }

        protected override SubscriberResult Process(Event evt)
        {
            string text = evt.EventType == Event.OrderCreated
                ? $"Заказ {evt.EntityId} принят, сумма {evt.Get("TotalPrice")}. Ожидайте подтверждения флориста."
                : $"Заказ {evt.EntityId}: доставка {evt.Get("DeliveryDate")} по адресу {evt.Get("Address")}, курьер {evt.Get("CourierName")}.";

            lock (_sync)
            {
                _notifications.Add(text);
                if (_notifications.Count > KeepNotifications)
                    _notifications.RemoveAt(0);
            }

            return SubscriberResult.Ok($"уведомление сформировано: {text}");
        }
    }
}
