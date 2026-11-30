using System;

namespace Server.Consensus
{
    public enum ClusterMessageType
    {
        HeartbeatRequest,
        HeartbeatResponse,
        ElectionRequest,
        ElectionResponse,
        VoteRequest,
        VoteResponse
    }

    public class ClusterMessage
    {
        public ClusterMessage() { }

        public ClusterMessage(ClusterMessageType type, int from, int to, string payload = "")
        {
            Type = type;
            From = from;
            To = to;
            Payload = payload ?? "";
        }

        public ClusterMessageType Type { get; set; }

        public int From { get; set; }

        public int To { get; set; }

        public string Payload { get; set; } = "";

        public bool Success { get; set; }

        public bool IsValid => To > 0 && From > 0 && Enum.IsDefined(typeof(ClusterMessageType), Type);

        public override string ToString() => $"{Type}: Node {From} → Node {To}";
    }
}
