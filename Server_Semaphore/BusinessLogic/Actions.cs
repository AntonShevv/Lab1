using Microsoft.EntityFrameworkCore;
using Server.Classes.Logger;
using System;
using System.ComponentModel.Design;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace Server
{
    public class Actions
    {
        private static readonly object _sync = new();

        public static event Action<Order> OrderCreated;
        public static event Action<Order> BouquetPrepared;
        public static event Action<Order> FloristAssigned;
        public static event Action<Order> DeliveryArranged;

        public Actions() { }

        public string GetBouquets()
        {
            using var db = new AppDbContext();
            var list = db.Bouquets.AsNoTracking().ToList();
            return JsonSerializer.Serialize(list);
        }

        public string GetCustomers()
        {
            using var db = new AppDbContext();
            var list = db.Customers.AsNoTracking().ToList();
            return JsonSerializer.Serialize(list);
        }

        public string GetFlorists()
        {
            using var db = new AppDbContext();
            var list = db.Florists.AsNoTracking().ToList();
            return JsonSerializer.Serialize(list);
        }

        public string GetOrders()
        {
            using var db = new AppDbContext();
            var list = db.Orders
                .Include(o => o.Customer)
                .Include(o => o.Bouquet)
                .Include(o => o.Florist)
                .Include(o => o.Delivery)
                .AsNoTracking()
                .ToList();
            return JsonSerializer.Serialize(list);
        }


        private readonly SemaphoreSlim _semaphoreSlim = new SemaphoreSlim(1, 1);

        public string CreateOrder(string jsonData, RequestData requestData)
        {
            var data = JsonSerializer.Deserialize<CreateOrderData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные заказа");

            Thread.Sleep(10000);

            Order order;

            _semaphoreSlim.Wait();
            Logger.Log(requestData, "LOCK");

            using var db = new AppDbContext();

            var customer = db.Customers.FirstOrDefault(c => c.Id == data.CustomerId);
            if (customer == null)
            {
                Logger.Log(requestData, "FAIL");
                Logger.Log(requestData, "UNLOCK");
                throw new Exception($"Клиент с ID {data.CustomerId} не найден");
            }

            var bouquet = db.Bouquets.FirstOrDefault(b => b.Id == data.BouquetId);
            if (bouquet == null)
            {
                Logger.Log(requestData, "FAIL");
                Logger.Log(requestData, "UNLOCK");
                throw new Exception($"Букет с ID {data.BouquetId} не найден");
            }

            Logger.Log(requestData, $"Check bouquet: Available = {bouquet.Available}, Quantity = {bouquet.Quantity}");

            if (!bouquet.Available || bouquet.Quantity <= 0)
            {
                Logger.Log(requestData, "Available = 0");
                Logger.Log(requestData, "FAIL");
                Logger.Log(requestData, "UNLOCK");
                throw new Exception("Букет недоступен");
            }

            Logger.Log(requestData, "Available = 1");

            bouquet.Available = false;
            bouquet.Quantity--;

            order = new Order
            {
                CustomerId = customer.Id,
                BouquetId = bouquet.Id,
                SpecialRequirements = data.SpecialRequirements ?? "",
                TotalPrice = bouquet.Price + 50,
                Status = "New",
                OrderDate = DateTime.Now
            };

            db.Orders.Add(order);
            db.SaveChanges();

            Logger.Log(requestData, "SUCCESS");
            Logger.Log(requestData, "UNLOCK");
            _semaphoreSlim.Release();

            OrderCreated?.Invoke(order);

            return JsonSerializer.Serialize(new { OrderId = order.Id, Total = order.TotalPrice });
        }

        public string CustomizeBouquet(string jsonData)
        {
            var data = JsonSerializer.Deserialize<CustomizeData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные кастомизации");

            Thread.Sleep(10000);

            using var db = new AppDbContext();
            var order = db.Orders.Include(o => o.Bouquet).FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null)
                throw new Exception($"Заказ с ID {data.OrderId} не найден");

            order.Bouquet!.FlowersComposition += $", + {data.Customization}";
            order.Bouquet.Price += data.AdditionalPrice;
            order.TotalPrice += data.AdditionalPrice;

            db.SaveChanges();
            BouquetPrepared?.Invoke(order);

            return JsonSerializer.Serialize(new { Message = "Букет изменен", NewPrice = order.TotalPrice });
        }

        public string AssignFlorist(string jsonData)
        {
            var data = JsonSerializer.Deserialize<AssignData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные назначения");

            Thread.Sleep(10000);

            using var db = new AppDbContext();
            var order = db.Orders.FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null)
                throw new Exception($"Заказ с ID {data.OrderId} не найден");

            var florist = db.Florists.FirstOrDefault(f => f.Id == data.FloristId && f.IsAvailable);
            if (florist == null)
                throw new Exception($"Флорист с ID {data.FloristId} не найден или недоступен");

            order.FloristId = florist.Id;
            order.Status = "Processing";
            db.SaveChanges();

            FloristAssigned?.Invoke(order);

            return JsonSerializer.Serialize(new { Message = $"Назначен флорист {florist.Name} {florist.Surname}" });
        }

        public string ArrangeDelivery(string jsonData)
        {
            var data = JsonSerializer.Deserialize<DeliveryData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные доставки");

            if (string.IsNullOrEmpty(data.Address))
                throw new Exception("Адрес доставки не может быть пустым");

            Thread.Sleep(10000);

            using var db = new AppDbContext();
            var order = db.Orders.FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null)
                throw new Exception($"Заказ с ID {data.OrderId} не найден");

            var delivery = new Delivery
            {
                OrderId = order.Id,
                Address = data.Address,
                DeliveryDate = data.DeliveryDate,
                DeliveryCost = 50,
                CourierName = data.CourierName ?? "",
                CourierPhone = data.CourierPhone ?? "",
                Notes = data.Notes ?? "",
                Status = "Pending"
            };

            db.Deliveries.Add(delivery);
            order.Status = "Delivered";
            db.SaveChanges();

            DeliveryArranged?.Invoke(order);

            return JsonSerializer.Serialize(new
            {
                Message = "Доставка организована",
                DeliveryId = delivery.Id,
                Date = delivery.DeliveryDate
            });
        }

        public string GetTime(RequestData requestData, int artificialDelayMs = 0)
        {
            DateTime serverTime = DateTime.Now;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] TIME_REQUEST");
            Console.WriteLine($"Client ID: {requestData.ClientId}");
            Console.WriteLine($"Server time: {serverTime:HH:mm:ss.fff}");

            if (!string.IsNullOrEmpty(requestData.ClientTime) &&
                DateTime.TryParse(requestData.ClientTime, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out DateTime clientTime))
            {
                TimeSpan drift = serverTime - clientTime;
                Console.WriteLine($"Client time:  {clientTime:HH:mm:ss.fff}");
                Console.WriteLine($"Разница:    {drift.TotalSeconds:+0.000;-0.000;0.000} сек");
            }

            if (artificialDelayMs > 0)
                Thread.Sleep(artificialDelayMs);

            return JsonSerializer.Serialize(new
            {
                ServerTime = serverTime.ToString("o"),
                ServerTimeShort = serverTime.ToString("HH:mm:ss.fff"),
                ArtificialDelayMs = artificialDelayMs
            });
        }


        public string CreateOrderWithoutTransaction(string jsonData, RequestData requestData, bool simulateError = false)
        {
            var data = JsonSerializer.Deserialize<CreateOrderData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные заказа");

            using var db = new AppDbContext();

            var customer = db.Customers.FirstOrDefault(c => c.Id == data.CustomerId)
                ?? throw new Exception($"Клиент с ID {data.CustomerId} не найден");

            var bouquet = db.Bouquets.FirstOrDefault(b => b.Id == data.BouquetId)
                ?? throw new Exception($"Букет с ID {data.BouquetId} не найден");

            if (bouquet.Quantity <= 0)
                throw new Exception("Букет отсутствует в наличии");

            var order = new Order
            {
                CustomerId = customer.Id,
                BouquetId = bouquet.Id,
                SpecialRequirements = data.SpecialRequirements ?? "",
                TotalPrice = bouquet.Price + 50,
                Status = "New",
                OrderDate = DateTime.Now
            };

            db.Orders.Add(order);
            db.SaveChanges();

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Operation 1 (INSERT Order) → SUCCESS (OrderId = {order.Id})");

            if (simulateError)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] !!! Искусственная ошибка между операциями !!!");
                throw new Exception("Искусственная ошибка после Operation 1");
            }

            bouquet.Quantity--;
            bouquet.Available = bouquet.Quantity > 0;
            db.SaveChanges();

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Operation 2 (UPDATE Bouquet) → SUCCESS (Quantity = {bouquet.Quantity})");

            OrderCreated?.Invoke(order);

            return JsonSerializer.Serialize(new { OrderId = order.Id, Total = order.TotalPrice });
        }


        public string CreateOrderWithTransaction(string jsonData, RequestData requestData, bool simulateError = false)
        {
            var data = JsonSerializer.Deserialize<CreateOrderData>(jsonData);
            if (data == null)
                throw new Exception("Некорректные данные заказа");

            using var db = new AppDbContext();
            using var transaction = db.Database.BeginTransaction();

            try
            {
                var customer = db.Customers.FirstOrDefault(c => c.Id == data.CustomerId)
                    ?? throw new Exception($"Клиент с ID {data.CustomerId} не найден");

                var bouquet = db.Bouquets.FirstOrDefault(b => b.Id == data.BouquetId)
                    ?? throw new Exception($"Букет с ID {data.BouquetId} не найден");

                if (bouquet.Quantity <= 0)
                    throw new Exception("Букет отсутствует в наличии");

                var order = new Order
                {
                    CustomerId = customer.Id,
                    BouquetId = bouquet.Id,
                    SpecialRequirements = data.SpecialRequirements ?? "",
                    TotalPrice = bouquet.Price + 50,
                    Status = "New",
                    OrderDate = DateTime.Now
                };

                db.Orders.Add(order);
                db.SaveChanges();

                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Operation 1 (INSERT Order) → SUCCESS (OrderId = {order.Id})");

                if (simulateError)
                {
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] !!! Искусственная ошибка → ROLLBACK !!!");
                    throw new Exception("Искусственная ошибка после Operation 1");
                }
                bouquet.Quantity--;
                bouquet.Available = bouquet.Quantity > 0;
                db.SaveChanges();

                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Operation 2 (UPDATE Bouquet) → SUCCESS (Quantity = {bouquet.Quantity})");

                transaction.Commit();
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] COMMIT — изменения сохранены");

                OrderCreated?.Invoke(order);

                return JsonSerializer.Serialize(new
                {
                    OrderId = order.Id,
                    Total = order.TotalPrice,
                    Committed = true
                });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] ROLLBACK — все изменения отменены");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Причина: {ex.Message}");

                throw new Exception($"Транзакция отката: {ex.Message}");
            }
        }

    }
}
