using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace Alkobaronas.Controllers
{
    /// <summary>
    /// Employee page: add / edit / delete products, schedule promotions and list the buyers.
    /// Uses the SAME MySQL database (phpMyAdmin) and tables as HomeProviderController:
    /// kategorija, preke, sandelio_irasas, nuolaida, naudotojas, klientas, uzsakymas, uzsakymo_preke.
    /// </summary>
    public class EmployeeController : Controller
    {
        private readonly string _connectionString;
        private readonly IWebHostEnvironment _env;

        public EmployeeController(IConfiguration configuration, IWebHostEnvironment env)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Missing DefaultConnection");
            _env = env;
        }

        // ===================== PAGES =====================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = new EmployeeHomeViewModel { Today = DateOnly.FromDateTime(DateTime.Today) };

            try
            {
                await using var conn = await OpenAsync();
                vm.Categories = await ReadCategoriesAsync(conn);
                vm.Products = await ReadProductsAsync(conn);
                vm.Discounts = await ReadDiscountsAsync(conn);
            }
            catch (Exception ex)
            {
                vm.DbError = ex.Message;
            }

            return View(vm);
        }

        /// <summary>Everyone who has placed an order, with the products they bought.</summary>
        [HttpGet]
        public async Task<IActionResult> UserList()
        {
            var buyers = new List<BuyerItem>();
            try
            {
                await using var conn = await OpenAsync();
                buyers = await ReadBuyersAsync(conn);
            }
            catch (Exception ex)
            {
                ViewBag.DbError = ex.Message;
            }

            return View(buyers);
        }

        /// <summary>
        /// Connection test (Development only): open /Employee/DbCheck in the browser.
        /// Shows whether MySQL answers, the server version, which expected tables exist
        /// and whether preke.didmenine_kaina exists.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> DbCheck()
        {
            if (!_env.IsDevelopment()) return NotFound();

            var expected = new[]
            {
                "naudotojas", "klientas", "kategorija", "preke", "nuolaida", "sandelio_irasas",
                "uzsakymas", "uzsakymo_preke", "papildymas", "papildymo_preke"
            };

            try
            {
                await using var conn = await OpenAsync();

                var tables = new List<string>();
                await using (var cmd = new MySqlCommand("SHOW TABLES", conn))
                await using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                        tables.Add(reader.GetString(0));
                }

                long hasBulk;
                await using (var colCmd = new MySqlCommand(@"
                    SELECT COUNT(*) FROM information_schema.columns
                    WHERE table_schema = DATABASE() AND table_name = 'preke' AND column_name = 'didmenine_kaina'", conn))
                {
                    hasBulk = Convert.ToInt64(await colCmd.ExecuteScalarAsync());
                }

                return Ok(new
                {
                    connected = true,
                    server = conn.ServerVersion,
                    database = conn.Database,
                    tables,
                    missingTables = expected.Where(e => !tables.Contains(e, StringComparer.OrdinalIgnoreCase)).ToList(),
                    prekeHasDidmenineKaina = hasBulk > 0
                });
            }
            catch (Exception ex)
            {
                return Ok(new { connected = false, error = ex.Message });
            }
        }

        // ===================== PRODUCTS =====================

        /// <summary>Creates a product (Id = 0) or updates an existing one.</summary>
        [HttpPost]
        public async Task<IActionResult> SaveProduct([FromBody] SaveProductRequest? req)
        {
            if (req == null)
                return BadRequest(new { message = "Neteisinga užklausos struktūra." });

            var name = req.Pavadinimas?.Trim() ?? string.Empty;
            if (name.Length == 0)
                return BadRequest(new { message = "Įveskite prekės pavadinimą." });
            if (name.Length > 150)
                return BadRequest(new { message = "Pavadinimas per ilgas (daugiausia 150 simbolių)." });
            if (req.Kaina <= 0)
                return BadRequest(new { message = "Kaina turi būti didesnė už 0." });
            if (req.DidmenineKaina < 0)
                return BadRequest(new { message = "Didmeninė kaina negali būti neigiama." });
            if (req.Turis <= 0)
                return BadRequest(new { message = "Tūris turi būti didesnis už 0." });
            if (req.Likutis < 0 || req.MinimalusLikutis < 0)
                return BadRequest(new { message = "Likutis ir minimalus likutis negali būti neigiami." });

            var description = string.IsNullOrWhiteSpace(req.Aprasymas) ? null : req.Aprasymas.Trim();

            try
            {
                await using var conn = await OpenAsync();
                await using var tx = await conn.BeginTransactionAsync();

                try
                {
                    // 1. category (existing one, or a new one typed by the employee)
                    uint categoryId;
                    var newCategory = req.NaujaKategorija?.Trim();
                    if (!string.IsNullOrEmpty(newCategory))
                    {
                        if (newCategory.Length > 100)
                        {
                            await tx.RollbackAsync();
                            return BadRequest(new { message = "Kategorijos pavadinimas per ilgas (daugiausia 100 simbolių)." });
                        }

                        await using var find = Cmd(conn, tx,
                            "SELECT id FROM kategorija WHERE pavadinimas = @n LIMIT 1", ("@n", newCategory));
                        var found = await find.ExecuteScalarAsync();
                        if (found != null && found != DBNull.Value)
                        {
                            categoryId = Convert.ToUInt32(found);
                        }
                        else
                        {
                            await using var ins = Cmd(conn, tx,
                                "INSERT INTO kategorija (pavadinimas) VALUES (@n); SELECT LAST_INSERT_ID();",
                                ("@n", newCategory));
                            categoryId = Convert.ToUInt32(await ins.ExecuteScalarAsync());
                        }
                    }
                    else
                    {
                        await using var chk = Cmd(conn, tx,
                            "SELECT COUNT(*) FROM kategorija WHERE id = @id", ("@id", req.KategorijaId));
                        if (Convert.ToInt64(await chk.ExecuteScalarAsync()) == 0)
                        {
                            await tx.RollbackAsync();
                            return BadRequest(new { message = "Pasirinkite kategoriją arba įveskite naują." });
                        }
                        categoryId = req.KategorijaId;
                    }

                    // 2. product row
                    uint productId = req.Id;
                    if (productId == 0)
                    {
                        await using var ins = Cmd(conn, tx, @"
                            INSERT INTO preke (kategorija_id, pavadinimas, aprasymas, kaina, didmenine_kaina, turis)
                            VALUES (@kat, @pav, @apr, @kaina, @did, @turis);
                            SELECT LAST_INSERT_ID();",
                            ("@kat", categoryId), ("@pav", name), ("@apr", description),
                            ("@kaina", req.Kaina), ("@did", req.DidmenineKaina), ("@turis", req.Turis));
                        productId = Convert.ToUInt32(await ins.ExecuteScalarAsync());
                    }
                    else
                    {
                        await using var chk = Cmd(conn, tx, "SELECT COUNT(*) FROM preke WHERE id = @id", ("@id", productId));
                        if (Convert.ToInt64(await chk.ExecuteScalarAsync()) == 0)
                        {
                            await tx.RollbackAsync();
                            return NotFound(new { message = "Prekė nerasta (galbūt ją jau ištrynė kitas darbuotojas)." });
                        }

                        await using var upd = Cmd(conn, tx, @"
                            UPDATE preke
                            SET kategorija_id = @kat, pavadinimas = @pav, aprasymas = @apr,
                                kaina = @kaina, didmenine_kaina = @did, turis = @turis
                            WHERE id = @id",
                            ("@kat", categoryId), ("@pav", name), ("@apr", description),
                            ("@kaina", req.Kaina), ("@did", req.DidmenineKaina), ("@turis", req.Turis),
                            ("@id", productId));
                        await upd.ExecuteNonQueryAsync();
                    }

                    // 3. warehouse record (same upsert pattern as HomeProviderController; preke_id is UNIQUE)
                    await using (var stock = Cmd(conn, tx, @"
                        INSERT INTO sandelio_irasas (preke_id, likutis, minimalus_likutis, paskutinio_atnaujinimo_data)
                        VALUES (@id, @likutis, @min, CURRENT_DATE)
                        ON DUPLICATE KEY UPDATE
                            likutis = VALUES(likutis),
                            minimalus_likutis = VALUES(minimalus_likutis),
                            paskutinio_atnaujinimo_data = CURRENT_DATE;",
                        ("@id", productId), ("@likutis", req.Likutis), ("@min", req.MinimalusLikutis)))
                    {
                        await stock.ExecuteNonQueryAsync();
                    }

                    await tx.CommitAsync();
                    return Ok(new { ok = true, id = productId });
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync();
                    return StatusCode(500, new { message = ex.Message });
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Duomenų bazės klaida: " + ex.Message });
            }
        }

        /// <summary>
        /// Deletes a product. By the schema the database itself removes its warehouse record, promotions,
        /// cart rows and subscriptions (ON DELETE CASCADE). Restock lines (papildymo_preke) are RESTRICT,
        /// so they are removed here first. A product that was already sold (uzsakymo_preke, RESTRICT) cannot
        /// be deleted - the order history must stay intact.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> DeleteProduct([FromBody] IdRequest? req)
        {
            if (req == null || req.Id == 0)
                return BadRequest(new { message = "Nenurodytas prekės ID." });

            try
            {
                await using var conn = await OpenAsync();
                await using var tx = await conn.BeginTransactionAsync();

                try
                {
                    await using (var chk = Cmd(conn, tx, "SELECT COUNT(*) FROM preke WHERE id = @id", ("@id", req.Id)))
                    {
                        if (Convert.ToInt64(await chk.ExecuteScalarAsync()) == 0)
                        {
                            await tx.RollbackAsync();
                            return NotFound(new { message = "Prekė nerasta (galbūt ji jau ištrinta)." });
                        }
                    }

                    await ExecAsync(conn, tx, "DELETE FROM papildymo_preke WHERE preke_id = @id", ("@id", req.Id));
                    await ExecAsync(conn, tx, "DELETE FROM preke WHERE id = @id", ("@id", req.Id));

                    await tx.CommitAsync();
                    return Ok(new { ok = true });
                }
                catch (MySqlException ex) when (ex.Number == 1451 || ex.Number == 1217)
                {
                    // 1451 / 1217: another table still references this product (a customer has bought it)
                    await tx.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Šios prekės ištrinti negalima, nes ji jau yra klientų užsakymuose (užsakymų istorija turi išlikti). Vietoj trynimo galite nustatyti likutį 0."
                    });
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync();
                    return StatusCode(500, new { message = ex.Message });
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Duomenų bazės klaida: " + ex.Message });
            }
        }

        // ===================== PROMOTIONS (nuolaida) =====================

        /// <summary>Creates a promotion (Id = 0) or updates an existing one.</summary>
        [HttpPost]
        public async Task<IActionResult> SaveDiscount([FromBody] SaveDiscountRequest? req)
        {
            if (req == null)
                return BadRequest(new { message = "Neteisinga užklausos struktūra." });
            if (req.Procentas < 1 || req.Procentas > 90)
                return BadRequest(new { message = "Nuolaida turi būti nuo 1% iki 90%." });
            if (req.PradziosData == default || req.PabaigosData == default)
                return BadRequest(new { message = "Pasirinkite pradžios ir pabaigos datas." });
            if (req.PabaigosData < req.PradziosData)
                return BadRequest(new { message = "Pabaigos data negali būti ankstesnė už pradžios datą." });

            bool forCategory = string.Equals(req.TaikomaTipas, "category", StringComparison.OrdinalIgnoreCase);
            uint targetId = forCategory ? req.KategorijaId : req.PrekeId;
            if (targetId == 0)
                return BadRequest(new { message = forCategory ? "Pasirinkite kategoriją." : "Pasirinkite prekę." });

            var start = req.PradziosData.ToDateTime(TimeOnly.MinValue);
            var end = req.PabaigosData.ToDateTime(TimeOnly.MinValue);

            try
            {
                await using var conn = await OpenAsync();

                await using (var exists = Cmd(conn, null,
                    forCategory ? "SELECT COUNT(*) FROM kategorija WHERE id = @t" : "SELECT COUNT(*) FROM preke WHERE id = @t",
                    ("@t", targetId)))
                {
                    if (Convert.ToInt64(await exists.ExecuteScalarAsync()) == 0)
                        return NotFound(new { message = forCategory ? "Kategorija nerasta." : "Prekė nerasta." });
                }

                // the same product (or the same category) cannot have two ENABLED promotions on the same days
                if (req.Aktyvi)
                {
                    var targetColumn = forCategory ? "kategorija_id" : "preke_id";
                    await using var clash = Cmd(conn, null, $@"
                        SELECT COUNT(*) FROM nuolaida
                        WHERE id <> @id AND aktyvumas = TRUE AND {targetColumn} = @t
                          AND galioja_nuo <= @end AND galioja_iki >= @start",
                        ("@id", req.Id), ("@t", targetId), ("@start", start), ("@end", end));
                    if (Convert.ToInt64(await clash.ExecuteScalarAsync()) > 0)
                        return Conflict(new { message = "Šiai prekei/kategorijai jau yra įjungta akcija kai kuriomis iš šių dienų. Pakeiskite datas arba redaguokite esamą akciją." });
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
                    await using var chk = Cmd(conn, null, "SELECT COUNT(*) FROM nuolaida WHERE id = @id", ("@id", req.Id));
                    if (Convert.ToInt64(await chk.ExecuteScalarAsync()) == 0)
                        return NotFound(new { message = "Akcija nerasta (galbūt ji jau ištrinta)." });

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

                return Ok(new { ok = true });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Duomenų bazės klaida: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> DeleteDiscount([FromBody] IdRequest? req)
        {
            if (req == null || req.Id == 0)
                return BadRequest(new { message = "Nenurodytas akcijos ID." });

            try
            {
                await using var conn = await OpenAsync();
                await ExecAsync(conn, null, "DELETE FROM nuolaida WHERE id = @id", ("@id", req.Id));
                return Ok(new { ok = true });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Duomenų bazės klaida: " + ex.Message });
            }
        }

        // ===================== database helpers =====================

        private async Task<MySqlConnection> OpenAsync()
        {
            var conn = new MySqlConnection(_connectionString);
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

        private static MySqlCommand Cmd(MySqlConnection conn, MySqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
        {
            var cmd = new MySqlCommand(sql, conn, tx);
            foreach (var (name, value) in parameters)
                cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }

        private static async Task ExecAsync(MySqlConnection conn, MySqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
        {
            await using var cmd = Cmd(conn, tx, sql, parameters);
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task<List<CategoryItem>> ReadCategoriesAsync(MySqlConnection conn)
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

        private static async Task<List<InventoryProductItem>> ReadProductsAsync(MySqlConnection conn)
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

        private static async Task<List<DiscountItem>> ReadDiscountsAsync(MySqlConnection conn)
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
        private static async Task<List<BuyerItem>> ReadBuyersAsync(MySqlConnection conn)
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
