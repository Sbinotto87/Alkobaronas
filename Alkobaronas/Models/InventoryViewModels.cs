using Alkobaronas.Models;
using Alkobaronas.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Models
{
    public class CategoryItem
    {
        public uint Id { get; set; }
        public string Pavadinimas { get; set; } = string.Empty;
        public string Slug => Pavadinimas.ToLowerInvariant();
    }

    public class InventoryProductItem
    {
        public uint Id { get; set; }
        public uint KategorijaId { get; set; }
        public string Kategorija { get; set; } = string.Empty;
        public string Pavadinimas { get; set; } = string.Empty;
        public string? Aprasymas { get; set; }
        public decimal Kaina { get; set; }
        public decimal DidmenineKaina { get; set; }
        public decimal Turis { get; set; }
        public int Likutis { get; set; }
        public int MinimalusLikutis { get; set; }
        public bool AutomatinisPapildymas { get; set; }
        public string? PapildymoPeriodiskumas { get; set; }
        public int? PapildymoKiekis { get; set; }
    }

    public class ProviderHomeViewModel
    {
        public List<CategoryItem> Categories { get; set; } = new();
        public List<InventoryProductItem> Products { get; set; } = new();
    }

    public class ModifyItemRequest
    {
        public uint Id { get; set; }
        public decimal Kaina { get; set; }
        public decimal DidmenineKaina { get; set; }
        public int Likutis { get; set; }
    }

    public class AddProductRequest
    {
        public string Pavadinimas { get; set; } = string.Empty;
        public uint KategorijaId { get; set; }
        public decimal Kaina { get; set; }
        public decimal DidmenineKaina { get; set; }
        public decimal Turis { get; set; } = 0.75m;
        public int Likutis { get; set; }
        public int MinimalusLikutis { get; set; } = 10;
        public string? Aprasymas { get; set; }
    }

    public class RecurringOrderLine
    {
        public uint PrekeId { get; set; }
        public int Kiekis { get; set; }
    }

    public class RecurringOrderRequest
    {
        public int EveryMonths { get; set; } = 1;
        public List<RecurringOrderLine> Items { get; set; } = new();
    }
}