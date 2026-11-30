using Server.Classes.Logger;
using Server.Consensus;
using Server.Configuration;
using Server.PubSub;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Server
{
    public class RequestHandler
    {
        private static Actions action = new Actions();
        public static event Action<Order> OrderCreated;
        public static event Action<Order> BouquetPrepared;
        public static event Action<Order> FloristAssigned;
        public static event Action<Order> DeliveryArranged;
        public RequestHandler()
        {
            OrderCreated += OnOrderCreated;
            BouquetPrepared += OnBouquetPrepared;
            FloristAssigned += OnFloristAssigned;
            DeliveryArranged += OnDeliveryArranged;
        }

        public async Task HandleRequest(HttpListenerRequest request, HttpListenerResponse response)
        {
            try
            {
                string requestBody;
                using (var reader = new StreamReader(request.InputStream, request.ContentEncoding))
                {
                    requestBody = await reader.ReadToEndAsync();
                }

                string formattedRequest = FormatJson(requestBody);
                Console.WriteLine($"Получен запрос: {request.Url}");
                Console.WriteLine($"Данные: {formattedRequest}");

                RequestData requestData;
                try
                {
                    requestData = JsonSerializer.Deserialize<RequestData>(requestBody);
                }
                catch (JsonException)
                {
                    SendError(response, "Некорректный формат JSON");
                    return;
                }

                if (requestData == null || string.IsNullOrEmpty(requestData.Operation))
                {
                    SendError(response, "Некорректный запрос. Отсутствует операция.");
                    return;
                }
                Logger.Log(requestData, "START");
                string result;
                try
                {
                    switch (requestData.Operation)
                    {
                        case "GetTime":
                            int delayMs = 0;
                            if (!string.IsNullOrEmpty(requestData.Data) && int.TryParse(requestData.Data, out int d))
                                delayMs = d;

                            result = action.GetTime(requestData, delayMs);
                            Logger.Log(requestData, "END");
                            break;
                        case "GetBouquets":
                            result = action.GetBouquets();
                            Logger.Log(requestData, "END");
                            break;
                        case "GetCustomers":
                            result = action.GetCustomers();
                            Logger.Log(requestData, "END");
                            break;
                        case "GetFlorists":
                            result = action.GetFlorists();
                            Logger.Log(requestData, "END");
                            break;
                        case "GetOrders":
                            result = action.GetOrders();
                            Logger.Log(requestData, "END");
                            break;
                        case "CreateOrder":
                            result = action.CreateOrder(requestData.Data ?? "", requestData);
                            Logger.Log(requestData, "END");
                            break;
                        case "CustomizeBouquet":
                            result = action.CustomizeBouquet(requestData.Data ?? "", requestData);
                            Logger.Log(requestData, "END");
                            break;
                        case "AssignFlorist":
                            result = action.AssignFlorist(requestData.Data ?? "", requestData);
                            Logger.Log(requestData, "END");
                            break;
                        case "ArrangeDelivery":
                            result = action.ArrangeDelivery(requestData.Data ?? "", requestData);
                            Logger.Log(requestData, "END");
                            break;

                        case "CreateOrderWithTransaction":
                            result = action.CreateOrderWithTransaction(
                                requestData.Data ?? "",
                                requestData,
                                simulateError: false);
                            Logger.Log(requestData, "END");
                            break;

                        case "CreateOrderWithTransactionWithError":
                            result = action.CreateOrderWithTransaction(
                                requestData.Data ?? "",
                                requestData,
                                simulateError: true);
                            Logger.Log(requestData, "END");
                            break;
                        case "KillPrimary":
                            Actions._replicationService.IsPrimaryAvailable = false;
                            Console.WriteLine($"{DateTime.Now} Primary → UNAVAILABLE");
                            result = JsonSerializer.Serialize(new { Message = "Primary отключён", PrimaryAvailable = false });
                            break;

                        case "RestorePrimary":
                            Actions._replicationService.IsPrimaryAvailable = true;
                            Console.WriteLine($"{DateTime.Now} Primary → RESTORING");
                            Actions._replicationService.SyncFromReplicaToPrimary();
                            result = JsonSerializer.Serialize(new { Message = "Primary восстановлен и синхронизирован", PrimaryAvailable = true });
                            break;

                        case "GetAppInfo":
                            result = JsonSerializer.Serialize(new
                            {
                                AppMode = ServerConfig.AppMode,
                                InstanceId = ServerConfig.InstanceId,
                                ServerPrefix = ServerConfig.ServerPrefix,
                                Environment = ServerConfig.AppMode == ServerConfig.DefaultAppMode ? "default" : "external"
                            });
                            Logger.Log(requestData, "END");
                            break;

                        case "GetReplicationStatus":
                            result = JsonSerializer.Serialize(new
                            {
                                Primary = Actions._replicationService.IsPrimaryAvailable ? "AVAILABLE" : "UNAVAILABLE",
                                Replica = Actions._replicationService.IsReplicaAvailable ? "AVAILABLE" : "UNAVAILABLE"
                            });
                            break;
                        case "GetPubSubStatus":
                            result = PubSubHost.GetStatus();
                            Logger.Log(requestData, "END");
                            break;

                        case "ToggleSubscriber":
                            result = PubSubHost.ToggleSubscriber(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "ToggleBroker":
                            result = PubSubHost.ToggleBroker(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "FailSubscriber":
                            result = PubSubHost.FailSubscriber(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "RegisterSubscriber":
                            result = PubSubHost.RegisterSubscriber(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "GetClusterStatus":
                            result = ClusterHost.GetStatus();
                            Logger.Log(requestData, "END");
                            break;

                        case "GetClusterJournal":
                            result = ClusterHost.GetJournal();
                            Logger.Log(requestData, "END");
                            break;

                        case "RunElection":
                            result = ClusterHost.RunElection();
                            Logger.Log(requestData, "END");
                            break;

                        case "CheckHeartbeats":
                            result = ClusterHost.CheckHeartbeats();
                            Logger.Log(requestData, "END");
                            break;

                        case "SimulateNodeFailure":
                            result = ClusterHost.SimulateFailure(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "RestoreNode":
                            result = ClusterHost.RestoreNode(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "ProposeValue":
                            result = ClusterHost.Propose(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        case "RunConsensusExperiment":
                            result = ClusterHost.RunExperiment(requestData.Data ?? "");
                            Logger.Log(requestData, "END");
                            break;

                        default:
                            SendError(response, $"Неизвестная операция: {requestData.Operation}");
                            return;
                    }
                }
                catch (Exception ex)
                {
                    SendError(response, $"Ошибка выполнения операции: {ex.Message}");
                    return;
                }

                string formattedResult = FormatJson(result);
                Console.WriteLine($"Ответ отправлен. Результат: {formattedResult}");

                var responseData = new ResponseData { Result = result, Success = true };
                SendResponse(response, responseData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка: {ex.Message}");
                SendError(response, $"Внутренняя ошибка сервера: {ex.Message}");
            }
            finally
            {
                response.Close();
            }
        }


        private void OnOrderCreated(Order order)
        {
            Console.WriteLine($"Событие OnOrderCreated");
            Console.WriteLine($"Букет: {order.Bouquet.Name}, сумма: {order.TotalPrice}");
        }

        private void OnBouquetPrepared(Order order)
        {
            Console.WriteLine($"Событие OnBouquetPrepared");
            Console.WriteLine($"Состав: {order.Bouquet.FlowersComposition}");
        }

        private void OnFloristAssigned(Order order)
        {
            Console.WriteLine($"Событие OnFloristAssigned");
            Console.WriteLine($"Флорист {order.Florist.Name} назначен на заказ {order.Id}");
        }

        private void OnDeliveryArranged(Order order)
        {
            Console.WriteLine($"Событие OnDeliveryArranged");
            Console.WriteLine($"Адрес: {order.Delivery.Address}, дата: {order.Delivery.DeliveryDate:dd.MM.yyyy HH:mm}");
        }

        private void SendResponse(HttpListenerResponse response, object data)
        {
            var json = JsonSerializer.Serialize(data);
            byte[] buffer = Encoding.UTF8.GetBytes(json);
            response.ContentType = "application/json";
            response.ContentLength64 = buffer.Length;
            response.OutputStream.Write(buffer, 0, buffer.Length);
        }

        private void SendError(HttpListenerResponse response, string message)
        {
            var errorData = new ResponseData { Success = false, Error = message };
            SendResponse(response, errorData);
        }

        private string FormatJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                return json;

            try
            {
                using var doc = JsonDocument.Parse(json);
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                return JsonSerializer.Serialize(doc.RootElement, options);
            }
            catch
            {
                return json;
            }
        }
    }
}

