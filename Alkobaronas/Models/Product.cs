using System.ComponentModel.DataAnnotations;

namespace Alkobaronas.Models
{
    public class Product
    {
        public int Id { get; set; }

        [Required, StringLength(120)]
        public string Name { get; set; } = "";

        [StringLength(80)]
        public string Brand { get; set; } = "";

        public int CategoryId { get; set; }
        public Category? Category { get; set; }

        /// <summary>What the provider pays per unit (bulk cost).</summary>
        public decimal BulkCost { get; set; }

        /// <summary>Normal shop price before any discount.</summary>
        public decimal RetailPrice { get; set; }

        public int Stock { get; set; }

        [StringLength(20)]
        public string Unit { get; set; } = "cases";

        [StringLength(40)]
        public string Volume { get; set; } = "";

        [StringLength(20)]
        public string Abv { get; set; } = "";

        [StringLength(1000)]
        public string Description { get; set; } = "";

        /// <summary>Comma separated tags.</summary>
        [StringLength(200)]
        public string Tags { get; set; } = "";

        [StringLength(300)]
        public string? ImageUrl { get; set; }

        public List<Discount> Discounts { get; set; } = new();
    }
}
