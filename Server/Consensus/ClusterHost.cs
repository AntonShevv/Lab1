using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.Consensus
{
    public static class ClusterHost
    {
        public const string DefaultProposal = "OrderStatus=Confirmed";

        private static readonly object _sync = new();
        private static Cluster? _cluster;

        public static bool IsInitialized => _cluster != null;

        public static Cluster Instance =>
            _cluster ?? throw new InvalidOperationException("Кластер узлов не инициализирован");

        public static void Initialize()
        {
            lock (_sync)
            {
                if (_cluster != null)
                    return;

                _cluster = new Cluster(5);
            }
        }
        public static string GetStatus()
        {
            if (!IsInitialized)
                return "Кластер не инициализирован";

            var cluster = Instance;
            var lines = cluster.Nodes
                .Select(node => $"{node.Name} — {StatusOf(node)}")
                .ToList();

            lines.Add("");
            lines.Add($"Leader: {cluster.FindLeader()?.Name ?? "—"}");
            lines.Add($"Majority: {cluster.Majority}");
            lines.Add($"Available: {cluster.GetAvailableNodes().Count}/{cluster.NodeCount}");

            return string.Join(Environment.NewLine, lines);
        }

        public static string GetJournal()
        {
            if (!IsInitialized)
                return "Кластер не инициализирован";

            var entries = ClusterJournal.Tail(30);

            if (entries.Count == 0)
                return "Журнал пуст";

            return string.Join(Environment.NewLine, entries);
        }
        public static string RunElection()
        {
            EnsureInitialized();
            var result = Instance.RunElection();
            var cluster = Instance;

            if (!result.Success)
                return $"Election failed{Environment.NewLine}Available: 0/{cluster.NodeCount}";

            return Join(
                "Election started",
                $"Leader: {result.Leader}",
                $"Available: {result.AvailableCount}/{cluster.NodeCount}");
        }

        public static string CheckHeartbeats()
        {
            EnsureInitialized();
            var cluster = Instance;
            var report = cluster.CheckHeartbeats();

            var lines = new List<string>
            {
                $"Heartbeat: {report.HeartbeatsSent} sent, {report.NoResponseCount} no response"
            };

            if (report.DetectedFailure != null)
            {
                lines.Add($"{report.DetectedFailure} — FAILED");

                if (report.ReElectionStarted)
                    lines.Add("New election started");
            }

            lines.Add($"Leader: {cluster.FindLeader()?.Name ?? "—"}");
            lines.Add($"Available: {cluster.GetAvailableNodes().Count}/{cluster.NodeCount}");

            return string.Join(Environment.NewLine, lines);
        }

        public static string SimulateFailure(string data)
        {
            EnsureInitialized();
            var ids = ParseNodeIds(data, "SimulateNodeFailure");
            var cluster = Instance;

            var lines = new List<string>();

            foreach (var id in ids)
            {
                var node = cluster.SimulateFailure(id);
                lines.Add($"{node.Name} — {StatusOf(node)}");
            }

            var report = cluster.CheckHeartbeats();

            lines.Add(report.DetectedFailure != null
                ? "New election started"
                : $"Heartbeat: {report.HeartbeatsSent} sent, {report.NoResponseCount} no response");
            lines.Add($"Leader: {cluster.FindLeader()?.Name ?? "—"}");
            lines.Add($"Available: {cluster.GetAvailableNodes().Count}/{cluster.NodeCount}");
            lines.Add($"Majority: {cluster.Majority}");

            return string.Join(Environment.NewLine, lines);
        }

        public static string RestoreNode(string data)
        {
            EnsureInitialized();
            var ids = ParseNodeIds(data, "RestoreNode");
            var cluster = Instance;

            var lines = new List<string>();

            foreach (var id in ids)
            {
                var node = cluster.RestoreNode(id, runElection: false);
                lines.Add($"{node.Name} — {StatusOf(node)}");
            }

            var election = cluster.RunElection();

            lines.Add($"Leader: {election.Leader}");
            lines.Add($"Available: {cluster.GetAvailableNodes().Count}/{cluster.NodeCount}");

            return string.Join(Environment.NewLine, lines);
        }

        public static string Propose(string data)
        {
            EnsureInitialized();
            var value = string.IsNullOrWhiteSpace(data) ? DefaultProposal : data.Trim();
            var result = Instance.Propose(value);

            var lines = new List<string>
            {
                $"Leader {result.Leader} — PROPOSE {result.Proposal}"
            };

            foreach (var vote in result.Votes)
                lines.Add($"{vote.NodeName} — {vote.Decision}");

            lines.Add("");
            lines.Add($"YES = {result.Yes}");
            lines.Add($"Majority = {result.Majority}");
            lines.Add(result.Achieved ? "CONSENSUS ACHIEVED" : "CONSENSUS NOT ACHIEVED");

            return string.Join(Environment.NewLine, lines);
        }

        public static string RunExperiment(string data)
        {
            EnsureInitialized();

            if (!int.TryParse((data ?? "").Trim(), out int scenario) || scenario < 1 || scenario > 4)
                throw new Exception("Укажите номер эксперимента от 1 до 4");

            var cluster = Instance;
            cluster.RestoreAllNodes();

            int[] failedNodes = scenario switch
            {
                1 => Array.Empty<int>(),
                2 => new[] { 5 },
                3 => new[] { 4, 5 },
                4 => new[] { 3, 4, 5 },
                _ => Array.Empty<int>()
            };

            var election = cluster.RunElection();

            foreach (var id in failedNodes)
                cluster.SimulateFailure(id);

            var heartbeat = cluster.CheckHeartbeats();
            var consensus = cluster.Propose(scenario == 1
                ? DefaultProposal
                : $"ConfigurationVersion={10 + scenario}");

            var lines = new List<string>
            {
                scenario switch
                {
                    1 => "Experiment 1: все узлы доступны",
                    2 => "Experiment 2: отказ Node 5",
                    3 => "Experiment 3: отказ Node 4, Node 5",
                    _ => "Experiment 4: отказ Node 3, Node 4, Node 5"
                }
            };

            foreach (var node in cluster.Nodes)
                lines.Add($"{node.Name} — {StatusOf(node)}");

            lines.Add("");
            lines.Add($"Leader before: {election.Leader}");
            lines.Add($"Leader after: {heartbeat.NewLeader ?? heartbeat.Leader ?? "—"}");
            lines.Add($"Available: {cluster.GetAvailableNodes().Count}/{cluster.NodeCount}");
            lines.Add($"Majority: {cluster.Majority}");
            lines.Add($"YES = {consensus.Yes}");
            lines.Add(consensus.Achieved ? "CONSENSUS ACHIEVED" : "CONSENSUS NOT ACHIEVED");
            lines.Add($"Ожидалось: {(scenario == 4 ? "CONSENSUS NOT ACHIEVED" : "CONSENSUS ACHIEVED")}");
            lines.Add($"Match: {((scenario == 4) == (!consensus.Achieved) ? "да" : "нет")}");

            return string.Join(Environment.NewLine, lines);
        }

        private static string StatusOf(ClusterNode node) =>
            node.IsAvailable ? "AVAILABLE" : "FAILED";

        private static string Join(params string[] lines) => string.Join(Environment.NewLine, lines);

        private static void EnsureInitialized()
        {
            if (!IsInitialized)
                throw new Exception("Кластер узлов не инициализирован");
        }

        private static int[] ParseNodeIds(string data, string operation)
        {
            var parts = (data ?? "")
                .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length == 0)
                throw new Exception($"{operation}: укажите ID узла, например 5 или 4,5");

            var ids = new List<int>();

            foreach (var part in parts)
            {
                if (!int.TryParse(part, out int id) || id < 1 || id > Instance.NodeCount)
                    throw new Exception($"{operation}: некорректный ID узла '{part}'. Допустимо от 1 до {Instance.NodeCount}");

                if (!ids.Contains(id))
                    ids.Add(id);
            }

            return ids.ToArray();
        }
    }
}
