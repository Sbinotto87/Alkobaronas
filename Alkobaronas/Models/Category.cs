using System.ComponentModel.DataAnnotations;

namespace Alkobaronas.Models
{
    public class Category
    {
        public int Id { get; set; }

        [Required, StringLength(40)]
        public string Name { get; set; } = "";

        public List<Product> Products { get; set; } = new();
        public List<Discount> Discounts { get; set; } = new();
    }
}
