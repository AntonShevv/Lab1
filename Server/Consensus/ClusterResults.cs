using System.Collections.Generic;

namespace Server.Consensus
{
    public class NodeVote
    {
        public int NodeId { get; set; }

        public string NodeName { get; set; } = "";

        public string Decision { get; set; } = "";
    }

    public class ElectionResult
    {
        public bool Success { get; set; }

        public int LeaderId { get; set; }

        public string Leader { get; set; } = "";

        public int AvailableCount { get; set; }

        public int Majority { get; set; }

        public string Message { get; set; } = "";
    }

    public class HeartbeatReport
    {
        public int HeartbeatsSent { get; set; }

        public int NoResponseCount { get; set; }

        public string? DetectedFailure { get; set; }

        public bool ReElectionStarted { get; set; }

        public string? NewLeader { get; set; }

        public string? Leader { get; set; }
    }

    public class ConsensusResult
    {
        public string Proposal { get; set; } = "";

        public int LeaderId { get; set; }

        public string Leader { get; set; } = "";

        public int Yes { get; set; }

        public int No { get; set; }

        public int NoResponse { get; set; }

        public int Majority { get; set; }

        public bool Achieved { get; set; }

        public string Message { get; set; } = "";

        public List<NodeVote> Votes { get; set; } = new();
    }
}
