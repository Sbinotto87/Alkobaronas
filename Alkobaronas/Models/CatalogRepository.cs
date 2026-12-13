using MySqlConnector;

namespace Alkobaronas.Models
{
    public class CatalogRepository
    {
        private readonly string _cs;

        public CatalogRepository(IConfiguration config) =>
            _cs = config.GetConnectionString("Default")
                  ?? throw new InvalidOperationException("Missing ConnectionStrings:Default");

        public async Task<List<Kategorija>> GetCategoriesAsync()
        {
            var list = new List<Kategorija>();
            await using var conn = new MySqlConnection(_cs);
            await conn.OpenAsync();
            await using var cmd = new MySqlCommand(@"
                SELECT k.id, k.pavadinimas, COUNT(p.id) AS kiekis
                FROM kategorija k LEFT JOIN preke p ON p.kategorija_id = k.id
                GROUP BY k.id, k.pavadinimas
                ORDER BY k.id", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new Kategorija(r.GetUInt32(0), r.GetString(1), Convert.ToInt32(r.GetValue(2))));
            return list;
        }

        public async Task<List<Preke>> GetProductsAsync()
        {
            var list = new List<Preke>();
            await using var conn = new MySqlConnection(_cs);
            await conn.OpenAsync();
            await using var cmd = new MySqlCommand($@"
                SELECT p.id, p.kategorija_id, k.pavadinimas, p.pavadinimas, p.aprasymas, p.kaina, p.turis,
                       COALESCE(s.likutis, 0) AS likutis, {Sql.Discount} AS nuolaida
                FROM preke p
                JOIN kategorija k ON k.id = p.kategorija_id
                LEFT JOIN sandelio_irasas s ON s.preke_id = p.id
                ORDER BY p.id", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new Preke(
                    r.GetUInt32(0), r.GetUInt32(1), r.GetString(2), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    r.GetDecimal(5), r.GetDecimal(6),
                    Convert.ToInt32(r.GetValue(7)), Convert.ToInt32(r.GetValue(8))));
            return list;
        }
    }
}
