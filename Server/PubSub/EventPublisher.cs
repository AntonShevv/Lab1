using System;
using System.Threading.Tasks;

namespace Server.PubSub
{
    public class PublishResult
    {
        public bool Success { get; set; }
        public string EventId { get; set; } = "";
        public string EventType { get; set; } = "";
        public int Delivered { get; set; }
        public int Failed { get; set; }
        public int Queued { get; set; }
        public string Message { get; set; } = "";
        public string Error { get; set; } = "";
    }

    public class EventPublisher
    {
        private readonly BrokerCluster _cluster;

        public EventPublisher(BrokerCluster cluster)
        {
            _cluster = cluster;
        }

        public string Name { get; } = "Publisher";

        public int PublishedCount { get; private set; }

        public int FailedCount { get; private set; }

        public async Task<PublishResult> PublishAsync(Event? evt)
        {
            var result = new PublishResult();

            if (evt == null)
            {
                FailedCount++;
                result.Error = "Событие не передано Publisher'у";
                EventJournal.Write($"{Name} → ERROR: {result.Error}");
                return result;
            }

            result.EventId = evt.EventId;
            result.EventType = evt.EventType;

            try
            {
                var clusterResult = await _cluster.PublishAsync(evt);

                result.Success = clusterResult.Success;
                result.Delivered = clusterResult.Delivered;
                result.Failed = clusterResult.Failed;
                result.Queued = clusterResult.Queued;
                result.Message = clusterResult.Message;

                if (result.Success)
                {
                    PublishedCount++;
                }
                else
                {
                    FailedCount++;
                    result.Error = result.Message;
                    EventJournal.Write($"{Name} → ERROR: {result.Message}");
                }
            }
            catch (Exception ex)
            {
                FailedCount++;
                result.Success = false;
                result.Error = ex.Message;
                EventJournal.Write($"{Name} → ERROR: {ex.Message}");
            }

            return result;
        }
    }
}
