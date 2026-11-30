using Server.Configuration;
using Server.Consensus;
using Server.PubSub;
using System.Net;
namespace Server
{
    public class Server
    {
        private static HttpListener server = new HttpListener();

        public static async Task StartServer()
        {
            PubSubHost.Initialize();
            ClusterHost.Initialize();

            Console.WriteLine($"[CONFIG] Префикс сервера: {ServerConfig.ServerPrefix}");
            Console.WriteLine($"[CONFIG] Primary: {ServerConfig.PrimaryDatabaseName}, Replica: {ServerConfig.ReplicaDatabaseName}");
            Console.WriteLine($"[CONFIG] APP_MODE: {ServerConfig.AppMode} (ЛР №9: ConfigMap → переменная окружения)");
            Console.WriteLine($"[CONFIG] Экземпляр: {ServerConfig.InstanceId}");

            await InitializeDatabase();

            server.Prefixes.Add(ServerConfig.ServerPrefix);

            try
            {
                server.Start();
            }
            catch (HttpListenerException ex)
            {
                Console.WriteLine($"[START] Не удалось запустить сервер на {ServerConfig.ServerPrefix}: {ex.Message}");
                Console.WriteLine("[START] Проверьте, что порт не занят и префикс корректен (в контейнере нужен http://+:3000/).");
                return;
            }

            Console.WriteLine($"Сервер запущен ({ServerConfig.InstanceId}, режим {ServerConfig.AppMode}). Ожидание подключений...");

            while (true)
            {
                try
                {
                    var context = await server.GetContextAsync();
                    var request = context.Request;
                    var response = context.Response;
                    RequestHandler requestHandler = new RequestHandler();
                    _ = Task.Run(() => requestHandler.HandleRequest(request,response));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Ошибка: {ex.Message}");
                }
            }
        }

        private static async Task InitializeDatabase()
        {
            int attempts = ServerConfig.DbRetryCount;
            int delaySeconds = ServerConfig.DbRetryDelaySeconds;

            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    DbInitializer.Initialize();
                    Console.WriteLine($"[DB] База данных готова (попытка {attempt}/{attempts}).");
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DB] Попытка {attempt}/{attempts}: база данных недоступна: {ex.Message}");

                    if (attempt < attempts)
                        await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
                }
            }

            Console.WriteLine("[DB] База данных недоступна после всех попыток. Сервер продолжает работу,");
            Console.WriteLine("[DB] запросы к данным будут возвращать сообщение об ошибке.");
        }

    }
}
