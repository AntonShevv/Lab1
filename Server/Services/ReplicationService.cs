using Server.Configuration;
using Server.Data;
using Microsoft.EntityFrameworkCore;
using System;

using Microsoft.Data.SqlClient;

namespace Server.Services
{
    public class ReplicationService
    {
        public bool IsPrimaryAvailable { get; set; } = true;
        public bool IsReplicaAvailable { get; set; } = true;

        private static readonly object _replicationLock = new object();

        private readonly string primaryConnString = ServerConfig.PrimaryConnectionString;
        private readonly string replicaConnString = ServerConfig.ReplicaConnectionString;

        private string PrimaryDb => ServerConfig.QuoteDatabaseName(ServerConfig.DatabaseName(primaryConnString));
        private string ReplicaDb => ServerConfig.QuoteDatabaseName(ServerConfig.DatabaseName(replicaConnString));

        public void ReplicateData(string clientId)
        {
            if (!IsPrimaryAvailable) return;
            if (!IsReplicaAvailable) return;

            lock (_replicationLock)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff} Replication → START");
                try
                {
                    using var connection = new SqlConnection(replicaConnString);
                    connection.Open();

                    ExecuteSql(connection, "DELETE FROM Deliveries");
                    ExecuteSql(connection, "DELETE FROM Orders");
                    ExecuteSql(connection, "DELETE FROM Customers");
                    ExecuteSql(connection, "DELETE FROM Bouquets");
                    ExecuteSql(connection, "DELETE FROM Florists");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Customers ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Customers (Id, Name, Phone, Email, Address)
                        SELECT Id, Name, Phone, Email, Address FROM {PrimaryDb}.dbo.Customers");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Customers OFF");


                    ExecuteSql(connection, "SET IDENTITY_INSERT Bouquets ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Bouquets (Id, Name, Description, Price, FlowersComposition, Quantity, Available)
                        SELECT Id, Name, Description, Price, FlowersComposition, Quantity, Available FROM {PrimaryDb}.dbo.Bouquets");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Bouquets OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Florists ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Florists (Id, Name, Surname, Experience, Specialty, IsAvailable)
                        SELECT Id, Name, Surname, Experience, Specialty, IsAvailable FROM {PrimaryDb}.dbo.Florists");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Florists OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Orders ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Orders (Id, OrderDate, TotalPrice, Status, SpecialRequirements, CustomerId, BouquetId, FloristId)
                        SELECT Id, OrderDate, TotalPrice, Status, SpecialRequirements, CustomerId, BouquetId, FloristId FROM {PrimaryDb}.dbo.Orders");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Orders OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Deliveries ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Deliveries (Id, OrderId, Address, DeliveryDate, DeliveryCost, CourierName, CourierPhone, Notes, Status)
                        SELECT Id, OrderId, Address, DeliveryDate, DeliveryCost, CourierName, CourierPhone, Notes, Status FROM {PrimaryDb}.dbo.Deliveries");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Deliveries OFF");

                    Console.WriteLine($"{DateTime.Now} Replica → UPDATE SUCCESS");
                    Console.WriteLine($"{DateTime.Now} Replication → SUCCESS");
                }
                catch (Exception ex)
                {
                    var errorMsg = ex.Message;
                    if (ex.InnerException != null)
                        errorMsg += " | INNER: " + ex.InnerException.Message;

                    Console.WriteLine($"{DateTime.Now} Replication → FAIL: {errorMsg}");
                }
            }
        }

        public void SyncFromReplicaToPrimary()
        {
            lock (_replicationLock)
            {
                Console.WriteLine($"{DateTime.Now} Synchronization → START (Replica → Primary)");
                try
                {
                    using var connection = new SqlConnection(primaryConnString);
                    connection.Open();

                    ExecuteSql(connection, "DELETE FROM Deliveries");
                    ExecuteSql(connection, "DELETE FROM Orders");
                    ExecuteSql(connection, "DELETE FROM Customers");
                    ExecuteSql(connection, "DELETE FROM Bouquets");
                    ExecuteSql(connection, "DELETE FROM Florists");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Customers ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Customers (Id, Name, Phone, Email, Address)
                        SELECT Id, Name, Phone, Email, Address FROM {ReplicaDb}.dbo.Customers");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Customers OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Bouquets ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Bouquets (Id, Name, Description, Price, FlowersComposition, Quantity, Available)
                        SELECT Id, Name, Description, Price, FlowersComposition, Quantity, Available FROM {ReplicaDb}.dbo.Bouquets");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Bouquets OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Florists ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Florists (Id, Name, Surname, Experience, Specialty, IsAvailable)
                        SELECT Id, Name, Surname, Experience, Specialty, IsAvailable FROM {ReplicaDb}.dbo.Florists");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Florists OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Orders ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Orders (Id, OrderDate, TotalPrice, Status, SpecialRequirements, CustomerId, BouquetId, FloristId)
                        SELECT Id, OrderDate, TotalPrice, Status, SpecialRequirements, CustomerId, BouquetId, FloristId FROM {ReplicaDb}.dbo.Orders");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Orders OFF");

                    ExecuteSql(connection, "SET IDENTITY_INSERT Deliveries ON");
                    ExecuteSql(connection, $@"
                        INSERT INTO Deliveries (Id, OrderId, Address, DeliveryDate, DeliveryCost, CourierName, CourierPhone, Notes, Status)
                        SELECT Id, OrderId, Address, DeliveryDate, DeliveryCost, CourierName, CourierPhone, Notes, Status FROM {ReplicaDb}.dbo.Deliveries");
                    ExecuteSql(connection, "SET IDENTITY_INSERT Deliveries OFF");

                    Console.WriteLine($"{DateTime.Now} Synchronization → SUCCESS");
                }
                catch (Exception ex)
                {
                    var errorMsg = ex.Message;
                    if (ex.InnerException != null)
                        errorMsg += " | INNER: " + ex.InnerException.Message;
                    Console.WriteLine($"{DateTime.Now} Synchronization → FAIL: {errorMsg}");
                }
            }
        }

        private void ExecuteSql(SqlConnection connection, string sql)
        {
            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }
    }
}
