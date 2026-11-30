using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Client
{
    public class Client
    {
        private static TimeSpan clockOffset = TimeSpan.Zero;
        private static TimeSpan syncOffset = TimeSpan.Zero;
        private static bool isSynchronized = false;
        private static string clientId = "";

        public static async Task Run()
        {
            string defaultServerUrl = Environment.GetEnvironmentVariable("SERVER_URL");
            if (string.IsNullOrWhiteSpace(defaultServerUrl))
                defaultServerUrl = "http://localhost:3000/";

            Console.Write($"Введите адрес сервера (Enter = {defaultServerUrl}): ");
            string serverUrl = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(serverUrl))
                serverUrl = defaultServerUrl;

            Console.Write("Введите имя клиента: ");
            clientId = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(clientId))
                clientId = "Client_" + Guid.NewGuid().ToString("N").Substring(0, 6);

            Console.Write("Введите смещение часов клиента (например 7 или -5, Enter = 0): ");
            string offsetStr = Console.ReadLine() ?? "";
            if (int.TryParse(offsetStr, out int offsetSeconds))
                clockOffset = TimeSpan.FromSeconds(offsetSeconds);
            else
                clockOffset = TimeSpan.Zero;

            RequestBuilder requestBuilder = new RequestBuilder();


            while (true)
            {
                Console.WriteLine("\n1 - Создать заказ");
                Console.WriteLine("2 - Изменить букет");
                Console.WriteLine("3 - Назначить флориста");
                Console.WriteLine("4 - Организовать доставку");
                Console.WriteLine("5 - Просмотр букетов");
                Console.WriteLine("6 - Просмотр заказов");
                Console.WriteLine("7 - Просмотр клиентов");
                Console.WriteLine("8 - Просмотр флористов");
                Console.WriteLine("9 - Получить время сервера");
                Console.WriteLine("10 - Синхронизировать время (без задержки)");
                Console.WriteLine("11 - Синхронизировать время с искусственной задержкой");
                Console.WriteLine("12 - Сравнить время до/после");
                Console.WriteLine("13 - Создать заказ с транзакцией");
                Console.WriteLine("14 - Создать заказ с транзакцией с искуственной ошибкой");
                Console.WriteLine("15 - Состояние экземпляров (Primary/Replica)");
                Console.WriteLine("16 - Симулировать отказ Primary");
                Console.WriteLine("17 - Восстановить Primary и синхронизировать");
                Console.WriteLine("18 - Состояние Pub/Sub (брокеры, подписчики, очередь, журнал)");
                Console.WriteLine("19 - Отключить/включить Subscriber");
                Console.WriteLine("20 - Отключить/включить Broker");
                Console.WriteLine("21 - Смоделировать сбой обработки Subscriber");
                Console.WriteLine("22 - Зарегистрировать нового Subscriber (без изменения Publisher)");
                Console.WriteLine("23 - Состояние кластера узлов (лидер, роли, большинство)");
                Console.WriteLine("24 - Провести выборы лидера");
                Console.WriteLine("25 - Heartbeat-проверка узлов и обнаружение отказа");
                Console.WriteLine("26 - Смоделировать отказ узла");
                Console.WriteLine("27 - Восстановить узел");
                Console.WriteLine("28 - Предложить значение и провести голосование (консенсус)");
                Console.WriteLine("29 - Эксперимент с отказами (1-4)");
                Console.WriteLine("30 - Журнал работы узлов");
                Console.WriteLine("31 - Информация о приложении (APP_MODE, экземпляр)");
                Console.WriteLine("0 - Выход");
                Console.Write("Выберите операцию: ");

                string choice = Console.ReadLine() ?? "";
                if (choice == "0") { Console.WriteLine("exit"); break; }

                switch (choice)
                {
                    case "1": await CreateOrder(requestBuilder, serverUrl, clientId); break;
                    case "2": await CustomizeBouquet(requestBuilder, serverUrl, clientId); break;
                    case "3": await AssignFlorist(requestBuilder, serverUrl, clientId); break;
                    case "4": await ArrangeDelivery(requestBuilder, serverUrl, clientId); break;
                    case "5": await requestBuilder.HandleRequest("GetBouquets", "", serverUrl, clientId, GetCorrectedTime()); break;
                    case "6": await requestBuilder.HandleRequest("GetOrders", "", serverUrl, clientId, GetCorrectedTime()); break;
                    case "7": await requestBuilder.HandleRequest("GetCustomers", "", serverUrl, clientId, GetCorrectedTime()); break;
                    case "8": await requestBuilder.HandleRequest("GetFlorists", "", serverUrl, clientId, GetCorrectedTime()); break;
                    case "9": await ShowTimeComparison(requestBuilder, serverUrl, "текущее сравнение"); break;
                    case "10":
                        await SynchronizeTime(requestBuilder, serverUrl, artificialDelayMs: 0);
                        break;
                    case "11":
                        Console.Write("Введите искусственную задержку в мс (например 2000): ");
                        if (int.TryParse(Console.ReadLine(), out int delay))
                            await SynchronizeTime(requestBuilder, serverUrl, artificialDelayMs: delay);
                        else
                            Console.WriteLine("Некорректная задержка");
                        break;
                    case "12":
                        await CompareBeforeAfter(requestBuilder, serverUrl);
                        break;

                    case "13":
                        await CreateOrderVariant(requestBuilder, serverUrl, clientId,
                            "CreateOrderWithTransaction", withError: false);
                        break;

                    case "14":
                        await CreateOrderVariant(requestBuilder, serverUrl, clientId,
                            "CreateOrderWithTransactionWithError", withError: true);
                        break;
                    case "15":
                        await requestBuilder.HandleRequest("GetReplicationStatus", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "16":
                        await requestBuilder.HandleRequest("KillPrimary", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "17":
                        await requestBuilder.HandleRequest("RestorePrimary", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "18":
                        await requestBuilder.HandleRequest("GetPubSubStatus", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "19": await ToggleSubscriber(requestBuilder, serverUrl, clientId); break;
                    case "20": await ToggleBroker(requestBuilder, serverUrl, clientId); break;
                    case "21": await SimulateSubscriberFailure(requestBuilder, serverUrl, clientId); break;
                    case "22": await RegisterSubscriber(requestBuilder, serverUrl, clientId); break;
                    case "23":
                        await requestBuilder.HandleRequest("GetClusterStatus", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "24":
                        await requestBuilder.HandleRequest("RunElection", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "25":
                        await requestBuilder.HandleRequest("CheckHeartbeats", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "26": await FailNode(requestBuilder, serverUrl, clientId); break;
                    case "27": await RestoreNode(requestBuilder, serverUrl, clientId); break;
                    case "28": await ProposeValue(requestBuilder, serverUrl, clientId); break;
                    case "29": await RunExperiment(requestBuilder, serverUrl, clientId); break;
                    case "30":
                        await requestBuilder.HandleRequest("GetClusterJournal", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    case "31":
                        await requestBuilder.HandleRequest("GetAppInfo", "", serverUrl, clientId, GetCorrectedTime());
                        break;
                    default: Console.WriteLine("Неверный выбор"); break;
                }
            }
        }

        private static async Task ToggleSubscriber(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Имя Subscriber (Logger / FloristService / NotificationService / AnalyticsService): ");
            string name = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(name))
            {
                Console.WriteLine("Ошибка: имя Subscriber не указано");
                return;
            }

            await requestBuilder.HandleRequest("ToggleSubscriber", name, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task ToggleBroker(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Имя Broker (Broker-1 / Broker-2): ");
            string name = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(name))
            {
                Console.WriteLine("Ошибка: имя Broker не указано");
                return;
            }

            await requestBuilder.HandleRequest("ToggleBroker", name, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task RegisterSubscriber(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Имя нового Subscriber (например MetricsService): ");
            string name = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(name))
            {
                Console.WriteLine("Ошибка: имя Subscriber не указано");
                return;
            }

            Console.Write("Типы событий (all или через запятую: OrderCreated,BouquetPrepared,FloristAssigned,DeliveryArranged): ");
            string types = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(types))
                types = "all";

            Console.Write("Задержка обработки, мс (Enter = 1000): ");
            string delayStr = (Console.ReadLine() ?? "").Trim();
            int delay = 1000;
            if (delayStr.Length > 0 && !int.TryParse(delayStr, out delay))
            {
                Console.WriteLine("Ошибка: задержка должна быть числом");
                return;
            }

            await requestBuilder.HandleRequest("RegisterSubscriber", $"{name};{types};{delay}", serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task SimulateSubscriberFailure(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Имя Subscriber: ");
            string name = (Console.ReadLine() ?? "").Trim();

            Console.Write("Сколько следующих обработок завершить ошибкой (например 2): ");
            if (!int.TryParse(Console.ReadLine(), out int attempts) || attempts <= 0)
            {
                Console.WriteLine("Ошибка: количество сбоев должно быть положительным числом");
                return;
            }

            if (string.IsNullOrEmpty(name))
            {
                Console.WriteLine("Ошибка: имя Subscriber не указано");
                return;
            }

            await requestBuilder.HandleRequest($"FailSubscriber", $"{name};{attempts}", serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task FailNode(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("ID узла для отказа (например 5 или 4,5): ");
            string nodes = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(nodes))
            {
                Console.WriteLine("Ошибка: ID узла не указан");
                return;
            }

            await requestBuilder.HandleRequest("SimulateNodeFailure", nodes, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task RestoreNode(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("ID узла для восстановления (например 5 или 4,5): ");
            string nodes = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(nodes))
            {
                Console.WriteLine("Ошибка: ID узла не указан");
                return;
            }

            await requestBuilder.HandleRequest("RestoreNode", nodes, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task ProposeValue(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Предлагаемое значение (Enter = OrderStatus=Confirmed): ");
            string value = (Console.ReadLine() ?? "").Trim();
            if (string.IsNullOrEmpty(value))
                value = "OrderStatus=Confirmed";

            await requestBuilder.HandleRequest("ProposeValue", value, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task RunExperiment(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.Write("Номер эксперимента (1 - все доступны, 2 - один отказ, 3 - два отказа, 4 - три отказа): ");
            string scenario = (Console.ReadLine() ?? "").Trim();

            if (!int.TryParse(scenario, out int number) || number < 1 || number > 4)
            {
                Console.WriteLine("Ошибка: номер эксперимента должен быть от 1 до 4");
                return;
            }

            await requestBuilder.HandleRequest("RunConsensusExperiment", number.ToString(), serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task CreateOrderVariant(RequestBuilder requestBuilder,
            string serverUrl, string clientId, string operation, bool withError)
        {
            Console.WriteLine("ID клиента: ");
            string customerIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(customerIdStr, out int customerId))
            {
                Console.WriteLine("Ошибка: ID клиента должен быть числом");
                return;
            }

            Console.WriteLine("ID букета: ");
            string bouquetIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(bouquetIdStr, out int bouquetId))
            {
                Console.WriteLine("Ошибка: ID букета должен быть числом");
                return;
            }

            Console.Write("Особые пожелания: ");
            string requirements = Console.ReadLine() ?? "";

            var data = new
            {
                CustomerId = customerId,
                BouquetId = bouquetId,
                SpecialRequirements = requirements
            };

            string jsonData = JsonSerializer.Serialize(data);

            await requestBuilder.HandleRequest(operation, jsonData, serverUrl, clientId, GetCorrectedTime());
        }
        public static DateTime GetLocalTime()
        {
            return DateTime.Now + clockOffset;
        }

        public static DateTime GetCorrectedTime()
        {
            return isSynchronized ? GetLocalTime() + syncOffset : GetLocalTime();
        }

        private static string FormatSeconds(TimeSpan ts)
        {
            return $"{ts.TotalSeconds:+0.000;-0.000;0.000}";
        }
        private static async Task SynchronizeTime(RequestBuilder requestBuilder,
            string serverUrl, int artificialDelayMs)
        {
            DateTime clientBefore = GetLocalTime();

            var (result, error) = await requestBuilder.RequestTime(
                serverUrl, clientId, clientBefore, artificialDelayMs);

            if (result == null)
            {
                Console.WriteLine($"Ошибка синхронизации: {error}");
                return;
            }

            Console.WriteLine($"Client > Server: {result.RequestTime:HH:mm:ss.fff}");
            Console.WriteLine($"Server time:     {result.ServerTime:HH:mm:ss.fff}");
            Console.WriteLine($"Server > Client: {result.ResponseTime:HH:mm:ss.fff}");
            Console.WriteLine($"RTT {result.Rtt.TotalMilliseconds:F0} мс");
            Console.WriteLine($"Network delay {result.NetworkDelay.TotalMilliseconds:F0} мс");
            Console.WriteLine($"Offset = {FormatSeconds(result.Offset)} сек");

            syncOffset = result.Offset;
            isSynchronized = true;

            Console.WriteLine($"Исправленное время: {GetCorrectedTime():HH:mm:ss.fff}");
            Console.WriteLine($"Server time: {result.ServerTime:HH:mm:ss.fff}");
        }

        private static async Task ShowTimeComparison(RequestBuilder requestBuilder,
            string serverUrl, string label)
        {
            DateTime clientBefore = GetLocalTime();
            var (result, error) = await requestBuilder.RequestTime(
                serverUrl, clientId, clientBefore, 0);

            if (result == null)
            {
                Console.WriteLine($"Ошибка: {error}");
                return;
            }

            TimeSpan rawDiff = result.ServerTime - result.RequestTime;
            Console.WriteLine("Server time:");
            Console.WriteLine($"{result.ServerTime:HH:mm:ss}");
            Console.WriteLine();
            Console.WriteLine("Client local time:");
            Console.WriteLine($"{result.RequestTime:HH:mm:ss}");

            if (isSynchronized)
            {
                Console.WriteLine();
                Console.WriteLine("Исправленное время клиента:");
                Console.WriteLine($"{GetCorrectedTime():HH:mm:ss}");

                TimeSpan correctedDiff = result.ServerTime - GetCorrectedTime();
                Console.WriteLine();
                Console.WriteLine($"Разница:       {FormatSeconds(rawDiff)} сек");
                Console.WriteLine($"Исправленная разница:   {FormatSeconds(correctedDiff)} сек");
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine($"Разница: {FormatSeconds(rawDiff)} сек");
            }

            Console.WriteLine($"RTT: {result.Rtt.TotalMilliseconds:F0} мс");
        }


        private static async Task CompareBeforeAfter(RequestBuilder requestBuilder, string serverUrl)
        {
            bool wasSync = isSynchronized;
            TimeSpan savedOffset = syncOffset;
            isSynchronized = false;

            Console.WriteLine("\nДо cинхронизации");
            await ShowTimeComparison(requestBuilder, serverUrl, "до");

            Console.WriteLine("\nСинхронизация");
            await SynchronizeTime(requestBuilder, serverUrl, 0);

            Console.WriteLine("\nПосле синхронизации");
            await ShowTimeComparison(requestBuilder, serverUrl, "после");
        }

        private static async Task CreateOrder(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.WriteLine("ID клиента: ");
            string customerIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(customerIdStr, out int customerId))
            {
                Console.WriteLine("Ошибка: ID клиента должен быть числом");
                return;
            }

            Console.WriteLine("ID букета: ");
            string bouquetIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(bouquetIdStr, out int bouquetId))
            {
                Console.WriteLine("Ошибка: ID букета должен быть числом");
                return;
            }

            Console.Write("Особые пожелания: ");
            string requirements = Console.ReadLine() ?? "";

            var data = new
            {
                CustomerId = customerId,
                BouquetId = bouquetId,
                SpecialRequirements = requirements,
                ClientTime = GetCorrectedTime()
            };

            string jsonData = JsonSerializer.Serialize(data);
            await requestBuilder.HandleRequest("CreateOrder", jsonData, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task CustomizeBouquet(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.WriteLine("ID заказа: ");
            string orderIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(orderIdStr, out int orderId))
            {
                Console.WriteLine("Ошибка: ID заказа должен быть числом");
                return;
            }

            Console.WriteLine("Что добавить ещё в букет?(например розы)");
            string customization = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(customization))
            {
                Console.WriteLine("Ошибка: Укажите что добавить в букет");
                return;
            }

            Console.WriteLine("Дополнительная стоимость: ");
            string priceStr = Console.ReadLine() ?? "";
            if (!decimal.TryParse(priceStr, out decimal price) || price < 0)
            {
                Console.WriteLine("Ошибка: Дополнительная стоимость должна быть положительным числом");
                return;
            }

            var data = new
            {
                OrderId = orderId,
                Customization = customization,
                AdditionalPrice = price,
                ClientTime = GetCorrectedTime()
            };

            string jsonData = JsonSerializer.Serialize(data);
            await requestBuilder.HandleRequest("CustomizeBouquet", jsonData, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task AssignFlorist(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.WriteLine("ID заказа: ");
            string orderIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(orderIdStr, out int orderId))
            {
                Console.WriteLine("Ошибка: ID заказа должен быть числом");
                return;
            }

            Console.WriteLine("ID флориста: ");
            string floristIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(floristIdStr, out int floristId))
            {
                Console.WriteLine("Ошибка: ID флориста должен быть числом");
                return;
            }

            var data = new
            {
                OrderId = orderId,
                FloristId = floristId,
                ClientTime = GetCorrectedTime()
            };

            string jsonData = JsonSerializer.Serialize(data);
            await requestBuilder.HandleRequest("AssignFlorist", jsonData, serverUrl, clientId, GetCorrectedTime());
        }

        private static async Task ArrangeDelivery(RequestBuilder requestBuilder, string serverUrl, string clientId)
        {
            Console.WriteLine("ID заказа: ");
            string orderIdStr = Console.ReadLine() ?? "";
            if (!int.TryParse(orderIdStr, out int orderId))
            {
                Console.WriteLine("Ошибка: ID заказа должен быть числом");
                return;
            }

            Console.WriteLine("Адрес доставки: ");
            string address = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(address))
            {
                Console.WriteLine("Ошибка: Адрес доставки не может быть пустым");
                return;
            }

            Console.WriteLine("Дата доставки (ГГГГ-ММ-ДД ЧЧ:ММ): ");
            string dateStr = Console.ReadLine() ?? "";
            if (!DateTime.TryParse(dateStr, out DateTime deliveryDate))
            {
                Console.WriteLine("Ошибка: Неверный формат даты. Используйте ГГГГ-ММ-ДД ЧЧ:ММ");
                return;
            }

            Console.WriteLine("Имя курьера: ");
            string courierName = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(courierName))
            {
                Console.WriteLine("Ошибка: Имя курьера не может быть пустым");
                return;
            }

            Console.WriteLine("Телефон курьера: ");
            string courierPhone = Console.ReadLine() ?? "";
            if (string.IsNullOrEmpty(courierPhone))
            {
                Console.WriteLine("Ошибка: Телефон курьера не может быть пустым");
                return;
            }

            Console.WriteLine("Примечания: ");
            string notes = Console.ReadLine() ?? "";

            var data = new
            {
                OrderId = orderId,
                Address = address,
                DeliveryDate = deliveryDate,
                CourierName = courierName,
                CourierPhone = courierPhone,
                Notes = notes,
                ClientTime = GetCorrectedTime()
            };

            string jsonData = JsonSerializer.Serialize(data);
            await requestBuilder.HandleRequest("ArrangeDelivery", jsonData, serverUrl, clientId, GetCorrectedTime());
        }
    }
}
