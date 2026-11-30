using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Server.Consensus
{
    public enum NodeStatus
    {
        Available,
        Failed
    }

    public enum NodeRole
    {
        Follower,
        Leader
    }

    public class ClusterNode
    {
        private readonly ConcurrentQueue<ClusterMessage> _inbox = new();
        private readonly List<int> _knownNodeIds = new();

        public ClusterNode(int id)
        {
            if (id <= 0)
                throw new ClusterException("ID узла должен быть положительным числом");

            Id = id;
        }

        public int Id { get; }

        public string Name => $"Node {Id}";

        public NodeStatus Status { get; private set; } = NodeStatus.Available;

        public NodeRole Role { get; private set; } = NodeRole.Follower;

        public bool IsAvailable => Status == NodeStatus.Available;

        public bool IsLeader => Role == NodeRole.Leader;

        public bool VotesYes { get; set; } = true;

        public int HeartbeatsAnswered { get; private set; }

        public int VotesCast { get; private set; }

        public int ReceivedMessages { get; private set; }

        public int InboxCount => _inbox.Count;

        public IReadOnlyList<int> KnownNodeIds => _knownNodeIds.AsReadOnly();

        public string State => $"{Name}: Status={Status}, Role={Role}";

        public void LearnPeers(IEnumerable<int> nodeIds)
        {
            _knownNodeIds.Clear();
            _knownNodeIds.AddRange(nodeIds.Where(id => id != Id).Distinct().OrderBy(id => id));
        }

        public void Fail()
        {
            Status = NodeStatus.Failed;
        }

        public void Restore()
        {
            Status = NodeStatus.Available;
            Role = NodeRole.Follower;
        }

        public void BecomeLeader()
        {
            Role = NodeRole.Leader;
        }

        public void BecomeFollower()
        {
            Role = NodeRole.Follower;
        }

        public ClusterMessage? Receive(ClusterMessage message)
        {
            if (message == null)
            {
                ClusterJournal.Write($"{Name} → REJECTED: пустое сообщение");
                return null;
            }

            if (!message.IsValid)
            {
                ClusterJournal.Write($"{Name} → REJECTED: некорректное сообщение");
                return null;
            }

            if (message.To != Id)
            {
                ClusterJournal.Write($"{Name} → REJECTED: сообщение адресовано Node {message.To}");
                return null;
            }

            if (!IsAvailable)
            {
                ClusterJournal.Write($"{Name} → REJECTED: узел FAILED");
                return null;
            }

            _inbox.Enqueue(message);
            ReceivedMessages++;

            return Handle(message);
        }

        private ClusterMessage? Handle(ClusterMessage message)
        {
            switch (message.Type)
            {
                case ClusterMessageType.HeartbeatRequest:
                    HeartbeatsAnswered++;
                    return new ClusterMessage(ClusterMessageType.HeartbeatResponse, Id, message.From) { Success = true };

                case ClusterMessageType.ElectionRequest:
                    return new ClusterMessage(ClusterMessageType.ElectionResponse, Id, message.From) { Success = true };

                case ClusterMessageType.VoteRequest:
                    bool approve = VotesYes && !string.IsNullOrWhiteSpace(message.Payload);
                    VotesCast++;
                    return new ClusterMessage(ClusterMessageType.VoteResponse, Id, message.From)
                    {
                        Success = approve,
                        Payload = message.Payload
                    };

                default:
                    ClusterJournal.Write($"{Name} → REJECTED: неподдерживаемый тип сообщения {message.Type}");
                    return null;
            }
        }
    }
}
