using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Server.PubSub
{
    public abstract class SubscriberBase : IEventSubscriber
    {
        private readonly List<string> _subscribedEvents = new();

        protected SubscriberBase(string name, int processingDelayMs = 0, params string[] subscribedEvents)
        {
            Name = name;
            ProcessingDelayMs = processingDelayMs;

            foreach (var eventType in subscribedEvents)
            {
                if (!_subscribedEvents.Contains(eventType))
                    _subscribedEvents.Add(eventType);
            }
        }

        public string Name { get; }

        public IReadOnlyCollection<string> SubscribedEvents => _subscribedEvents;

        public int ProcessingDelayMs { get; }

        public bool IsAvailable { get; set; } = true;

        public int FailNextAttempts { get; set; }

        public int ProcessedCount { get; private set; }

        public int FailedCount { get; private set; }

        public IReadOnlyDictionary<string, int> HandledByType => _handledByType;

        private readonly Dictionary<string, int> _handledByType = new();

        public async Task<SubscriberResult> HandleAsync(Event evt)
        {
            if (!IsAvailable)
                throw new SubscriberUnavailableException(Name);

            if (ProcessingDelayMs > 0)
                await Task.Delay(ProcessingDelayMs);

            if (FailNextAttempts > 0)
            {
                FailNextAttempts--;
                FailedCount++;
                throw new InvalidOperationException($"имитация сбоя обработки в {Name}");
            }

            SubscriberResult result;
            try
            {
                result = Process(evt);
            }
            catch (Exception)
            {
                FailedCount++;
                throw;
            }

            if (result.Success)
            {
                ProcessedCount++;
                _handledByType[evt.EventType] = (_handledByType.TryGetValue(evt.EventType, out int count) ? count : 0) + 1;
            }
            else
            {
                FailedCount++;
            }

            return result;
        }
        protected abstract SubscriberResult Process(Event evt);
    }
}
