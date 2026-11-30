using System;
using Microsoft.Data.SqlClient;

namespace Server.Configuration
{

    public static class ServerConfig
    {
        public const string PrimaryConnectionStringVariable = "PRIMARY_CONNECTION_STRING";
        public const string ReplicaConnectionStringVariable = "REPLICA_CONNECTION_STRING";
        public const string ServerPrefixVariable = "SERVER_PREFIX";
        public const string DbRetryCountVariable = "DB_RETRY_COUNT";
        public const string DbRetryDelaySecondsVariable = "DB_RETRY_DELAY_SECONDS";

        public const string AppModeVariable = "APP_MODE";

        public const string HostnameVariable = "HOSTNAME";

        public const string DefaultAppMode = "default";

        public const string DefaultPrimaryConnectionString =
            @"Server=DESKTOP-QO6K9KT\MSSQLSERVER01;Database=FlowerShop;User Id=student;Password=fitfit;TrustServerCertificate=True;";

        public const string DefaultReplicaConnectionString =
            @"Server=DESKTOP-QO6K9KT\MSSQLSERVER01;Database=FlowerShop_Replica;User Id=student;Password=fitfit;TrustServerCertificate=True;";

        public const string DefaultServerPrefix = "http://localhost:3000/";

        public static string PrimaryConnectionString =>
            ReadString(PrimaryConnectionStringVariable, DefaultPrimaryConnectionString);

        public static string ReplicaConnectionString =>
            ReadString(ReplicaConnectionStringVariable, DefaultReplicaConnectionString);


        public static string ServerPrefix =>
            ReadString(ServerPrefixVariable, DefaultServerPrefix);

        public static string AppMode =>
            ReadString(AppModeVariable, DefaultAppMode);

        public static string InstanceId
        {
            get
            {
                var hostname = Environment.GetEnvironmentVariable(HostnameVariable);
                return string.IsNullOrWhiteSpace(hostname) ? Environment.MachineName : hostname.Trim();
            }
        }

        public static int DbRetryCount => ReadInt(DbRetryCountVariable, 20, 1);

        public static int DbRetryDelaySeconds => ReadInt(DbRetryDelaySecondsVariable, 3, 0);

        public static string DatabaseName(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("Строка подключения не задана", nameof(connectionString));

            return new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        }

        public static string PrimaryDatabaseName => DatabaseName(PrimaryConnectionString);

        public static string ReplicaDatabaseName => DatabaseName(ReplicaConnectionString);

        public static string QuoteDatabaseName(string databaseName) =>
            "[" + (databaseName ?? string.Empty).Replace("]", "]]") + "]";

        private static string ReadString(string name, string fallback)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static int ReadInt(string name, int fallback, int minimum)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            return int.TryParse(raw, out var value) && value >= minimum ? value : fallback;
        }
    }
}
