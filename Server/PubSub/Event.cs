using System;
using System.Collections.Generic;

namespace Server.PubSub
{
    public class Event
    {
        public const string OrderCreated = "OrderCreated";
        public const string BouquetPrepared = "BouquetPrepared";
        public const string FloristAssigned = "FloristAssigned";
        public const string DeliveryArranged = "DeliveryArranged";

        public static readonly string[] KnownTypes =
        {
            OrderCreated,
            BouquetPrepared,
            FloristAssigned,
            DeliveryArranged
        };

        public string EventId { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);

        public string EventType { get; set; } = "";

        public int EntityId { get; set; }

        public DateTime Timestamp { get; set; } = DateTime.Now;

        public string ClientId { get; set; } = "";

        public Dictionary<string, string> Data { get; set; } = new();

        public Event() { }

        public Event(string eventType, int entityId, string clientId = "", Dictionary<string, string>? data = null)
        {
            EventType = eventType;
            EntityId = entityId;
            ClientId = clientId;
            if (data != null)
                Data = data;
        }

        public Event With(string key, string value)
        {
            Data[key] = value;
            return this;
        }

        public string Get(string key)
        {
            return Data.TryGetValue(key, out var value) ? value : "";
        }

        public bool IsValid => !string.IsNullOrWhiteSpace(EventType);

        public override string ToString()
        {
            return $"{EventType} (EventId = {EventId}, EntityId = {EntityId}, Client = {ClientId}, {Timestamp:HH:mm:ss.fff})";
        }
    }
}
