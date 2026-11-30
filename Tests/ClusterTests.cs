using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Server.Consensus;
using Xunit;

namespace Tests
{
    public class ClusterTests
    {
        public List<(string Name, Func<Task> Run)> GetAll()
        {
            return new List<(string, Func<Task>)>
            {
                ("Кластер: создание 5 узлов", (Func<Task>)NodeCreation),
                ("Кластер: уникальность ID узлов", (Func<Task>)UniqueNodeIds),
                ("Кластер: определение доступных узлов", (Func<Task>)AvailableNodesDetection),
                ("Кластер: выбор лидера (максимальный ID)", (Func<Task>)LeaderElectionPicksMaxId),
                ("Кластер: недоступный узел не может стать лидером", (Func<Task>)FailedNodeCannotBecomeLeader),
                ("Кластер: обнаружение отказа лидера по heartbeat", (Func<Task>)LeaderFailureDetected),
                ("Кластер: повторный выбор лидера после отказа", (Func<Task>)ReElectionAfterLeaderFailure),
                ("Кластер: одновременно только один лидер", (Func<Task>)OnlyOneLeaderAtATime),
                ("Кластер: выборы без доступных узлов", (Func<Task>)ElectionWithoutAvailableNodes),
                ("Кластер: определение большинства", (Func<Task>)MajorityCalculation),
                ("Кластер: положительное голосование", (Func<Task>)PositiveVoting),
                ("Кластер: отрицательное голосование", (Func<Task>)NegativeVoting),
                ("Кластер: достижение консенсуса", (Func<Task>)ConsensusAchieved),
                ("Кластер: консенсус невозможен без большинства", (Func<Task>)ConsensusNotAchievedWithoutMajority),
                ("Кластер: недоступный узел не голосует", (Func<Task>)UnavailableNodeDoesNotVote),
                ("Кластер: работа после смены лидера", (Func<Task>)WorksAfterLeaderChange),
                ("Кластер: ошибочные сообщения отклоняются", (Func<Task>)InvalidMessagesRejected),
                ("Кластер: обработка ошибок операций", (Func<Task>)OperationErrorsHandled),
                ("Кластер: эксперименты 1–4 с отказами", (Func<Task>)ExperimentsMatchExpectedResults)
            };
        }

        private static Cluster CreateCluster(int nodeCount = 5) => new Cluster(nodeCount);


        [Fact]
        public Task NodeCreation()
        {
            var cluster = CreateCluster();

            Assert.Equal(5, cluster.NodeCount);
            Assert.Equal(5, cluster.Nodes.Count);
            Assert.Equal("Node 1", cluster.RequireNode(1).Name);
            Assert.Equal("Node 5", cluster.RequireNode(5).Name);
            Assert.All(cluster.Nodes, node => Assert.Equal(NodeStatus.Available, node.Status));
            Assert.All(cluster.Nodes, node => Assert.Equal(NodeRole.Follower, node.Role));
            Assert.All(cluster.Nodes, node => Assert.Equal(4, node.KnownNodeIds.Count));

            return Task.CompletedTask;
        }

        [Fact]
        public Task UniqueNodeIds()
        {
            var cluster = CreateCluster();

            Assert.Equal(5, cluster.Nodes.Select(node => node.Id).Distinct().Count());
            Assert.All(cluster.Nodes, node => Assert.DoesNotContain(node.Id, node.KnownNodeIds));
            Assert.Throws<ClusterException>(() => new ClusterNode(0));

            return Task.CompletedTask;
        }

        [Fact]
        public Task AvailableNodesDetection()
        {
            var cluster = CreateCluster();

            cluster.SimulateFailure(3);

            Assert.Equal(4, cluster.GetAvailableNodes().Count);
            Assert.Single(cluster.GetFailedNodes());
            Assert.DoesNotContain(cluster.GetAvailableNodes(), node => node.Id == 3);
            Assert.False(cluster.RequireNode(3).IsAvailable);

            return Task.CompletedTask;
        }

        [Fact]
        public Task LeaderElectionPicksMaxId()
        {
            var cluster = CreateCluster();

            var result = cluster.RunElection();

            Assert.True(result.Success);
            Assert.Equal(5, result.LeaderId);
            Assert.Equal("Node 5", cluster.FindLeader()?.Name);
            Assert.Single(cluster.GetLeaders());
            Assert.All(cluster.Nodes.Where(node => node.Id != 5),
                node => Assert.Equal(NodeRole.Follower, node.Role));

            return Task.CompletedTask;
        }

        [Fact]
        public Task FailedNodeCannotBecomeLeader()
        {
            var cluster = CreateCluster();

            cluster.SimulateFailure(5);
            var result = cluster.RunElection();

            Assert.True(result.Success);
            Assert.Equal(4, result.LeaderId);
            Assert.False(cluster.RequireNode(5).IsLeader);
            Assert.Equal(4, cluster.FindLeader()?.Id);

            return Task.CompletedTask;
        }

        [Fact]
        public Task LeaderFailureDetected()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.SimulateFailure(5);
            var report = cluster.CheckHeartbeats();

            Assert.Equal("Node 5", report.DetectedFailure);
            Assert.True(report.NoResponseCount > 0);
            Assert.Contains(ClusterJournal.All(), line => line.Contains("HEARTBEAT TIMEOUT"));
            Assert.Contains(ClusterJournal.All(), line => line.Contains("Node 5 → FAILED"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task ReElectionAfterLeaderFailure()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.SimulateFailure(5);
            var report = cluster.CheckHeartbeats();

            Assert.True(report.ReElectionStarted);
            Assert.Equal("Node 4", report.NewLeader);
            Assert.Equal(4, cluster.FindLeader()?.Id);
            Assert.Single(cluster.GetLeaders());
            Assert.Contains(ClusterJournal.All(), line => line.Contains("New election started"));
            Assert.Contains(ClusterJournal.All(), line => line.Contains("Node 4 elected as LEADER"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task OnlyOneLeaderAtATime()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            Assert.Single(cluster.GetLeaders());

            cluster.SimulateFailure(5);
            cluster.CheckHeartbeats();

            Assert.Single(cluster.GetLeaders());

            cluster.RunElection();
            cluster.RunElection();

            Assert.Single(cluster.GetLeaders());

            return Task.CompletedTask;
        }

        [Fact]
        public Task ElectionWithoutAvailableNodes()
        {
            var cluster = CreateCluster();

            for (int id = 1; id <= 5; id++)
                cluster.SimulateFailure(id);

            var result = cluster.RunElection();

            Assert.False(result.Success);
            Assert.Null(cluster.FindLeader());

            return Task.CompletedTask;
        }

        [Fact]
        public Task MajorityCalculation()
        {
            Assert.Equal(3, CreateCluster(5).Majority);
            Assert.Equal(3, CreateCluster(4).Majority);

            return Task.CompletedTask;
        }

        [Fact]
        public Task PositiveVoting()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            var result = cluster.Propose("OrderStatus=Confirmed");

            Assert.Equal(5, result.Yes);
            Assert.Equal(0, result.No);
            Assert.Equal(0, result.NoResponse);
            Assert.All(result.Votes, vote => Assert.Equal("YES", vote.Decision));

            return Task.CompletedTask;
        }

        [Fact]
        public Task NegativeVoting()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.RequireNode(2).VotesYes = false;

            var result = cluster.Propose("OrderStatus=Cancelled");

            Assert.Equal(4, result.Yes);
            Assert.Equal(1, result.No);
            Assert.Equal("NO", result.Votes.Single(vote => vote.NodeId == 2).Decision);

            return Task.CompletedTask;
        }

        [Fact]
        public Task ConsensusAchieved()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            var result = cluster.Propose("ConfigurationVersion=15");

            Assert.True(result.Achieved);
            Assert.Equal(3, result.Majority);
            Assert.True(result.Yes >= result.Majority);
            Assert.Contains(ClusterJournal.All(), line => line.Contains("CONSENSUS ACHIEVED"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task ConsensusNotAchievedWithoutMajority()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.SimulateFailure(3);
            cluster.SimulateFailure(4);
            cluster.SimulateFailure(5);

            var result = cluster.Propose("ConfigurationVersion=12");

            Assert.False(result.Achieved);
            Assert.Equal(2, result.Yes);
            Assert.Equal(3, result.Majority);
            Assert.Contains(ClusterJournal.All(), line => line.Contains("CONSENSUS NOT ACHIEVED"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task UnavailableNodeDoesNotVote()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.SimulateFailure(2);

            var result = cluster.Propose("OrderStatus=Preparing");

            Assert.True(result.Achieved);
            Assert.Equal(4, result.Yes);
            Assert.Equal(1, result.NoResponse);
            Assert.Equal("NO RESPONSE", result.Votes.Single(vote => vote.NodeId == 2).Decision);
            Assert.Equal(0, cluster.RequireNode(2).VotesCast);

            return Task.CompletedTask;
        }

        [Fact]
        public Task WorksAfterLeaderChange()
        {
            var cluster = CreateCluster();
            cluster.RunElection();

            cluster.SimulateFailure(5);
            cluster.CheckHeartbeats();

            var result = cluster.Propose("OrderStatus=Delivered");

            Assert.True(result.Achieved);
            Assert.Equal(4, result.LeaderId);
            Assert.Equal(4, result.Yes);
            Assert.Equal(4, cluster.FindLeader()?.Id);

            return Task.CompletedTask;
        }

        [Fact]
        public Task InvalidMessagesRejected()
        {
            var node = new ClusterNode(1);
            node.LearnPeers(new[] { 1, 2, 3 });

            Assert.Null(node.Receive(new ClusterMessage(ClusterMessageType.HeartbeatRequest, 1, 0)));

            var valid = node.Receive(new ClusterMessage(ClusterMessageType.HeartbeatRequest, 2, 1));
            Assert.NotNull(valid);
            Assert.Equal(ClusterMessageType.HeartbeatResponse, valid!.Type);
            Assert.True(valid.Success);
            Assert.Equal(1, node.HeartbeatsAnswered);
            Assert.Equal(1, node.InboxCount);

            Assert.Null(node.Receive(new ClusterMessage(ClusterMessageType.HeartbeatRequest, 2, 3)));
            Assert.Null(node.Receive(null!));

            return Task.CompletedTask;
        }

        [Fact]
        public Task OperationErrorsHandled()
        {
            var cluster = CreateCluster();

            Assert.Throws<ClusterException>(() => cluster.RequireNode(9));
            Assert.Throws<ClusterException>(() => cluster.Propose("  "));

            var leader = cluster.RunElection();
            Assert.True(leader.Success);

            for (int id = 1; id <= 5; id++)
                cluster.SimulateFailure(id);

            var result = cluster.Propose("OrderStatus=Confirmed");

            Assert.False(result.Achieved);
            Assert.Equal(0, result.Yes);
            Assert.Equal(5, result.NoResponse);

            return Task.CompletedTask;
        }

        [Fact]
        public Task ExperimentsMatchExpectedResults()
        {
            ClusterHost.Initialize();

            for (int scenario = 1; scenario <= 4; scenario++)
            {
                string report = ClusterHost.RunExperiment(scenario.ToString());

                Assert.Contains("Match: да", report);
                Assert.Contains(
                    scenario == 4 ? "CONSENSUS NOT ACHIEVED" : "CONSENSUS ACHIEVED",
                    report);
            }

            string status = ClusterHost.GetStatus();

            Assert.Contains("Node 1 — AVAILABLE", status);
            Assert.Contains("Majority: 3", status);

            return Task.CompletedTask;
        }
    }
}
