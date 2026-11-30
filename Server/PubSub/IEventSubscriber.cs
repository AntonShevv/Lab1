using System.Collections.Generic;
using System.Threading.Tasks;

namespace Server.PubSub
{
    public class SubscriberResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";

        public static SubscriberResult Ok(string message) => new() { Success = true, Message = message };

        public static SubscriberResult Fail(string message) => new() { Success = false, Message = message };
    }

    public interface IEventSubscriber
    {
        string Name { get; }
        IReadOnlyCollection<string> SubscribedEvents { get; }

        int ProcessingDelayMs { get; }

        bool IsAvailable { get; set; }

        int ProcessedCount { get; }
        int FailedCount { get; }

        Task<SubscriberResult> HandleAsync(Event evt);
    }
}
