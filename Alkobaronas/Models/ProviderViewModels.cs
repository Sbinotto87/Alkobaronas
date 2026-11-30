using System.ComponentModel.DataAnnotations;

namespace Alkobaronas.Models
{
    public class ProviderIndexViewModel
    {
        public DateOnly Today { get; set; }
        public List<Category> Categories { get; set; } = new();
        public List<Product> Products { get; set; } = new();
        public List<Discount> Discounts { get; set; } = new();

        private IEnumerable<Discount> ForProduct(Product p)
            => Discounts.Where(d => d.ProductId == p.Id || d.CategoryId == p.CategoryId);

        /// <summary>Biggest discount that is running today for this product (own or its category's).</summary>
        public Discount? ActiveDiscountFor(Product p)
            => ForProduct(p).Where(d => d.IsActiveOn(Today)).OrderByDescending(d => d.Percentage).FirstOrDefault();

        /// <summary>Soonest promotion that has not started yet.</summary>
        public Discount? NextDiscountFor(Product p)
            => ForProduct(p).Where(d => d.StartDate > Today).OrderBy(d => d.StartDate).FirstOrDefault();

        public decimal PriceAfter(Product p, Discount d)
            => Math.Round(p.RetailPrice * (1m - d.Percentage / 100m), 2);
    }

    public class ProductInput
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Product name is required."), StringLength(120)]
        public string Name { get; set; } = "";

        [StringLength(80)]
        public string? Brand { get; set; }

        public int CategoryId { get; set; }

        [StringLength(40)]
        public string? NewCategory { get; set; }

        [Range(0, 1000000, ErrorMessage = "Bulk cost must be 0 or more.")]
        public decimal BulkCost { get; set; }

        [Range(0.01, 1000000, ErrorMessage = "Retail price must be greater than 0.")]
        public decimal RetailPrice { get; set; }

        [Range(0, 10000000, ErrorMessage = "Stock must be 0 or more.")]
        public int Stock { get; set; }

        [StringLength(20)]
        public string? Unit { get; set; }

        [StringLength(40)]
        public string? Volume { get; set; }

        [StringLength(20)]
        public string? Abv { get; set; }

        [StringLength(1000)]
        public string? Description { get; set; }

        [StringLength(200)]
        public string? Tags { get; set; }

        [StringLength(300)]
        public string? ImageUrl { get; set; }
    }

    public class DiscountInput
    {
        public int Id { get; set; }

        [StringLength(80)]
        public string? Name { get; set; }

        [Range(1, 90, ErrorMessage = "Discount must be between 1% and 90%.")]
        public decimal Percentage { get; set; }

        /// <summary>"product" or "category".</summary>
        public string TargetType { get; set; } = "product";

        public int? ProductId { get; set; }
        public int? CategoryId { get; set; }

        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }
    }
}
