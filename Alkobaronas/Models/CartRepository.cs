using Alkobaronas.Models;
using MySqlConnector;

namespace Alkobaronas.Models
{
    public enum AddResult { Ok, NotFound, NotEnoughStock }
    public record AddOutcome(AddResult Result, int Available);
    public record OrderOutcome(bool Success, uint OrderId, decimal Total, string? Error);

    public class CartRepository
    {
        private readonly string _cs;

        public CartRepository(IConfiguration config) =>
            _cs = config.GetConnectionString("Default")
                  ?? throw new InvalidOperationException("Missing ConnectionStrings:Default");

        private async Task<MySqlConnection> OpenAsync()
        {
            var c = new MySqlConnection(_cs);
            await c.OpenAsync();
            return c;
        }

        /// <summary>krepselio_preke.klientas_id has an FK to klientas, so the row must exist.</summary>
        public async Task<bool> IsCustomerAsync(uint id)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand("SELECT 1 FROM klientas WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", id);
            return await cmd.ExecuteScalarAsync() != null;
        }

        private const string LinesSql = @"
            SELECT p.id, p.pavadinimas, kat.pavadinimas, p.turis, k.kiekis, p.kaina,
                   COALESCE(s.likutis, 0) AS likutis, {DISCOUNT} AS nuolaida
            FROM krepselio_preke k
            JOIN preke p ON p.id = k.preke_id
            JOIN kategorija kat ON kat.id = p.kategorija_id
            LEFT JOIN sandelio_irasas s ON s.preke_id = p.id
            WHERE k.klientas_id = @k
            ORDER BY k.id";

        private static CartLine ReadLine(MySqlDataReader r) => new(
            r.GetUInt32(0), r.GetString(1), r.GetString(2), r.GetDecimal(3),
            r.GetInt32(4), r.GetDecimal(5),
            NuolaidaProc: Convert.ToInt32(r.GetValue(7)),
            Likutis: Convert.ToInt32(r.GetValue(6)));

        private static string Lines(string suffix = "") =>
            LinesSql.Replace("{DISCOUNT}", Sql.Discount) + suffix;

        public async Task<List<CartLine>> GetCartAsync(uint klientasId)
        {
            await using var conn = await OpenAsync();
            return await ReadLinesAsync(conn, null, klientasId, "");
        }

        private static async Task<List<CartLine>> ReadLinesAsync(MySqlConnection conn, MySqlTransaction? tx,
                                                                 uint klientasId, string suffix)
        {
            var list = new List<CartLine>();
            await using var cmd = new MySqlCommand(Lines(suffix), conn, tx);
            cmd.Parameters.AddWithValue("@k", klientasId);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(ReadLine(r));
            return list;
        }

        public async Task<AddOutcome> AddAsync(uint klientasId, uint prekeId, int kiekis)
        {
            await using var conn = await OpenAsync();

            int stock;
            await using (var c1 = new MySqlCommand(@"
                SELECT COALESCE(s.likutis, 0) FROM preke p
                LEFT JOIN sandelio_irasas s ON s.preke_id = p.id WHERE p.id = @p", conn))
            {
                c1.Parameters.AddWithValue("@p", prekeId);
                var o = await c1.ExecuteScalarAsync();
                if (o == null) return new AddOutcome(AddResult.NotFound, 0);
                stock = Convert.ToInt32(o);
            }

            int existing;
            await using (var c2 = new MySqlCommand(
                "SELECT COALESCE(SUM(kiekis), 0) FROM krepselio_preke WHERE klientas_id = @k AND preke_id = @p", conn))
            {
                c2.Parameters.AddWithValue("@k", klientasId);
                c2.Parameters.AddWithValue("@p", prekeId);
                existing = Convert.ToInt32(await c2.ExecuteScalarAsync());
            }

            if (existing + kiekis > stock)
                return new AddOutcome(AddResult.NotEnoughStock, Math.Max(stock - existing, 0));

            await using var ins = new MySqlCommand(@"
                INSERT INTO krepselio_preke (klientas_id, preke_id, kiekis) VALUES (@k, @p, @q)
                ON DUPLICATE KEY UPDATE kiekis = kiekis + VALUES(kiekis)", conn);
            ins.Parameters.AddWithValue("@k", klientasId);
            ins.Parameters.AddWithValue("@p", prekeId);
            ins.Parameters.AddWithValue("@q", kiekis);
            await ins.ExecuteNonQueryAsync();
            return new AddOutcome(AddResult.Ok, stock - existing - kiekis);
        }

        /// <summary>+1 / -1 from the cart page. Going to 0 removes the line; going above stock is ignored.</summary>
        public async Task ChangeQuantityAsync(uint klientasId, uint prekeId, int delta)
        {
            await using var conn = await OpenAsync();
            int current, stock;
            await using (var c = new MySqlCommand(@"
                SELECT k.kiekis, COALESCE(s.likutis, 0)
                FROM krepselio_preke k LEFT JOIN sandelio_irasas s ON s.preke_id = k.preke_id
                WHERE k.klientas_id = @k AND k.preke_id = @p", conn))
            {
                c.Parameters.AddWithValue("@k", klientasId);
                c.Parameters.AddWithValue("@p", prekeId);
                await using var r = await c.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return;
                current = r.GetInt32(0);
                stock = Convert.ToInt32(r.GetValue(1));
            }

            var next = current + delta;
            if (next <= 0) { await RemoveAsync(klientasId, prekeId); return; }
            if (next > stock) return;

            await using var u = new MySqlCommand(
                "UPDATE krepselio_preke SET kiekis = @q WHERE klientas_id = @k AND preke_id = @p", conn);
            u.Parameters.AddWithValue("@q", next);
            u.Parameters.AddWithValue("@k", klientasId);
            u.Parameters.AddWithValue("@p", prekeId);
            await u.ExecuteNonQueryAsync();
        }

        public async Task RemoveAsync(uint klientasId, uint prekeId)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(
                "DELETE FROM krepselio_preke WHERE klientas_id = @k AND preke_id = @p", conn);
            cmd.Parameters.AddWithValue("@k", klientasId);
            cmd.Parameters.AddWithValue("@p", prekeId);
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// Cart -> order in one transaction: checks stock, writes uzsakymas + uzsakymo_preke
        /// (price frozen at order time), decrements stock and empties the cart.
        /// </summary>
        public async Task<OrderOutcome> PlaceOrderAsync(uint klientasId, string paymentMethod, string? notes)
        {
            await using var conn = await OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            string address;
            await using (var a = new MySqlCommand(
                "SELECT pristatymo_adresas, miestas FROM klientas WHERE id = @id", conn, tx))
            {
                a.Parameters.AddWithValue("@id", klientasId);
                await using var r = await a.ExecuteReaderAsync();
                if (!await r.ReadAsync())
                    return new OrderOutcome(false, 0, 0, "Please add a delivery address first.");
                address = $"{r.GetString(0)}, {r.GetString(1)}";
            }
            if (address.Length > 255) address = address[..255];

            // FOR UPDATE locks the cart + stock rows until commit, so two orders can't oversell
            var lines = await ReadLinesAsync(conn, tx, klientasId, " FOR UPDATE");
            if (lines.Count == 0)
                return new OrderOutcome(false, 0, 0, "Your cart is empty.");

            foreach (var l in lines)
                if (l.Kiekis > l.Likutis)
                    return new OrderOutcome(false, 0, 0,
                        $"Not enough stock for {l.Pavadinimas} (only {l.Likutis} left). Please adjust your cart.");

            var total = lines.Sum(l => l.Suma);

            uint orderId;
            await using (var o = new MySqlCommand(@"
                INSERT INTO uzsakymas (klientas_id, bendra_suma, pristatymo_adresas, apmokejimo_budas, pastabos)
                VALUES (@k, @t, @a, @b, @n)", conn, tx))
            {
                o.Parameters.AddWithValue("@k", klientasId);
                o.Parameters.AddWithValue("@t", total);
                o.Parameters.AddWithValue("@a", address);
                o.Parameters.AddWithValue("@b", paymentMethod);
                o.Parameters.AddWithValue("@n", string.IsNullOrWhiteSpace(notes) ? DBNull.Value : notes.Trim());
                await o.ExecuteNonQueryAsync();
                orderId = (uint)o.LastInsertedId;
            }

            foreach (var l in lines)
            {
                await using (var i = new MySqlCommand(@"
                    INSERT INTO uzsakymo_preke (uzsakymas_id, preke_id, kiekis, vieneto_kaina)
                    VALUES (@o, @p, @q, @v)", conn, tx))
                {
                    i.Parameters.AddWithValue("@o", orderId);
                    i.Parameters.AddWithValue("@p", l.PrekeId);
                    i.Parameters.AddWithValue("@q", l.Kiekis);
                    i.Parameters.AddWithValue("@v", l.VienetoKaina);
                    await i.ExecuteNonQueryAsync();
                }
                await using var s = new MySqlCommand(@"
                    UPDATE sandelio_irasas SET likutis = likutis - @q, paskutinio_atnaujinimo_data = CURRENT_DATE
                    WHERE preke_id = @p", conn, tx);
                s.Parameters.AddWithValue("@q", l.Kiekis);
                s.Parameters.AddWithValue("@p", l.PrekeId);
                await s.ExecuteNonQueryAsync();
            }

            await using (var d = new MySqlCommand("DELETE FROM krepselio_preke WHERE klientas_id = @k", conn, tx))
            {
                d.Parameters.AddWithValue("@k", klientasId);
                await d.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return new OrderOutcome(true, orderId, total, null);
        }
    }
}
