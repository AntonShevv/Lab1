using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Server.Configuration;
using Xunit;

namespace Tests
{
    public class ConfigurationTests
    {
        public List<(string Name, Func<Task> Run)> GetAll()
        {
            return new List<(string, Func<Task>)>
            {
                ("Конфигурация: значения по умолчанию без переменных окружения", (Func<Task>)DefaultsWithoutEnvironment),
                ("Конфигурация: префикс сервера из переменной окружения", (Func<Task>)ServerPrefixFromEnvironment),
                ("Конфигурация: строка подключения Primary из переменной окружения", (Func<Task>)PrimaryConnectionFromEnvironment),
                ("Конфигурация: строка подключения Replica из переменной окружения", (Func<Task>)ReplicaConnectionFromEnvironment),
                ("Конфигурация: имя БД извлекается из строки подключения", (Func<Task>)DatabaseNameParsing),
                ("Конфигурация: параметры ожидания БД из переменных окружения", (Func<Task>)RetrySettingsFromEnvironment),
                ("Конфигурация: некорректные значения заменяются значениями по умолчанию", (Func<Task>)InvalidValuesFallBack),
                ("Конфигурация: имя БД экранируется для SQL-запроса", (Func<Task>)DatabaseNameQuoting),
                ("ЛР №9: APP_MODE по умолчанию без ConfigMap", (Func<Task>)AppModeDefault),
                ("ЛР №9: APP_MODE передаётся через переменную окружения", (Func<Task>)AppModeFromEnvironment),
                ("ЛР №9: пустой APP_MODE заменяется значением по умолчанию", (Func<Task>)AppModeEmptyFallsBack),
                ("ЛР №9: идентификатор экземпляра — имя Pod из HOSTNAME", (Func<Task>)InstanceIdFromHostname)
            };
        }

        private static void WithEnvironment(Action<string?> action, params (string Name, string? Value)[] variables)
        {
            var saved = new List<(string Name, string? Value)>();

            foreach (var (name, value) in variables)
            {
                saved.Add((name, Environment.GetEnvironmentVariable(name)));
                Environment.SetEnvironmentVariable(name, value);
            }

            try
            {
                action(string.Join(",", variables.Length));
            }
            finally
            {
                foreach (var (name, value) in saved)
                    Environment.SetEnvironmentVariable(name, value);
            }
        }

        private static void ClearConfigurationVariables()
        {
            Environment.SetEnvironmentVariable(ServerConfig.ServerPrefixVariable, null);
            Environment.SetEnvironmentVariable(ServerConfig.PrimaryConnectionStringVariable, null);
            Environment.SetEnvironmentVariable(ServerConfig.ReplicaConnectionStringVariable, null);
            Environment.SetEnvironmentVariable(ServerConfig.DbRetryCountVariable, null);
            Environment.SetEnvironmentVariable(ServerConfig.DbRetryDelaySecondsVariable, null);
            Environment.SetEnvironmentVariable(ServerConfig.AppModeVariable, null);
        }


        [Fact]
        public Task DefaultsWithoutEnvironment()
        {
            var saved = new Dictionary<string, string?>();
            foreach (var name in new[]
                     {
                         ServerConfig.ServerPrefixVariable,
                         ServerConfig.PrimaryConnectionStringVariable,
                         ServerConfig.ReplicaConnectionStringVariable,
                         ServerConfig.DbRetryCountVariable,
                         ServerConfig.DbRetryDelaySecondsVariable,
                         ServerConfig.AppModeVariable
                     })
                saved[name] = Environment.GetEnvironmentVariable(name);

            try
            {
                ClearConfigurationVariables();

                Assert.Equal(ServerConfig.DefaultServerPrefix, ServerConfig.ServerPrefix);
                Assert.Equal(ServerConfig.DefaultPrimaryConnectionString, ServerConfig.PrimaryConnectionString);
                Assert.Equal(ServerConfig.DefaultReplicaConnectionString, ServerConfig.ReplicaConnectionString);
                Assert.Equal(20, ServerConfig.DbRetryCount);
                Assert.Equal(3, ServerConfig.DbRetryDelaySeconds);
                Assert.Equal("FlowerShop", ServerConfig.PrimaryDatabaseName);
                Assert.Equal("FlowerShop_Replica", ServerConfig.ReplicaDatabaseName);
                Assert.Equal(ServerConfig.DefaultAppMode, ServerConfig.AppMode);
            }
            finally
            {
                foreach (var (name, value) in saved)
                    Environment.SetEnvironmentVariable(name, value);
            }

            return Task.CompletedTask;
        }

        [Fact]
        public Task ServerPrefixFromEnvironment()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal("http://+:3000/", ServerConfig.ServerPrefix);
            }, (ServerConfig.ServerPrefixVariable, "http://+:3000/"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task PrimaryConnectionFromEnvironment()
        {
            const string connectionString =
                "Server=db,1433;Database=FlowerShop;User Id=sa;Password=Secret123;TrustServerCertificate=True;Encrypt=False;";

            WithEnvironment(_ =>
            {
                Assert.Equal(connectionString, ServerConfig.PrimaryConnectionString);
                Assert.Equal("FlowerShop", ServerConfig.PrimaryDatabaseName);
            }, (ServerConfig.PrimaryConnectionStringVariable, connectionString));

            return Task.CompletedTask;
        }

        [Fact]
        public Task ReplicaConnectionFromEnvironment()
        {
            const string connectionString =
                "Server=db,1433;Database=FlowerShop_Replica;User Id=sa;Password=Secret123;TrustServerCertificate=True;Encrypt=False;";

            WithEnvironment(_ =>
            {
                Assert.Equal(connectionString, ServerConfig.ReplicaConnectionString);
                Assert.Equal("FlowerShop_Replica", ServerConfig.ReplicaDatabaseName);
            }, (ServerConfig.ReplicaConnectionStringVariable, connectionString));

            return Task.CompletedTask;
        }

        [Fact]
        public Task DatabaseNameParsing()
        {
            Assert.Equal("FlowerShop", ServerConfig.DatabaseName(
                "Server=db,1433;Database=FlowerShop;User Id=sa;Password=Secret123;"));
            Assert.Equal("FlowerShop_Replica", ServerConfig.DatabaseName(
                "Server=db;Initial Catalog=FlowerShop_Replica;User Id=sa;Password=Secret123;"));

            Assert.Throws<ArgumentException>(() => ServerConfig.DatabaseName("   "));

            return Task.CompletedTask;
        }

        [Fact]
        public Task RetrySettingsFromEnvironment()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal(5, ServerConfig.DbRetryCount);
                Assert.Equal(1, ServerConfig.DbRetryDelaySeconds);
            },
                (ServerConfig.DbRetryCountVariable, "5"),
                (ServerConfig.DbRetryDelaySecondsVariable, "1"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task InvalidValuesFallBack()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal(20, ServerConfig.DbRetryCount);
                Assert.Equal(3, ServerConfig.DbRetryDelaySeconds);

                Assert.Equal(ServerConfig.DefaultServerPrefix, ServerConfig.ServerPrefix);
                Assert.Equal(ServerConfig.DefaultPrimaryConnectionString, ServerConfig.PrimaryConnectionString);
            },
                (ServerConfig.DbRetryCountVariable, "много"),
                (ServerConfig.DbRetryDelaySecondsVariable, "-1"),
                (ServerConfig.ServerPrefixVariable, "   "),
                (ServerConfig.PrimaryConnectionStringVariable, ""));

            return Task.CompletedTask;
        }

        [Fact]
        public Task DatabaseNameQuoting()
        {
            Assert.Equal("[FlowerShop]", ServerConfig.QuoteDatabaseName("FlowerShop"));
            Assert.Equal("[FlowerShop_Replica]", ServerConfig.QuoteDatabaseName("FlowerShop_Replica"));
            Assert.Equal("[Flower]]Shop]", ServerConfig.QuoteDatabaseName("Flower]Shop"));

            return Task.CompletedTask;
        }


        [Fact]
        public Task AppModeDefault()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal("default", ServerConfig.AppMode);
            }, (ServerConfig.AppModeVariable, null));

            return Task.CompletedTask;
        }

        [Fact]
        public Task AppModeFromEnvironment()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal("kubernetes", ServerConfig.AppMode);
            }, (ServerConfig.AppModeVariable, "kubernetes"));

            return Task.CompletedTask;
        }

        [Fact]
        public Task AppModeEmptyFallsBack()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal(ServerConfig.DefaultAppMode, ServerConfig.AppMode);
            }, (ServerConfig.AppModeVariable, "   "));

            return Task.CompletedTask;
        }

        [Fact]
        public Task InstanceIdFromHostname()
        {
            WithEnvironment(_ =>
            {
                Assert.Equal("flowershop-server-7d9c8f-abcde", ServerConfig.InstanceId);
            }, (ServerConfig.HostnameVariable, "flowershop-server-7d9c8f-abcde"));

            WithEnvironment(_ =>
            {
                Assert.False(string.IsNullOrWhiteSpace(ServerConfig.InstanceId));
            }, (ServerConfig.HostnameVariable, null));

            return Task.CompletedTask;
        }
    }
}
