using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.Consensus
{
    public class Cluster
    {
        private readonly object _sync = new();
        private readonly Dictionary<int, ClusterNode> _nodes;
        private readonly ClusterTransport _transport;
        private int test = 0;
        public Cluster(int nodeCount = 5)
        {
            if (nodeCount < 1)
                throw new ClusterException("Количество узлов должно быть положительным числом");

            NodeCount = nodeCount;
            _nodes = new Dictionary<int, ClusterNode>();

            for (int id = 1; id <= nodeCount; id++)
                _nodes.Add(id, new ClusterNode(id));

            foreach (var node in _nodes.Values)
                node.LearnPeers(_nodes.Keys);

            _transport = new ClusterTransport(_nodes.Values);

            foreach (var node in Nodes)
                ClusterJournal.Write($"{node.Name} → {StatusOf(node)}");
        }

        public int NodeCount { get; }

        public int Majority => NodeCount / 2 + 1;

        public IReadOnlyCollection<ClusterNode> Nodes => _nodes.Values.OrderBy(n => n.Id).ToArray();

        public ElectionResult? LastElection { get; private set; }

        public ConsensusResult? LastConsensus { get; private set; }

        public int SentMessages => _transport.SentCount;

        public ClusterNode? GetNode(int id) => _nodes.TryGetValue(id, out var node) ? node : null;

        public ClusterNode RequireNode(int id) =>
            GetNode(id) ?? throw new ClusterException($"Узел Node {id} не найден (допустимо 1..{NodeCount})");

        public IReadOnlyList<ClusterNode> GetAvailableNodes() =>
            Nodes.Where(node => node.IsAvailable).ToArray();

        public IReadOnlyList<ClusterNode> GetFailedNodes() =>
            Nodes.Where(node => !node.IsAvailable).ToArray();

        public ClusterNode? FindLeader() =>
            Nodes.FirstOrDefault(node => node.IsLeader && node.IsAvailable);

        public IReadOnlyList<ClusterNode> GetLeaders() =>
            Nodes.Where(node => node.IsLeader && node.IsAvailable).ToArray();

        public ElectionResult RunElection(string? reason = null)
        {
            lock (_sync)
            {
                ClusterJournal.Write(string.IsNullOrEmpty(reason) ? "Election started" : reason);

                var initiator = GetAvailableNodes().FirstOrDefault();

                foreach (var node in Nodes)
                {
                    if (!node.IsAvailable || initiator == null || node.Id == initiator.Id)
                        continue;

                    var response = _transport.Send(
                        new ClusterMessage(ClusterMessageType.ElectionRequest, initiator.Id, node.Id));

                    if (response == null || !response.Success)
                        node.Fail();
                }

                foreach (var node in Nodes)
                    node.BecomeFollower();

                var candidates = GetAvailableNodes();

                if (candidates.Count == 0)
                {
                    ClusterJournal.Write("Election failed: нет доступных узлов");
                    LastElection = new ElectionResult
                    {
                        Success = false,
                        LeaderId = 0,
                        Leader = "—",
                        AvailableCount = 0,
                        Majority = Majority,
                        Message = "Ни один узел не доступен — лидер не выбран"
                    };
                    return LastElection;
                }

                var leader = candidates.OrderByDescending(node => node.Id).First();
                leader.BecomeLeader();

                ClusterJournal.Write($"{leader.Name} elected as LEADER");

                LastElection = new ElectionResult
                {
                    Success = true,
                    LeaderId = leader.Id,
                    Leader = leader.Name,
                    AvailableCount = candidates.Count,
                    Majority = Majority,
                    Message = $"{leader.Name} elected as LEADER"
                };

                return LastElection;
            }
        }

        public HeartbeatReport CheckHeartbeats()
        {
            lock (_sync)
            {
                var leader = Nodes.FirstOrDefault(node => node.IsLeader);

                int sent = 0;
                int noResponse = 0;

                foreach (var source in GetAvailableNodes())
                {
                    foreach (var target in Nodes.Where(node => node.Id != source.Id))
                    {
                        var response = _transport.Send(
                            new ClusterMessage(ClusterMessageType.HeartbeatRequest, source.Id, target.Id));

                        sent++;

                        if (response == null)
                            noResponse++;
                    }
                }

                var failed = GetFailedNodes();
                bool leaderFailed = leader != null && !leader.IsAvailable;

                if (leaderFailed)
                    ClusterJournal.Write($"{leader!.Name} → HEARTBEAT TIMEOUT");

                foreach (var node in failed)
                    ClusterJournal.Write($"{node.Name} → FAILED");

                if (failed.Count == 0)
                    ClusterJournal.Write("Heartbeat: все узлы отвечают");

                var report = new HeartbeatReport
                {
                    HeartbeatsSent = sent,
                    NoResponseCount = noResponse,
                    DetectedFailure = leaderFailed ? leader!.Name : null,
                    Leader = FindLeader()?.Name
                };

                if (leader == null || leaderFailed)
                {
                    if (GetAvailableNodes().Count > 0)
                    {
                        var election = RunElection("New election started");
                        report.ReElectionStarted = true;
                        report.NewLeader = election.Success ? election.Leader : null;
                        report.Leader = election.Success ? election.Leader : null;
                    }
                    else
                    {
                        ClusterJournal.Write("Election failed: нет доступных узлов");
                    }
                }

                return report;
            }
        }

        public ConsensusResult Propose(string value)
        {
            lock (_sync)
            {
                value = (value ?? "").Trim();

                if (value.Length == 0)
                    throw new ClusterException("Не задано предлагаемое значение");

                var leader = FindLeader();

                if (leader == null)
                {
                    RunElection("New election started");
                    leader = FindLeader();

                    if (leader == null)
                    {
                        ClusterJournal.Write("YES = 0");
                        ClusterJournal.Write($"Majority = {Majority}");
                        ClusterJournal.Write("CONSENSUS NOT ACHIEVED");

                        var failed = new ConsensusResult
                        {
                            Proposal = value,
                            Leader = "—",
                            Yes = 0,
                            No = 0,
                            NoResponse = NodeCount,
                            Majority = Majority,
                            Achieved = false,
                            Message = "Лидер не выбран, предложение не отправлено"
                        };
                        LastConsensus = failed;
                        return failed;
                    }
                }

                ClusterJournal.Write($"Leader {leader.Name} → PROPOSE {value}");

                int yes = 0;
                int no = 0;
                int noResponse = 0;
                var votes = new List<NodeVote>();

                foreach (var node in Nodes)
                {
                    if (!node.IsAvailable)
                    {
                        noResponse++;
                        votes.Add(new NodeVote { NodeId = node.Id, NodeName = node.Name, Decision = "NO RESPONSE" });
                        ClusterJournal.Write($"{node.Name} → NO RESPONSE");
                        continue;
                    }

                    if (node.Id == leader.Id)
                    {
                        yes++;
                        votes.Add(new NodeVote { NodeId = node.Id, NodeName = node.Name, Decision = "YES" });
                        ClusterJournal.Write($"{node.Name} → YES");
                        continue;
                    }

                    var response = _transport.Send(
                        new ClusterMessage(ClusterMessageType.VoteRequest, leader.Id, node.Id, value));

                    if (response == null)
                    {
                        noResponse++;
                        votes.Add(new NodeVote { NodeId = node.Id, NodeName = node.Name, Decision = "NO RESPONSE" });
                        ClusterJournal.Write($"{node.Name} → NO RESPONSE");
                    }
                    else if (response.Success)
                    {
                        yes++;
                        votes.Add(new NodeVote { NodeId = node.Id, NodeName = node.Name, Decision = "YES" });
                        ClusterJournal.Write($"{node.Name} → YES");
                    }
                    else
                    {
                        no++;
                        votes.Add(new NodeVote { NodeId = node.Id, NodeName = node.Name, Decision = "NO" });
                        ClusterJournal.Write($"{node.Name} → NO");
                    }
                }

                bool achieved = yes >= Majority;

                ClusterJournal.Write($"YES = {yes}");
                ClusterJournal.Write($"Majority = {Majority}");
                ClusterJournal.Write(achieved ? "CONSENSUS ACHIEVED" : "CONSENSUS NOT ACHIEVED");

                var result = new ConsensusResult
                {
                    Proposal = value,
                    LeaderId = leader.Id,
                    Leader = leader.Name,
                    Yes = yes,
                    No = no,
                    NoResponse = noResponse,
                    Majority = Majority,
                    Achieved = achieved,
                    Votes = votes,
                    Message = achieved
                        ? $"CONSENSUS ACHIEVED: {yes}/{Majority} голосов, значение {value} принято"
                        : $"CONSENSUS NOT ACHIEVED: {yes}/{NodeCount} голосов, требуется большинство {Majority}"
                };

                LastConsensus = result;
                return result;
            }
        }

        public ClusterNode SimulateFailure(int id)
        {
            lock (_sync)
            {
                var node = RequireNode(id);
                node.Fail();
                return node;
            }
        }

        public ClusterNode RestoreNode(int id, bool runElection = true)
        {
            lock (_sync)
            {
                var node = RequireNode(id);

                if (!node.IsAvailable)
                {
                    node.Restore();
                    ClusterJournal.Write($"{node.Name} → AVAILABLE");

                    if (runElection)
                        RunElection("Election started");
                }

                return node;
            }
        }

        public void RestoreAllNodes()
        {
            lock (_sync)
            {
                foreach (var node in Nodes)
                {
                    node.Restore();
                    node.BecomeFollower();
                }
            }
        }

        private static string StatusOf(ClusterNode node) =>
            node.IsAvailable ? "AVAILABLE" : "FAILED";
    }
}
