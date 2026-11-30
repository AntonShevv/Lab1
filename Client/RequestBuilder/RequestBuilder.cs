using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Client
{

    public class TimeSyncResult
    {
        public DateTime RequestTime { get; set; }
        public DateTime ResponseTime { get; set; }
        public DateTime ServerTime { get; set; }
        public TimeSpan Rtt { get; set; }
        public TimeSpan NetworkDelay { get; set; }
        public TimeSpan Offset { get; set; }
        public int ArtificialDelayMs { get; set; }
    }

    public class RequestBuilder
    {
        private static HttpClient httpClient = new HttpClient();

        public async Task<(TimeSyncResult? result, string error)> RequestTime(
            string serverUrl, string clientId, DateTime clientLocalTime, int artificialDelayMs = 0)
        {
            try
            {
                DateTime requestTime = clientLocalTime;

                var requestData = new RequestData
                {
                    Operation = "GetTime",
                    Data = artificialDelayMs.ToString(),
                    ClientId = clientId,
                    ClientTime = requestTime.ToString("o")
                };

                string jsonRequest = JsonSerializer.Serialize(requestData);
                using var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync(serverUrl, content);

                DateTime responseTime = Client.GetLocalTime();

                if (!response.IsSuccessStatusCode)
                    return (null, $"Сервер вернул статус {response.StatusCode}");

                string responseBody = await response.Content.ReadAsStringAsync();

                using var doc = JsonDocument.Parse(responseBody);
                var root = doc.RootElement;

                if (root.TryGetProperty("Success", out var successProp) && !successProp.GetBoolean())
                {
                    string err = root.TryGetProperty("Error", out var errProp)
                        ? errProp.GetString() ?? "Неизвестная ошибка"
                        : "Неизвестная ошибка";
                    return (null, err);
                }

                if (!root.TryGetProperty("Result", out var resultProp))
                    return (null, "Ответ не содержит Result");

                string? resultStr = resultProp.GetString();
                if (string.IsNullOrEmpty(resultStr))
                    return (null, "Result пуст");

                using var innerDoc = JsonDocument.Parse(resultStr);
                if (!innerDoc.RootElement.TryGetProperty("ServerTime", out var stProp))
                    return (null, "Ответ не содержит ServerTime");

                string? serverTimeStr = stProp.GetString();
                if (!DateTime.TryParse(serverTimeStr, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out DateTime serverTime))
                    return (null, "Не удалось разобрать ServerTime");

                TimeSpan rtt = responseTime - requestTime;
                TimeSpan networkDelay = TimeSpan.FromTicks(rtt.Ticks / 2);
                DateTime clientAtServerTime = requestTime + networkDelay;
                TimeSpan offset = serverTime - clientAtServerTime;

                var result = new TimeSyncResult
                {
                    RequestTime = requestTime,
                    ResponseTime = responseTime,
                    ServerTime = serverTime,
                    Rtt = rtt,
                    NetworkDelay = networkDelay,
                    Offset = offset,
                    ArtificialDelayMs = artificialDelayMs
                };

                return (result, "");
            }
            catch (HttpRequestException ex)
            {
                return (null, $"Ошибка подключения: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                return (null, "Таймаут подключения к серверу");
            }
            catch (JsonException ex)
            {
                return (null, $"Ошибка разбора JSON: {ex.Message}");
            }
            catch (Exception ex)
            {
                return (null, $"Неожиданная ошибка: {ex.Message}");
            }
        }
        public async Task HandleRequest(string operation, string data, string serverUrl,
            string clientId, DateTime clientTime)
        {
            try
            {
                if (string.IsNullOrEmpty(serverUrl))
                {
                    Console.WriteLine("Ошибка: адрес сервера не указан");
                    return;
                }

                var requestData = new RequestData
                {
                    Operation = operation,
                    Data = data,
                    ClientId = clientId,
                    ClientTime = clientTime.ToString("o")
                };

                string jsonRequest = JsonSerializer.Serialize(requestData);

                using var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");

                HttpResponseMessage response;
                try
                {
                    response = await httpClient.PostAsync(serverUrl, content);
                }
                catch (HttpRequestException ex)
                {
                    Console.WriteLine($"Ошибка подключения к серверу: {ex.Message}");
                    return;
                }
                catch (TaskCanceledException ex)
                {
                    Console.WriteLine($"Ошибка: таймаут подключения к серверу");
                    Console.WriteLine($"Детали: {ex.Message}");
                    return;
                }

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"Ошибка: сервер вернул статус {response.StatusCode}");
                    return;
                }

                string responseBody = await response.Content.ReadAsStringAsync();

                ResponseData responseData;
                try
                {
                    responseData = JsonSerializer.Deserialize<ResponseData>(responseBody);
                }
                catch (JsonException)
                {
                    Console.WriteLine("Ошибка: некорректный формат ответа от сервера");
                    Console.WriteLine($"Ответ: {responseBody}");
                    return;
                }

                if (responseData != null && responseData.Success)
                {
                    Console.WriteLine($"Статус: успешно");
                    string formattedResult = FormatJson(responseData.Result);
                    Console.WriteLine($"Результат:\n{formattedResult}");
                }
                else
                {
                    Console.WriteLine($"Статус: ошибка");
                    Console.WriteLine($"Сообщение: {responseData?.Error ?? "Неизвестная ошибка"}");
                }
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"Ошибка подключения к серверу: {ex.Message}");
            }
            catch (JsonException ex)
            {
                Console.WriteLine($"Ошибка обработки ответа: {ex.Message}");
            }
            catch (TaskCanceledException ex)
            {
                Console.WriteLine($"Ошибка: превышено время ожидания ответа от сервера");
                Console.WriteLine($"Детали: {ex.Message}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Неожиданная ошибка: {ex.Message}");
                Console.WriteLine($"Тип ошибки: {ex.GetType().Name}");
            }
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
