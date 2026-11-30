using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Tests
{
    public class FlowerShopTests : IDisposable
    {
        private readonly HttpClient _client;
        private readonly string _serverUrl = "http://localhost:3000/";
        private bool _disposed;

        public FlowerShopTests()
        {
            _client = new HttpClient();
            _client.Timeout = TimeSpan.FromSeconds(60);
        }

        [Fact]
        public async Task Test1()
        {
            if (!await IsServerRunning())
                throw new Exception("Сервер не запущен. Запустите сервер перед выполнением тестов.");

            var requestData = new { Operation = "GetBouquets", Data = "",ClientId = "Test"};
            string jsonRequest = JsonSerializer.Serialize(requestData);
            using var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");

            var stopwatch = Stopwatch.StartNew();
            var response = await _client.PostAsync(_serverUrl, content);
            stopwatch.Stop();

            string responseBody = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<ResponseData>(responseBody);

            Assert.NotNull(result);
            Assert.True(result.Success, $"Запрос не выполнен: {result.Error}");
            Assert.NotNull(result.Result);

            var bouquets = JsonSerializer.Deserialize<List<Bouquet>>(result.Result);
            Assert.NotNull(bouquets);
            Assert.NotEmpty(bouquets);

            Console.WriteLine($"Получено букетов: {bouquets.Count}");
            foreach (var b in bouquets)
            {
                Assert.True(b.Id > 0);
                Assert.NotNull(b.Name);
                Assert.True(b.Price >= 0);
            }
        }

        [Fact]
        public async Task Test2()
        {
            if (!await IsServerRunning())
                throw new Exception("Сервер не запущен. Запустите сервер перед выполнением тестов.");

            using var client1 = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var client2 = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

            var requestData = new { Operation = "GetBouquets", Data = "", ClientId = "Test" };
            string jsonRequest = JsonSerializer.Serialize(requestData);

            using var content1 = new StringContent(jsonRequest, Encoding.UTF8, "application/json");
            var sw1 = Stopwatch.StartNew();
            var task1 = client1.PostAsync(_serverUrl, content1);

            await Task.Delay(100);

            using var content2 = new StringContent(jsonRequest, Encoding.UTF8, "application/json");
            var sw2 = Stopwatch.StartNew();
            var task2 = client2.PostAsync(_serverUrl, content2);

            var responses = await Task.WhenAll(task1, task2);
            sw1.Stop();
            sw2.Stop();

            for (int i = 0; i < responses.Length; i++)
            {
                string body = await responses[i].Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<ResponseData>(body);

                Assert.NotNull(result);
                Assert.True(result.Success, $"Клиент {i + 1}: {result.Error}");

                var bouquets = JsonSerializer.Deserialize<List<Bouquet>>(result.Result);
                Assert.NotNull(bouquets);
                Assert.NotEmpty(bouquets);

                Console.WriteLine($"Клиент {i + 1}: получено {bouquets.Count} букетов");
            }
        }

        [Fact]
        public async Task Test3()
        {
            if (!await IsServerRunning())
                throw new Exception("Сервер не запущен. Запустите сервер перед выполнением тестов.");;

            using var client1 = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var client2 = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

            var requestData = new { Operation = "SlowOperation", Data = "10000", ClientId = "Test" };
            string jsonRequest = JsonSerializer.Serialize(requestData);

            var timeStart = DateTime.Now;

            using var content1 = new StringContent(jsonRequest, Encoding.UTF8, "application/json");
            var sw1 = Stopwatch.StartNew();
            var task1 = client1.PostAsync(_serverUrl, content1);

            await Task.Delay(1000);

            using var content2 = new StringContent(jsonRequest, Encoding.UTF8, "application/json");
            var sw2 = Stopwatch.StartNew();
            var task2 = client2.PostAsync(_serverUrl, content2);

            var responses = await Task.WhenAll(task1, task2);
            sw1.Stop();
            sw2.Stop();

            var timeEnd = DateTime.Now;

            long totalTime = sw1.ElapsedMilliseconds;

            Assert.True(totalTime < 15000,
                $"Сервер обрабатывает запросы последовательно! Общее время: {totalTime} мс (ожидалось < 15000 мс)");

            for (int i = 0; i < responses.Length; i++)
            {
                string body = await responses[i].Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<ResponseData>(body);
                Assert.NotNull(result);
                Console.WriteLine($"Client {i + 1}: Success={result.Success}, Error={result.Error}");
            }
        }


        [Fact]
        public async Task Test4()
        {
            if (!await IsServerRunning())
                throw new Exception("Сервер не запущен. Запустите сервер перед выполнением тестов.");

            var requestData = new { Operation = "GetBouquets", Data = "", ClientId = "Test" };
            string jsonRequest = JsonSerializer.Serialize(requestData);
            using var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");

            var stopwatch = Stopwatch.StartNew();
            var response = await _client.PostAsync(_serverUrl, content);
            stopwatch.Stop();

            string responseBody = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<ResponseData>(responseBody);

            Assert.NotNull(result);
            Assert.True(result.Success, $"Запрос не выполнен: {result.Error}");
            Assert.NotNull(result.Result);

            var bouquets = JsonSerializer.Deserialize<List<Bouquet>>(result.Result);
            Assert.NotNull(bouquets);
            Assert.NotEmpty(bouquets);

            Console.WriteLine($"Получено букетов: {bouquets.Count}");
            foreach (var b in bouquets)
            {
                Assert.True(b.Id > 0);
                Assert.NotNull(b.Name);
                Assert.True(b.Price >= 0);
            }
        }

        private async Task<bool> IsServerRunning()
        {
            try
            {
                var requestData = new { Operation = "GetBouquets", Data = "", ClientId = "Test" };
                string jsonRequest = JsonSerializer.Serialize(requestData);
                using var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");
                var response = await _client.PostAsync(_serverUrl, content);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _client?.Dispose();
            }
            _disposed = true;
        }

        private class ResponseData
        {
            public bool Success { get; set; }
            public string Result { get; set; }
            public string Error { get; set; }
        }

        private class Bouquet
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public decimal Price { get; set; }
        }
    }
}
