using System.ComponentModel.DataAnnotations;

namespace Alkobaronas.Models
{
    /// <summary>A person who bought something in the shop.</summary>
    public class Customer
    {
        public int Id { get; set; }

        [Required, StringLength(100)]
        public string FullName { get; set; } = "";

        [StringLength(120)]
        public string Email { get; set; } = "";

        [StringLength(40)]
        public string Phone { get; set; } = "";

        public List<Order> Orders { get; set; } = new();

        public decimal TotalSpent => Orders.Sum(o => o.Total);
        public DateTime? LastPurchase => Orders.Count == 0 ? null : Orders.Max(o => o.OrderDate);
    }

    public class Order
    {
        public int Id { get; set; }

        public int CustomerId { get; set; }
        public Customer? Customer { get; set; }

        public DateTime OrderDate { get; set; }

        public List<OrderItem> Items { get; set; } = new();

        public decimal Total => Items.Sum(i => i.LineTotal);
    }

    public class OrderItem
    {
        public int Id { get; set; }

        public int OrderId { get; set; }
        public Order? Order { get; set; }

        /// <summary>Becomes NULL if the product is deleted later; the name/price below keep the history.</summary>
        public int? ProductId { get; set; }
        public Product? Product { get; set; }

        [StringLength(120)]
        public string ProductName { get; set; } = "";

        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }

        public decimal LineTotal => UnitPrice * Quantity;
    }
}
