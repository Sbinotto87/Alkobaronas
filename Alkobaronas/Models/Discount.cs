using System.ComponentModel.DataAnnotations;

namespace Alkobaronas.Models
{
    /// <summary>
    /// A time-limited promotion. It targets EITHER one product (ProductId)
    /// OR a whole category (CategoryId) - never both.
    /// </summary>
    public class Discount
    {
        public int Id { get; set; }

        [StringLength(80)]
        public string Name { get; set; } = "Promotion";

        /// <summary>Percent off, e.g. 15 = 15% off.</summary>
        public decimal Percentage { get; set; }

        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }

        public int? ProductId { get; set; }
        public Product? Product { get; set; }

        public int? CategoryId { get; set; }
        public Category? Category { get; set; }

        public bool IsActiveOn(DateOnly day) => StartDate <= day && day <= EndDate;

        public string StatusOn(DateOnly day)
            => day < StartDate ? "Upcoming" : day > EndDate ? "Expired" : "Active";
    }
}
