using Alkobaronas.Models;
using MySqlConnector;

namespace Alkobaronas.Data
{
    /// <summary>Result of a write operation: HTTP status + JSON body (returned by the Employee controllers).</summary>
    public record DbResult(int Status, object Body)
    {
        public static DbResult Ok(object? body = null) => new(200, body ?? new { ok = true });
        public static DbResult Bad(string message) => new(400, new { message });
        public static DbResult NotFound(string message) => new(404, new { message });
        public static DbResult Conflict(string message) => new(409, new { message });
        public static DbResult Error(string message) => new(500, new { message });
    }

    /// <summary>
    /// All MySQL access of the Employee pages (tables: kategorija, preke, sandelio_irasas, nuolaida,
    /// papildymo_preke, naudotojas, klientas, uzsakymas, uzsakymo_preke).
    /// The Employee controllers stay thin and call these methods.
    /// </summary>
    public static class EmployeeDb
    {
        // ===================== connection helpers =====================

        public static async Task<MySqlConnection> OpenAsync(string connectionString)
        {
            var conn = new MySqlConnection(connectionString);
            try
            {
                await conn.OpenAsync();
                return conn;
            }
            catch
            {
                await conn.DisposeAsync();
                throw;
            }
        }

        public static MySqlCommand Cmd(MySqlConnection conn, MySqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
        {
            var cmd = new MySqlCommand(sql, conn, tx);
            foreach (var (name, value) in parameters)
                cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }

        public static async Task<int> ExecAsync(MySqlConnection conn, MySqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
        {
            await using var cmd = Cmd(conn, tx, sql, parameters);
            return await cmd.ExecuteNonQueryAsync();
        }

        private static async Task<long> CountAsync(MySqlConnection conn, MySqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
        {
            await using var cmd = Cmd(conn, tx, sql, parameters);
            return Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }

        // ===================== PRODUCTS =====================

        /// <summary>Creates a product (create = true) or updates an existing one (create = false).</summary>
        public static async Task<DbResult> SaveProductAsync(string connectionString, SaveProductRequest? req, bool create)
        {
            if (req == null)
                return DbResult.Bad("Neteisinga užklausos struktūra.");

            var name = req.Pavadinimas?.Trim() ?? string.Empty;
            if (name.Length == 0) return DbResult.Bad("Įveskite prekės pavadinimą.");
            if (name.Length > 150) return DbResult.Bad("Pavadinimas per ilgas (daugiausia 150 simbolių).");
            if (req.Kaina <= 0) return DbResult.Bad("Kaina turi būti didesnė už 0.");
            if (req.DidmenineKaina < 0) return DbResult.Bad("Didmeninė kaina negali būti neigiama.");
            if (req.Turis <= 0) return DbResult.Bad("Tūris turi būti didesnis už 0.");
            if (req.Likutis < 0 || req.MinimalusLikutis < 0) return DbResult.Bad("Likutis ir minimalus likutis negali būti neigiami.");
            if (!create && req.Id == 0) return DbResult.Bad("Nenurodytas redaguojamos prekės ID.");

            var description = string.IsNullOrWhiteSpace(req.Aprasymas) ? null : req.Aprasymas.Trim();

            try
            {
                await using var conn = await OpenAsync(connectionString);
                await using var tx = await conn.BeginTransactionAsync();
                try
                {
                    if (await CountAsync(conn, tx, "SELECT COUNT(*) FROM kategorija WHERE id = @id", ("@id", req.KategorijaId)) == 0)
                    {
                        await tx.RollbackAsync();
                        return DbResult.Bad("Pasirinkite kategoriją.");
                    }

                    uint productId;
                    if (create)
                    {
                        await using var ins = Cmd(conn, tx, @"
                            INSERT INTO preke (kategorija_id, pavadinimas, aprasymas, kaina, didmenine_kaina, turis)
                            VALUES (@kat, @pav, @apr, @kaina, @did, @turis);
                            SELECT LAST_INSERT_ID();",
                            ("@kat", req.KategorijaId), ("@pav", name), ("@apr", description),
                            ("@kaina", req.Kaina), ("@did", req.DidmenineKaina), ("@turis", req.Turis));
                        productId = Convert.ToUInt32(await ins.ExecuteScalarAsync());
                    }
                    else
                    {
                        productId = req.Id;
                        if (await CountAsync(conn, tx, "SELECT COUNT(*) FROM preke WHERE id = @id", ("@id", productId)) == 0)
                        {
                            await tx.RollbackAsync();
                            return DbResult.NotFound("Prekė nerasta (galbūt ją jau ištrynė kitas darbuotojas).");
                        }

                        await ExecAsync(conn, tx, @"
                            UPDATE preke
                            SET kategorija_id = @kat, pavadinimas = @pav, aprasymas = @apr,
                                kaina = @kaina, didmenine_kaina = @did, turis = @turis
                            WHERE id = @id",
                            ("@kat", req.KategorijaId), ("@pav", name), ("@apr", description),
                            ("@kaina", req.Kaina), ("@did", req.DidmenineKaina), ("@turis", req.Turis),
                            ("@id", productId));
                    }

                    // warehouse record (preke_id is UNIQUE) - same upsert pattern as HomeProviderController
                    await ExecAsync(conn, tx, @"
                        INSERT INTO sandelio_irasas (preke_id, likutis, minimalus_likutis, paskutinio_atnaujinimo_data)
                        VALUES (@id, @likutis, @min, CURRENT_DATE)
                        ON DUPLICATE KEY UPDATE
                            likutis = VALUES(likutis),
                            minimalus_likutis = VALUES(minimalus_likutis),
                            paskutinio_atnaujinimo_data = CURRENT_DATE;",
                        ("@id", productId), ("@likutis", req.Likutis), ("@min", req.MinimalusLikutis));

                    await tx.CommitAsync();
                    return DbResult.Ok(new { ok = true, id = productId });
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync();
                    return DbResult.Error(ex.Message);
                }
            }
            catch (Exception ex)
            {
                return DbResult.Error("Duomenų bazės klaida: " + ex.Message);
            }
        }

        /// <summary>
        /// Deletes a product. The database removes its warehouse record, promotions, cart rows and
        /// subscriptions itself (ON DELETE CASCADE); restock lines (papildymo_preke) are RESTRICT, so they go first.
        /// A product that was already sold (uzsakymo_preke, RESTRICT) cannot be deleted.
        /// </summary>
        public static async Task<DbResult> DeleteProductAsync(string connectionString, uint id)
        {
            if (id == 0) return DbResult.Bad("Nenurodytas prekės ID.");

            try
            {
                await using var conn = await OpenAsync(connectionString);
                await using var tx = await conn.BeginTransactionAsync();
                try
                {
                    if (await CountAsync(conn, tx, "SELECT COUNT(*) FROM preke WHERE id = @id", ("@id", id)) == 0)
                    {
                        await tx.RollbackAsync();
                        return DbResult.NotFound("Prekė nerasta (galbūt ji jau ištrinta).");
                    }

                    await ExecAsync(conn, tx, "DELETE FROM papildymo_preke WHERE preke_id = @id", ("@id", id));
                    await ExecAsync(conn, tx, "DELETE FROM preke WHERE id = @id", ("@id", id));

                    await tx.CommitAsync();
                    return DbResult.Ok();
                }
                catch (MySqlException ex) when (ex.Number == 1451 || ex.Number == 1217)
                {
                    await tx.RollbackAsync();
                    return DbResult.Conflict("Šios prekės ištrinti negalima, nes ji jau yra klientų užsakymuose (užsakymų istorija turi išlikti). Vietoj trynimo galite nustatyti likutį 0.");
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync();
                    return DbResult.Error(ex.Message);
                }
            }
            catch (Exception ex)
            {
                return DbResult.Error("Duomenų bazės klaida: " + ex.Message);
            }
        }

        // ===================== PROMOTIONS (nuolaida) =====================

        /// <summary>Creates (Id = 0) or updates a promotion for one product (forCategory = false) or for a whole category.</summary>
        public static async Task<DbResult> SaveDiscountAsync(string connectionString, SaveDiscountRequest? req, bool forCategory)
        {
            if (req == null) return DbResult.Bad("Neteisinga užklausos struktūra.");
            if (req.Procentas < 1 || req.Procentas > 90) return DbResult.Bad("Nuolaida turi būti nuo 1% iki 90%.");
            if (req.PradziosData == default || req.PabaigosData == default) return DbResult.Bad("Pasirinkite pradžios ir pabaigos datas.");
            if (req.PabaigosData < req.PradziosData) return DbResult.Bad("Pabaigos data negali būti ankstesnė už pradžios datą.");

            uint targetId = forCategory ? req.KategorijaId : req.PrekeId;
            if (targetId == 0) return DbResult.Bad(forCategory ? "Pasirinkite kategoriją." : "Pasirinkite prekę.");

            var start = req.PradziosData.ToDateTime(TimeOnly.MinValue);
            var end = req.PabaigosData.ToDateTime(TimeOnly.MinValue);
            var targetColumn = forCategory ? "kategorija_id" : "preke_id";

            try
            {
                await using var conn = await OpenAsync(connectionString);

                var exists = await CountAsync(conn, null,
                    forCategory ? "SELECT COUNT(*) FROM kategorija WHERE id = @t" : "SELECT COUNT(*) FROM preke WHERE id = @t",
                    ("@t", targetId));
                if (exists == 0) return DbResult.NotFound(forCategory ? "Kategorija nerasta." : "Prekė nerasta.");

                // the same product (or the same category) cannot have two ENABLED promotions on the same days
                if (req.Aktyvi)
                {
                    var clashes = await CountAsync(conn, null, $@"
                        SELECT COUNT(*) FROM nuolaida
                        WHERE id <> @id AND aktyvumas = TRUE AND {targetColumn} = @t
                          AND galioja_nuo <= @end AND galioja_iki >= @start",
                        ("@id", req.Id), ("@t", targetId), ("@start", start), ("@end", end));
                    if (clashes > 0)
                        return DbResult.Conflict("Šiai prekei/kategorijai jau yra įjungta akcija kai kuriomis iš šių dienų. Pakeiskite datas arba redaguokite esamą akciją.");
                }

                object? productParam = forCategory ? null : targetId;
                object? categoryParam = forCategory ? targetId : null;

                if (req.Id == 0)
                {
                    await ExecAsync(conn, null, @"
                        INSERT INTO nuolaida (kategorija_id, preke_id, galioja_nuo, dydis_proc, galioja_iki, aktyvumas)
                        VALUES (@kat, @preke, @start, @proc, @end, @akt)",
                        ("@kat", categoryParam), ("@preke", productParam),
                        ("@start", start), ("@proc", req.Procentas), ("@end", end), ("@akt", req.Aktyvi));
                }
                else
                {
                    if (await CountAsync(conn, null, "SELECT COUNT(*) FROM nuolaida WHERE id = @id", ("@id", req.Id)) == 0)
                        return DbResult.NotFound("Akcija nerasta (galbūt ji jau ištrinta).");

                    // the table triggers require exactly one of kategorija_id / preke_id to be set
                    await ExecAsync(conn, null, @"
                        UPDATE nuolaida
                        SET kategorija_id = @kat, preke_id = @preke,
                            galioja_nuo = @start, dydis_proc = @proc, galioja_iki = @end, aktyvumas = @akt
                        WHERE id = @id",
                        ("@kat", categoryParam), ("@preke", productParam),
                        ("@start", start), ("@proc", req.Procentas), ("@end", end), ("@akt", req.Aktyvi),
                        ("@id", req.Id));
                }

                return DbResult.Ok();
            }
            catch (Exception ex)
            {
                return DbResult.Error("Duomenų bazės klaida: " + ex.Message);
            }
        }

        /// <summary>Deletes a promotion, but only if it really is a product promotion (forCategory = false) or a category one.</summary>
        public static async Task<DbResult> DeleteDiscountAsync(string connectionString, uint id, bool forCategory)
        {
            if (id == 0) return DbResult.Bad("Nenurodytas akcijos ID.");
            var targetColumn = forCategory ? "kategorija_id" : "preke_id";

            try
            {
                await using var conn = await OpenAsync(connectionString);
                var rows = await ExecAsync(conn, null, $"DELETE FROM nuolaida WHERE id = @id AND {targetColumn} IS NOT NULL", ("@id", id));
                return rows == 0 ? DbResult.NotFound("Akcija nerasta (galbūt ji jau ištrinta).") : DbResult.Ok();
            }
            catch (Exception ex)
            {
                return DbResult.Error("Duomenų bazės klaida: " + ex.Message);
            }
        }

        // ===================== READS =====================

        public static async Task<List<CategoryItem>> ReadCategoriesAsync(MySqlConnection conn)
        {
            var list = new List<CategoryItem>();
            await using var cmd = new MySqlCommand("SELECT id, pavadinimas FROM kategorija ORDER BY id", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new CategoryItem
                {
                    Id = reader.GetUInt32("id"),
                    Pavadinimas = reader.GetString("pavadinimas")
                });
            }
            return list;
        }

        public static async Task<List<InventoryProductItem>> ReadProductsAsync(MySqlConnection conn)
        {
            const string sql = @"
                SELECT p.id, p.kategorija_id, k.pavadinimas AS kategorija,
                       p.pavadinimas, p.aprasymas, p.kaina, p.didmenine_kaina, p.turis,
                       COALESCE(s.likutis, 0) AS likutis,
                       COALESCE(s.minimalus_likutis, 0) AS minimalus_likutis
                FROM preke p
                INNER JOIN kategorija k ON k.id = p.kategorija_id
                LEFT JOIN sandelio_irasas s ON s.preke_id = p.id
                ORDER BY p.id;";

            var list = new List<InventoryProductItem>();
            await using var cmd = new MySqlCommand(sql, conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new InventoryProductItem
                {
                    Id = reader.GetUInt32("id"),
                    KategorijaId = reader.GetUInt32("kategorija_id"),
                    Kategorija = reader.GetString("kategorija"),
                    Pavadinimas = reader.GetString("pavadinimas"),
                    Aprasymas = reader.IsDBNull(reader.GetOrdinal("aprasymas")) ? null : reader.GetString("aprasymas"),
                    Kaina = reader.GetDecimal("kaina"),
                    DidmenineKaina = reader.GetDecimal("didmenine_kaina"),
                    Turis = reader.GetDecimal("turis"),
                    Likutis = reader.GetInt32("likutis"),
                    MinimalusLikutis = reader.GetInt32("minimalus_likutis")
                });
            }
            return list;
        }

        public static async Task<List<DiscountItem>> ReadDiscountsAsync(MySqlConnection conn)
        {
            const string sql = @"
                SELECT n.id, n.kategorija_id, n.preke_id, n.galioja_nuo, n.dydis_proc, n.galioja_iki, n.aktyvumas,
                       COALESCE(p.pavadinimas, k.pavadinimas, '') AS taikoma
                FROM nuolaida n
                LEFT JOIN preke p ON p.id = n.preke_id
                LEFT JOIN kategorija k ON k.id = n.kategorija_id
                ORDER BY n.galioja_nuo, n.id;";

            var list = new List<DiscountItem>();
            await using var cmd = new MySqlCommand(sql, conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                int prekeOrd = reader.GetOrdinal("preke_id");
                int katOrd = reader.GetOrdinal("kategorija_id");
                list.Add(new DiscountItem
                {
                    Id = reader.GetUInt32("id"),
                    Procentas = reader.GetInt32("dydis_proc"),
                    PradziosData = DateOnly.FromDateTime(reader.GetDateTime("galioja_nuo")),
                    PabaigosData = DateOnly.FromDateTime(reader.GetDateTime("galioja_iki")),
                    Aktyvi = reader.GetBoolean("aktyvumas"),
                    PrekeId = reader.IsDBNull(prekeOrd) ? null : reader.GetUInt32(prekeOrd),
                    KategorijaId = reader.IsDBNull(katOrd) ? null : reader.GetUInt32(katOrd),
                    Taikoma = reader.GetString("taikoma")
                });
            }
            return list;
        }

        /// <summary>Customers that have at least one order, with their orders and the products on them.</summary>
        public static async Task<List<BuyerItem>> ReadBuyersAsync(MySqlConnection conn)
        {
            const string sql = @"
                SELECT n.id AS klientas_id, n.vardas, n.pavarde, n.el_pastas, n.telefonas, k.miestas,
                       u.id AS uzsakymas_id, u.data, u.busena, u.bendra_suma, u.pristatymo_adresas, u.apmokejimo_budas,
                       up.kiekis, up.vieneto_kaina, p.pavadinimas AS preke
                FROM uzsakymas u
                INNER JOIN klientas k ON k.id = u.klientas_id
                INNER JOIN naudotojas n ON n.id = k.id
                LEFT JOIN uzsakymo_preke up ON up.uzsakymas_id = u.id
                LEFT JOIN preke p ON p.id = up.preke_id
                ORDER BY n.pavarde, n.vardas, n.id, u.data DESC, u.id DESC, p.pavadinimas;";

            var buyers = new Dictionary<uint, BuyerItem>();
            var orders = new Dictionary<uint, BuyerOrder>();
            var ordered = new List<BuyerItem>();   // keeps the SQL (Lithuanian collation) order

            await using var cmd = new MySqlCommand(sql, conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var buyerId = reader.GetUInt32("klientas_id");
                if (!buyers.TryGetValue(buyerId, out var buyer))
                {
                    int telOrd = reader.GetOrdinal("telefonas");
                    buyer = new BuyerItem
                    {
                        Id = buyerId,
                        Vardas = reader.GetString("vardas"),
                        Pavarde = reader.GetString("pavarde"),
                        ElPastas = reader.GetString("el_pastas"),
                        Telefonas = reader.IsDBNull(telOrd) ? null : reader.GetString(telOrd),
                        Miestas = reader.GetString("miestas")
                    };
                    buyers[buyerId] = buyer;
                    ordered.Add(buyer);
                }

                var orderId = reader.GetUInt32("uzsakymas_id");
                if (!orders.TryGetValue(orderId, out var order))
                {
                    order = new BuyerOrder
                    {
                        Id = orderId,
                        Data = reader.GetDateTime("data"),
                        Busena = reader.GetString("busena"),
                        ApmokejimoBudas = reader.GetString("apmokejimo_budas"),
                        Adresas = reader.GetString("pristatymo_adresas"),
                        BendraSuma = reader.GetDecimal("bendra_suma")
                    };
                    orders[orderId] = order;
                    buyer.Uzsakymai.Add(order);
                }

                int qtyOrd = reader.GetOrdinal("kiekis");
                if (!reader.IsDBNull(qtyOrd))
                {
                    int nameOrd = reader.GetOrdinal("preke");
                    order.Eilutes.Add(new BuyerOrderLine
                    {
                        Pavadinimas = reader.IsDBNull(nameOrd) ? "(prekė ištrinta)" : reader.GetString(nameOrd),
                        Kiekis = reader.GetInt32(qtyOrd),
                        VienetoKaina = reader.GetDecimal("vieneto_kaina")
                    });
                }
            }

            return ordered;
        }
    }
}
