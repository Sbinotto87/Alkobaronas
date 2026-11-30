using Alkobaronas.Models;
using Microsoft.EntityFrameworkCore;

namespace Alkobaronas.Data
{
    /// <summary>
    /// Shared provider database. Works with SQLite out of the box and with
    /// MySQL / MariaDB (phpMyAdmin) - see DATABASE.md.
    /// </summary>
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Category> Categories => Set<Category>();
        public DbSet<Product> Products => Set<Product>();
        public DbSet<Discount> Discounts => Set<Discount>();
        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<
        Order> Orders => Set<Order>();
        public DbSet<OrderItem> OrderItems => Set<OrderItem>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            b.Entity<Category>().HasIndex(c => c.Name).IsUnique();

            b.Entity<Product>().Property(p => p.BulkCost).HasPrecision(10, 2);
            b.Entity<Product>().Property(p => p.RetailPrice).HasPrecision(10, 2);
            b.Entity<Product>()
                .HasOne(p => p.Category).WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            b.Entity<Discount>().Property(d => d.Percentage).HasPrecision(5, 2);

            // Deleting a product / category also removes its promotions.
            b.Entity<Discount>()
                .HasOne(d => d.Product).WithMany(p => p.Discounts)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Entity<Discount>()
                .HasOne(d => d.Category).WithMany(c => c.Discounts)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.Cascade);

            // Purchase history. Deleting a product keeps the order lines (ProductId becomes NULL).
            b.Entity<Order>()
                .HasOne(o => o.Customer).WithMany(c => c.Orders)
                .HasForeignKey(o => o.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Entity<OrderItem>().Property(i => i.UnitPrice).HasPrecision(10, 2);
            b.Entity<OrderItem>()
                .HasOne(i => i.Order).WithMany(o => o.Items)
                .HasForeignKey(i => i.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Entity<OrderItem>()
                .HasOne(i => i.Product).WithMany()
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.SetNull);
        }
    }
}
