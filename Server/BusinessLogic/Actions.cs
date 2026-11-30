using Microsoft.EntityFrameworkCore;
using Server.Classes.Logger;
using Server.Data;
using Server.PubSub;
using Server.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace Server
{
    public class Actions
    {
        public static ReplicationService _replicationService = new();
        private static readonly object _sync = new();

        private static readonly JsonSerializerOptions EntityJsonOptions = new()
        {
            ReferenceHandler = ReferenceHandler.IgnoreCycles
        };

        public static event Action<Order> OrderCreated;
        public static event Action<Order> BouquetPrepared;
        public static event Action<Order> FloristAssigned;
        public static event Action<Order> DeliveryArranged;

        public Actions() { }

        private string ReadWithFailover<T>(Func<AppDbContext, List<T>> query)
        {

            if (_replicationService.IsPrimaryAvailable)
            {
                try
                {
                    Console.WriteLine($"{DateTime.Now} Primary → CHECK");
                    using var primaryDb = new PrimaryDbContext();
                    var list = query(primaryDb);
                    Console.WriteLine($"{DateTime.Now} Primary → AVAILABLE");
                    Console.WriteLine($"{DateTime.Now} Request → SUCCESS (Primary)");
                    return JsonSerializer.Serialize(list, EntityJsonOptions);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{DateTime.Now} Primary → UNAVAILABLE: {ex.Message}");
                    _replicationService.IsPrimaryAvailable = false;
                }
            }
            else
            {
                Console.WriteLine($"{DateTime.Now} Primary → UNAVAILABLE (флаг)");
            }

            Console.WriteLine($"{DateTime.Now} Failover → START");

            if (_replicationService.IsReplicaAvailable)
            {
                try
                {
                    Console.WriteLine($"{DateTime.Now} Replica → CHECK");
                    using var replicaDb = new ReplicaDbContext();
                    var list = query(replicaDb);
                    Console.WriteLine($"{DateTime.Now} Replica → AVAILABLE");
                    Console.WriteLine($"{DateTime.Now} Request redirected to Replica");
                    Console.WriteLine($"{DateTime.Now} Request → SUCCESS (Replica)");
                    return JsonSerializer.Serialize(list, EntityJsonOptions);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{DateTime.Now} Replica → UNAVAILABLE: {ex.Message}");
                    _replicationService.IsReplicaAvailable = false;
                }
            }

            throw new Exception("Оба экземпляра данных (Primary и Replica) недоступны");
        }

        public string GetBouquets() => ReadWithFailover(db => db.Bouquets.AsNoTracking().ToList());
        public string GetCustomers() => ReadWithFailover(db => db.Customers.AsNoTracking().ToList());
        public string GetFlorists() => ReadWithFailover(db => db.Florists.AsNoTracking().ToList());
        public string GetOrders() => ReadWithFailover(db => db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Bouquet)
            .Include(o => o.Florist)
            .Include(o => o.Delivery)
            .AsNoTracking().ToList());

        public string CreateOrder(string jsonData, RequestData requestData)
        {
            var data = JsonSerializer.Deserialize<CreateOrderData>(jsonData);
            if (data == null) throw new Exception("Некорректные данные заказа");

            Thread.Sleep(10000);

            Order order;
            bool isWritingToReplica = false;

            lock (_sync)
            {
                Logger.Log(requestData, "LOCK");

                AppDbContext db;
                if (_replicationService.IsPrimaryAvailable)
                {
                    db = new PrimaryDbContext();
                }
                else if (_replicationService.IsReplicaAvailable)
                {
                    db = new ReplicaDbContext();
                    isWritingToReplica = true;
                    Logger.Log(requestData, "Primary UNAVAILABLE → запись перенаправлена в Replica");
                }
                else
                {
                    Logger.Log(requestData, "Оба экземпляра UNAVAILABLE");
                    Logger.Log(requestData, "FAIL");
                    Logger.Log(requestData, "UNLOCK");
                    throw new Exception("Оба экземпляра данных недоступны");
                }

                using (db)
                {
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

                    bouquet.Quantity--;
                    bouquet.Available = bouquet.Quantity > 0;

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

                    Logger.Log(requestData, isWritingToReplica ? "Replica → SUCCESS" : "Primary → SUCCESS");
                    Logger.Log(requestData, "UNLOCK");
                }
            }

            if (!isWritingToReplica)
            {
                _replicationService.ReplicateData(requestData.ClientId);
            }

            OrderCreated?.Invoke(order);

            PubSubHost.Publish(new Event(Event.OrderCreated, order.Id, requestData.ClientId)
                .With("CustomerId", order.CustomerId.ToString())
                .With("BouquetId", order.BouquetId.ToString())
                .With("TotalPrice", order.TotalPrice.ToString("0.00"))
                .With("Status", order.Status));

            return JsonSerializer.Serialize(new { OrderId = order.Id, Total = order.TotalPrice });
        }
        public string CustomizeBouquet(string jsonData, RequestData requestData)
        {
            var data = JsonSerializer.Deserialize<CustomizeData>(jsonData);
            if (data == null) throw new Exception("Некорректные данные кастомизации");

            Thread.Sleep(10000);

            bool isReplica = !_replicationService.IsPrimaryAvailable && _replicationService.IsReplicaAvailable;
            if (!_replicationService.IsPrimaryAvailable && !_replicationService.IsReplicaAvailable)
                throw new Exception("Оба экземпляра недоступны");

            using AppDbContext db = isReplica ? new ReplicaDbContext() : new PrimaryDbContext();
            var order = db.Orders.Include(o => o.Bouquet).FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null) throw new Exception($"Заказ с ID {data.OrderId} не найден");

            order.Bouquet!.FlowersComposition += $", + {data.Customization}";
            order.Bouquet.Price += data.AdditionalPrice;
            order.TotalPrice += data.AdditionalPrice;

            db.SaveChanges();

            if (!isReplica) _replicationService.ReplicateData(requestData.ClientId);

            BouquetPrepared?.Invoke(order);

            PubSubHost.Publish(new Event(Event.BouquetPrepared, order.Id, requestData.ClientId)
                .With("Composition", order.Bouquet!.FlowersComposition)
                .With("AdditionalPrice", data.AdditionalPrice.ToString("0.00"))
                .With("NewPrice", order.TotalPrice.ToString("0.00")));

            return JsonSerializer.Serialize(new { Message = "Букет изменен", NewPrice = order.TotalPrice });
        }

        public string AssignFlorist(string jsonData, RequestData requestData)
        {
            var data = JsonSerializer.Deserialize<AssignData>(jsonData);
            if (data == null) throw new Exception("Некорректные данные назначения");

            Thread.Sleep(10000);

            bool isReplica = !_replicationService.IsPrimaryAvailable && _replicationService.IsReplicaAvailable;
            if (!_replicationService.IsPrimaryAvailable && !_replicationService.IsReplicaAvailable)
                throw new Exception("Оба экземпляра недоступны");

            using AppDbContext db = isReplica ? new ReplicaDbContext() : new PrimaryDbContext();
            var order = db.Orders.FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null) throw new Exception($"Заказ с ID {data.OrderId} не найден");

            var florist = db.Florists.FirstOrDefault(f => f.Id == data.FloristId && f.IsAvailable);
            if (florist == null) throw new Exception($"Флорист с ID {data.FloristId} не найден или недоступен");

            order.FloristId = florist.Id;
            order.Status = "Processing";
            db.SaveChanges();

            if (!isReplica) _replicationService.ReplicateData(requestData.ClientId);

            FloristAssigned?.Invoke(order);

            PubSubHost.Publish(new Event(Event.FloristAssigned, order.Id, requestData.ClientId)
                .With("FloristId", florist.Id.ToString())
                .With("FloristName", $"{florist.Name} {florist.Surname}")
                .With("Status", order.Status));

            return JsonSerializer.Serialize(new { Message = $"Назначен флорист {florist.Name} {florist.Surname}" });
        }

        public string ArrangeDelivery(string jsonData, RequestData requestData)
        {
            var data = JsonSerializer.Deserialize<DeliveryData>(jsonData);
            if (data == null) throw new Exception("Некорректные данные доставки");
            if (string.IsNullOrEmpty(data.Address)) throw new Exception("Адрес доставки не может быть пустым");

            Thread.Sleep(10000);

            bool isReplica = !_replicationService.IsPrimaryAvailable && _replicationService.IsReplicaAvailable;
            if (!_replicationService.IsPrimaryAvailable && !_replicationService.IsReplicaAvailable)
                throw new Exception("Оба экземпляра недоступны");

            using AppDbContext db = isReplica ? new ReplicaDbContext() : new PrimaryDbContext();
            var order = db.Orders.FirstOrDefault(o => o.Id == data.OrderId);
            if (order == null) throw new Exception($"Заказ с ID {data.OrderId} не найден");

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

            if (!isReplica) _replicationService.ReplicateData(requestData.ClientId);

            DeliveryArranged?.Invoke(order);

            PubSubHost.Publish(new Event(Event.DeliveryArranged, order.Id, requestData.ClientId)
                .With("Address", delivery.Address)
                .With("DeliveryDate", delivery.DeliveryDate.ToString("dd.MM.yyyy HH:mm"))
                .With("CourierName", delivery.CourierName)
                .With("DeliveryCost", delivery.DeliveryCost.ToString("0.00")));

            return JsonSerializer.Serialize(new { Message = "Доставка организована", DeliveryId = delivery.Id, Date = delivery.DeliveryDate });
        }

        public string CreateOrderWithTransaction(string jsonData, RequestData requestData, bool simulateError = false)
        {
            var data = JsonSerializer.Deserialize<CreateOrderData>(jsonData);
            if (data == null) throw new Exception("Некорректные данные заказа");

            bool isReplica = !_replicationService.IsPrimaryAvailable && _replicationService.IsReplicaAvailable;
            if (!_replicationService.IsPrimaryAvailable && !_replicationService.IsReplicaAvailable)
                throw new Exception("Оба экземпляра данных недоступны");

            using AppDbContext db = isReplica ? new ReplicaDbContext() : new PrimaryDbContext();
            using var transaction = db.Database.BeginTransaction();

            try
            {
                var customer = db.Customers.FirstOrDefault(c => c.Id == data.CustomerId)
                    ?? throw new Exception($"Клиент с ID {data.CustomerId} не найден");

                var bouquet = db.Bouquets.FirstOrDefault(b => b.Id == data.BouquetId)
                    ?? throw new Exception($"Букет с ID {data.BouquetId} не найден");

                if (bouquet.Quantity <= 0) throw new Exception("Букет отсутствует в наличии");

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

                Logger.Log(requestData, "Insert");
                if (simulateError)
                {
                    Logger.Log(requestData, "Error");
                    throw new Exception("Искусственная ошибка после Operation 1");
                }

                bouquet.Quantity--;
                bouquet.Available = bouquet.Quantity > 0;
                db.SaveChanges();

                Logger.Log(requestData, "Update");
                transaction.Commit();
                Logger.Log(requestData, "Commit");

                if (!isReplica) _replicationService.ReplicateData(requestData.ClientId);

                OrderCreated?.Invoke(order);

                PubSubHost.Publish(new Event(Event.OrderCreated, order.Id, requestData.ClientId)
                    .With("CustomerId", order.CustomerId.ToString())
                    .With("BouquetId", order.BouquetId.ToString())
                    .With("TotalPrice", order.TotalPrice.ToString("0.00"))
                    .With("Status", order.Status));

                return JsonSerializer.Serialize(new { OrderId = order.Id, Total = order.TotalPrice, Committed = true });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                Logger.Log(requestData, "Rollback");
                throw new Exception($"Транзакция отката: {ex.Message}");
            }
        }

        public string GetTime(RequestData requestData, int artificialDelayMs = 0)
        {
            DateTime serverTime = DateTime.Now;
            Console.WriteLine($"{DateTime.Now} TIME_REQUEST");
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

            if (artificialDelayMs > 0) Thread.Sleep(artificialDelayMs);

            return JsonSerializer.Serialize(new
            {
                ServerTime = serverTime.ToString("o"),
                ServerTimeShort = serverTime.ToString("HH:mm:ss.fff"),
                ArtificialDelayMs = artificialDelayMs
            });
        }
    }
}
