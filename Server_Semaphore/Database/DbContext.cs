using Microsoft.EntityFrameworkCore;
using Server;
using System.Collections.Generic;
using System.Reflection.Emit;

public class AppDbContext : DbContext
{
    public DbSet<Customer> Customers { get; set; }
    public DbSet<Bouquet> Bouquets { get; set; }
    public DbSet<Florist> Florists { get; set; }
    public DbSet<Order> Orders { get; set; }
    public DbSet<Delivery> Deliveries { get; set; }
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlServer(
            @"Server=DESKTOP-QO6K9KT\MSSQLSERVER01;Database=FlowerShop;User Id=student;Password=fitfit;TrustServerCertificate=True;");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.HasKey(c => c.Id);
            e.Property(c => c.Name).IsRequired().HasMaxLength(100);
            e.Property(c => c.Phone).HasMaxLength(20);
            e.Property(c => c.Email).HasMaxLength(100);
            e.Property(c => c.Address).HasMaxLength(200);
        });

        modelBuilder.Entity<Bouquet>(e =>
        {
            e.ToTable("Bouquets");
            e.HasKey(b => b.Id);
            e.Property(b => b.Name).IsRequired().HasMaxLength(100);
            e.Property(b => b.Description).HasMaxLength(500);
            e.Property(b => b.Price).HasColumnType("decimal(10,2)");
            e.Property(b => b.FlowersComposition).HasMaxLength(500);
            e.Property(b => b.Quantity).IsRequired();

            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Bouquet_Price", "[Price] >= 0");
                t.HasCheckConstraint("CK_Bouquet_Quantity", "[Quantity] >= 0");
            });
        });

        modelBuilder.Entity<Florist>(e =>
        {
            e.ToTable("Florists");
            e.HasKey(f => f.Id);
            e.Property(f => f.Name).IsRequired().HasMaxLength(50);
            e.Property(f => f.Surname).IsRequired().HasMaxLength(50);
            e.Property(f => f.Specialty).HasMaxLength(100);

            e.ToTable(t => t.HasCheckConstraint("CK_Florist_Experience", "[Experience] >= 0"));
        });

        modelBuilder.Entity<Delivery>(e =>
        {
            e.ToTable("Deliveries");
            e.HasKey(d => d.Id);
            e.Property(d => d.Address).IsRequired().HasMaxLength(200);
            e.Property(d => d.DeliveryCost).HasColumnType("decimal(10,2)");
            e.Property(d => d.Status).HasMaxLength(20);
            e.Property(d => d.CourierName).HasMaxLength(100);
            e.Property(d => d.CourierPhone).HasMaxLength(20);
            e.Property(d => d.Notes).HasMaxLength(500);

            e.HasOne(d => d.Order)
             .WithOne(o => o.Delivery)
             .HasForeignKey<Delivery>(d => d.OrderId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(o => o.Id);
            e.Property(o => o.TotalPrice).HasColumnType("decimal(10,2)");
            e.Property(o => o.Status).HasMaxLength(20);
            e.Property(o => o.SpecialRequirements).HasMaxLength(500);

            e.HasOne(o => o.Customer)
             .WithMany(c => c.Orders)
             .HasForeignKey(o => o.CustomerId)
             .OnDelete(DeleteBehavior.Restrict);


            e.HasOne(o => o.Bouquet)
             .WithMany(b => b.Orders)
             .HasForeignKey(o => o.BouquetId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(o => o.Florist)
             .WithMany(f => f.AssignedOrders)
             .HasForeignKey(o => o.FloristId)
             .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
