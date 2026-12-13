using System.Globalization;

namespace Alkobaronas.Models
{
    public record Kategorija(uint Id, string Pavadinimas, int Kiekis);

    public record Preke(uint Id, uint KategorijaId, string Kategorija, string Pavadinimas, string? Aprasymas,
                        decimal Kaina, decimal Turis, int Likutis, int NuolaidaProc)
    {
        public bool TuriNuolaida => NuolaidaProc > 0;
        public decimal GalutineKaina => ShopFormat.Discounted(Kaina, NuolaidaProc);
    }

    public record CartLine(uint PrekeId, string Pavadinimas, string Kategorija, decimal Turis,
                           int Kiekis, decimal Kaina, int NuolaidaProc, int Likutis)
    {
        public decimal VienetoKaina => ShopFormat.Discounted(Kaina, NuolaidaProc);
        public decimal Suma => VienetoKaina * Kiekis;
    }

    public static class ShopFormat
    {
        public static decimal Discounted(decimal price, int percent) =>
            Math.Round(price * (100 - percent) / 100m, 2, MidpointRounding.AwayFromZero);

        // Change the symbol here if you want $ instead
        public static string Money(decimal v) => "€" + v.ToString("0.00", CultureInfo.InvariantCulture);

        public static string Volume(decimal liters) =>
            liters >= 1 ? liters.ToString("0.##", CultureInfo.InvariantCulture) + "L"
                        : (liters * 1000).ToString("0", CultureInfo.InvariantCulture) + "ml";

        // The DB has no image column, so images are picked by category name.
        public static string ProductImage(string category) => Normalize(category) switch
        {
            "vynas" => "menu/wine1.jpg",
            "alus" => "menu/beer1.jpg",
            "sidras" => "menu/cider1.jpg",
            "viskis" => "menu/spirit1.jpg",
            "degtine" => "menu/spirit2.jpg",
            _ => "menu/wine1.jpg"
        };

        public static string CategoryImage(string category) => Normalize(category) switch
        {
            "vynas" => "category/wine.jpg",
            "alus" => "category/beer.jpg",
            "sidras" => "category/cider.jpg",
            "viskis" or "degtine" => "category/spirits.jpg",
            _ => "category/all.jpg"
        };

        private static string Normalize(string s) => s.Trim().ToLowerInvariant().Replace("ė", "e");
    }

    internal static class Sql
    {
        // Biggest currently active discount (percent) for product alias `p`; 0 if none.
        public const string Discount = @"COALESCE((SELECT MAX(n.dydis_proc) FROM nuolaida n
            WHERE n.aktyvumas = TRUE AND CURRENT_DATE BETWEEN n.galioja_nuo AND n.galioja_iki
              AND (n.preke_id = p.id OR n.kategorija_id = p.kategorija_id)), 0)";
    }
}
