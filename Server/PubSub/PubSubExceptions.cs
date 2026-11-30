using System;

namespace Server.PubSub
{
    public class BrokerUnavailableException : Exception
    {
        public BrokerUnavailableException(string brokerName)
            : base($"Broker '{brokerName}' недоступен") { }
    }

    public class SubscriberUnavailableException : Exception
    {
        public SubscriberUnavailableException(string subscriberName)
            : base($"Subscriber '{subscriberName}' недоступен") { }
    }

    public class InvalidEventException : Exception
    {
        public InvalidEventException(string message) : base(message) { }
    }
}
