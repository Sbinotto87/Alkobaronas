namespace Alkobaronas.Models
{
    /// <summary>One row of table `nuolaida`: a promotion for ONE product OR a whole category.</summary>
    public class DiscountItem
    {
        public uint Id { get; set; }
        /// <summary>dydis_proc (whole percent, 1-100).</summary>
        public int Procentas { get; set; }
        /// <summary>galioja_nuo</summary>
        public DateOnly PradziosData { get; set; }
        /// <summary>galioja_iki</summary>
        public DateOnly PabaigosData { get; set; }
        /// <summary>aktyvumas - a promotion can be switched off without deleting it.</summary>
        public bool Aktyvi { get; set; } = true;
        public uint? PrekeId { get; set; }
        public uint? KategorijaId { get; set; }

        /// <summary>Product or category name this promotion applies to.</summary>
        public string Taikoma { get; set; } = string.Empty;

        public bool IsRunningOn(DateOnly day) => Aktyvi && PradziosData <= day && day <= PabaigosData;

        public string StatusOn(DateOnly day)
            => !Aktyvi ? "Disabled" : day < PradziosData ? "Upcoming" : day > PabaigosData ? "Expired" : "Active";
    }

    public class EmployeeHomeViewModel
    {
        public DateOnly Today { get; set; }
        public List<CategoryItem> Categories { get; set; } = new();
        public List<InventoryProductItem> Products { get; set; } = new();
        public List<DiscountItem> Discounts { get; set; } = new();

        /// <summary>Set when the database could not be read; the page then shows this message.</summary>
        public string? DbError { get; set; }

        private IEnumerable<DiscountItem> ForProduct(InventoryProductItem p)
            => Discounts.Where(d => d.PrekeId == p.Id || d.KategorijaId == p.KategorijaId);

        /// <summary>Biggest promotion running today for this product (its own or its category's).</summary>
        public DiscountItem? ActiveDiscountFor(InventoryProductItem p)
            => ForProduct(p).Where(d => d.IsRunningOn(Today)).OrderByDescending(d => d.Procentas).FirstOrDefault();

        /// <summary>Soonest enabled promotion that has not started yet.</summary>
        public DiscountItem? NextDiscountFor(InventoryProductItem p)
            => ForProduct(p).Where(d => d.Aktyvi && d.PradziosData > Today).OrderBy(d => d.PradziosData).FirstOrDefault();

        public decimal PriceAfter(InventoryProductItem p, DiscountItem d)
            => Math.Round(p.Kaina * (1m - d.Procentas / 100m), 2);
    }

    public class SaveProductRequest
    {
        /// <summary>0 = create a new product.</summary>
        public uint Id { get; set; }
        public string Pavadinimas { get; set; } = string.Empty;
        public uint KategorijaId { get; set; }
        /// <summary>If filled, this category is used (and created when it does not exist yet).</summary>
        public string? NaujaKategorija { get; set; }
        public decimal Kaina { get; set; }
        public decimal DidmenineKaina { get; set; }
        public decimal Turis { get; set; } = 0.75m;
        public int Likutis { get; set; }
        public int MinimalusLikutis { get; set; } = 10;
        public string? Aprasymas { get; set; }
    }

    public class SaveDiscountRequest
    {
        /// <summary>0 = create a new promotion.</summary>
        public uint Id { get; set; }
        public int Procentas { get; set; }
        /// <summary>"product" or "category".</summary>
        public string TaikomaTipas { get; set; } = "product";
        public uint PrekeId { get; set; }
        public uint KategorijaId { get; set; }
        public DateOnly PradziosData { get; set; }
        public DateOnly PabaigosData { get; set; }
        public bool Aktyvi { get; set; } = true;
    }

    public class IdRequest
    {
        public uint Id { get; set; }
    }

    // ---------- User List (buyers) ----------

    public class BuyerOrderLine
    {
        public string Pavadinimas { get; set; } = string.Empty;
        public int Kiekis { get; set; }
        public decimal VienetoKaina { get; set; }
        public decimal Suma => Kiekis * VienetoKaina;
    }

    public class BuyerOrder
    {
        public uint Id { get; set; }
        public DateTime Data { get; set; }
        public string Busena { get; set; } = string.Empty;
        public string ApmokejimoBudas { get; set; } = string.Empty;
        public string Adresas { get; set; } = string.Empty;
        public decimal BendraSuma { get; set; }
        public List<BuyerOrderLine> Eilutes { get; set; } = new();
    }

    public class BuyerItem
    {
        public uint Id { get; set; }
        public string Vardas { get; set; } = string.Empty;
        public string Pavarde { get; set; } = string.Empty;
        public string ElPastas { get; set; } = string.Empty;
        public string? Telefonas { get; set; }
        public string Miestas { get; set; } = string.Empty;
        public List<BuyerOrder> Uzsakymai { get; set; } = new();

        public string FullName => (Vardas + " " + Pavarde).Trim();
        public decimal TotalSpent => Uzsakymai.Sum(o => o.BendraSuma);
        public int ItemCount => Uzsakymai.Sum(o => o.Eilutes.Sum(l => l.Kiekis));
        public DateTime? LastPurchase => Uzsakymai.Count == 0 ? null : Uzsakymai.Max(o => o.Data);
    }
}
