using Server.Data;
using Microsoft.EntityFrameworkCore;

namespace Server
{
    public static class DbInitializer
    {
        public static void Initialize()
        {
            using (var db = new PrimaryDbContext())
            {
                db.Database.EnsureCreated();
                SeedData(db);
                Console.WriteLine("Primary (FlowerShop) инициализирована.");
            }

            using (var db = new ReplicaDbContext())
            {
                db.Database.EnsureCreated();
                SeedData(db);
                Console.WriteLine("Replica (FlowerShop_Replica) инициализирована.");
            }
        }

        private static void SeedData(AppDbContext db)
        {
            if (!db.Customers.Any())
            {
                db.Customers.AddRange(
                    new Customer { Name = "Анна Петрова", Phone = "+375336482312", Email = "anna@gmail.com", Address = "ул. Ленина, 15" },
                    new Customer { Name = "Иван Сидоров", Phone = "+375336482231", Email = "ivan@gmail.com", Address = "ул. Скабин, 28" }
                );
            }

            if (!db.Bouquets.Any())
            {
                db.Bouquets.AddRange(
                    new Bouquet { Name = "Романтический", Description = "Букет из красных роз", Price = 350, FlowersComposition = "25 красных роз", Quantity = 10, Available = true },
                    new Bouquet { Name = "Весенний", Description = "Яркий весенний букет", Price = 280, FlowersComposition = "Тюльпаны, нарциссы", Quantity = 8, Available = true },
                    new Bouquet { Name = "Эксклюзивный", Description = "Авторский букет", Price = 550, FlowersComposition = "Орхидеи, лилии", Quantity = 5, Available = true }
                );
            }

            if (!db.Florists.Any())
            {
                db.Florists.AddRange(
                    new Florist { Name = "Дмитрий", Surname = "Иванов", Experience = 5, Specialty = "Свадебные букеты", IsAvailable = true },
                    new Florist { Name = "Мария", Surname = "Рыжова", Experience = 3, Specialty = "Композиции", IsAvailable = true }
                );
            }

            db.SaveChanges();
        }
    }
}
