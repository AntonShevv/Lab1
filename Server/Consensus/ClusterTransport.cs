using System;
using System.Collections.Generic;

namespace Server.Consensus
{
    public class ClusterTransport
    {
        private readonly Dictionary<int, ClusterNode> _nodes;

        public ClusterTransport(IEnumerable<ClusterNode> nodes)
        {
            _nodes = new Dictionary<int, ClusterNode>();
            foreach (var node in nodes)
                _nodes[node.Id] = node;
        }

        public int SentCount { get; private set; }

        public int DroppedCount { get; private set; }

        public ClusterMessage? Send(ClusterMessage message)
        {
            if (message == null || !message.IsValid)
            {
                DroppedCount++;
                ClusterJournal.Write("TRANSPORT → INVALID MESSAGE");
                return null;
            }

            if (!_nodes.TryGetValue(message.To, out var target))
            {
                DroppedCount++;
                ClusterJournal.Write($"Node {message.To} → UNKNOWN NODE");
                return null;
            }

            SentCount++;

            if (!target.IsAvailable)
            {
                DroppedCount++;
                return null;
            }

            return target.Receive(message);
        }
    }
}
