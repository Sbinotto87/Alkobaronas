using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;

namespace Alkobaronas.Controllers
{
    public class ConfirmRecurringRequest
    {
        public uint Id { get; set; }
    }

    public class DueRecurringOrderDto
    {
        public uint Id { get; set; }
        public DateTime? Data { get; set; }
        public DateTime? PristatymoData { get; set; }
        public int BendrasKiekis { get; set; }
        public List<DueRecurringOrderItemDto> Items { get; set; } = new();
    }

    public class DueRecurringOrderItemDto
    {
        public uint PrekeId { get; set; }
        public string Pavadinimas { get; set; } = string.Empty;
        public int Kiekis { get; set; }
    }

    public class HomeProviderController : Controller
    {
        private readonly string _connectionString;

        public HomeProviderController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Missing DefaultConnection");
        }

        private static async Task<uint?> ResolveCurrentSupplierIdAsync(
            MySqlConnection conn,
            MySqlTransaction? tx,
            ClaimsPrincipal user)
        {
            var idClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!uint.TryParse(idClaim, out uint claimId) || claimId == 0)
                return null;

            var emailClaim = user.FindFirstValue(ClaimTypes.Email);
            var givenNameClaim = user.FindFirstValue(ClaimTypes.GivenName);
            var surnameClaim = user.FindFirstValue(ClaimTypes.Surname);

            const string sql = @"
                SELECT id
                FROM `naudotojas`
                WHERE id = @id
                  AND role = 'tiekejas'
                  AND (@email = '' OR el_pastas = @email)
                  AND (@vardas = '' OR vardas = @vardas)
                  AND (@pavarde = '' OR pavarde = @pavarde)
                LIMIT 1;";

            await using var cmd = new MySqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@id", claimId);
            cmd.Parameters.AddWithValue("@email", emailClaim?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@vardas", givenNameClaim?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@pavarde", surnameClaim?.Trim() ?? string.Empty);

            var result = await cmd.ExecuteScalarAsync();
            if (result == null || result == DBNull.Value)
                return null;

            return Convert.ToUInt32(result);
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = new ProviderHomeViewModel();

            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();

            await using (var catCmd = new MySqlCommand("SELECT id, pavadinimas FROM kategorija ORDER BY id", conn))
            await using (var reader = await catCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Categories.Add(new CategoryItem
                    {
                        Id = reader.GetUInt32("id"),
                        Pavadinimas = reader.GetString("pavadinimas")
                    });
                }
            }

            const string prodSql = @"
                SELECT p.id, p.kategorija_id, k.pavadinimas AS kategorija,
                       p.pavadinimas, p.aprasymas, p.kaina, p.didmenine_kaina, p.turis,
                       COALESCE(s.likutis, 0) AS likutis,
                       COALESCE(s.minimalus_likutis, 0) AS minimalus_likutis,
                       COALESCE(s.automatinis_papildymas, FALSE) AS automatinis_papildymas,
                       s.papildymo_periodiskumas, s.papildymo_kiekis
                FROM preke p
                INNER JOIN kategorija k ON k.id = p.kategorija_id
                LEFT JOIN sandelio_irasas s ON s.preke_id = p.id
                ORDER BY p.id;";

            await using (var prodCmd = new MySqlCommand(prodSql, conn))
            await using (var reader = await prodCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Products.Add(new InventoryProductItem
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
                        MinimalusLikutis = reader.GetInt32("minimalus_likutis"),
                        AutomatinisPapildymas = reader.GetBoolean("automatinis_papildymas"),
                        PapildymoPeriodiskumas = reader.IsDBNull(reader.GetOrdinal("papildymo_periodiskumas")) ? null : reader.GetString("papildymo_periodiskumas"),
                        PapildymoKiekis = reader.IsDBNull(reader.GetOrdinal("papildymo_kiekis")) ? null : reader.GetInt32("papildymo_kiekis")
                    });
                }
            }

            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> ModifyItem([FromBody] ModifyItemRequest? req)
        {
            if (req == null)
                return BadRequest(new { message = "Neteisinga užklausos struktūra (tuščias arba netinkamas JSON)." });

            if (req.Id == 0)
                return BadRequest(new { message = "Nenurodytas prekės ID." });

            if (req.Kaina < 0 || req.DidmenineKaina < 0 || req.Likutis < 0)
                return BadRequest(new { message = "Kaina, didmeninė kaina ir likutis negali būti neigiami." });

            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            try
            {
                await using (var cmd = new MySqlCommand("UPDATE preke SET kaina = @kaina, didmenine_kaina = @didmenineKaina WHERE id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@kaina", req.Kaina);
                    cmd.Parameters.AddWithValue("@didmenineKaina", req.DidmenineKaina);
                    cmd.Parameters.AddWithValue("@id", req.Id);
                    await cmd.ExecuteNonQueryAsync();
                }

                const string stockSql = @"
                    INSERT INTO sandelio_irasas (preke_id, likutis, paskutinio_atnaujinimo_data)
                    VALUES (@prekeId, @likutis, CURRENT_DATE)
                    ON DUPLICATE KEY UPDATE
                        likutis = VALUES(likutis),
                        paskutinio_atnaujinimo_data = CURRENT_DATE;";

                await using (var scmd = new MySqlCommand(stockSql, conn, tx))
                {
                    scmd.Parameters.AddWithValue("@prekeId", req.Id);
                    scmd.Parameters.AddWithValue("@likutis", req.Likutis);
                    await scmd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return Ok(new { ok = true });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> AddProduct([FromBody] AddProductRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Pavadinimas) || req.Kaina < 0 || req.DidmenineKaina < 0 || req.Turis <= 0 || req.Likutis < 0)
                return BadRequest(new { message = "Patikrinkite įvestus prekės laukus." });

            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            try
            {
                const string insertProd = @"
                    INSERT INTO preke (kategorija_id, pavadinimas, aprasymas, kaina, didmenine_kaina, turis)
                    VALUES (@katId, @pav, @apr, @kaina, @didmenineKaina, @turis);
                    SELECT LAST_INSERT_ID();";

                uint newId;
                await using (var cmd = new MySqlCommand(insertProd, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@katId", req.KategorijaId);
                    cmd.Parameters.AddWithValue("@pav", req.Pavadinimas.Trim());
                    cmd.Parameters.AddWithValue("@apr", (object?)req.Aprasymas ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@kaina", req.Kaina);
                    cmd.Parameters.AddWithValue("@didmenineKaina", req.DidmenineKaina);
                    cmd.Parameters.AddWithValue("@turis", req.Turis);
                    newId = Convert.ToUInt32(await cmd.ExecuteScalarAsync());
                }

                const string insertStock = @"
                    INSERT INTO sandelio_irasas (preke_id, likutis, minimalus_likutis, paskutinio_atnaujinimo_data)
                    VALUES (@prekeId, @likutis, @minLik, CURRENT_DATE);";

                await using (var scmd = new MySqlCommand(insertStock, conn, tx))
                {
                    scmd.Parameters.AddWithValue("@prekeId", newId);
                    scmd.Parameters.AddWithValue("@likutis", req.Likutis);
                    scmd.Parameters.AddWithValue("@minLik", req.MinimalusLikutis);
                    await scmd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return Ok(new { ok = true, id = newId });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> ScheduleRecurring([FromBody] RecurringOrderRequest req)
        {
            if (req.Items == null || req.Items.Count == 0 || req.EveryMonths < 1)
                return BadRequest(new { message = "Pasirinkite bent vieną prekę ir periodiškumą." });

            string periodText = req.EveryMonths == 1 ? "kas mėnesį" : $"kas {req.EveryMonths} mėn.";
            int totalQty = req.Items.Sum(i => i.Kiekis);

            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            try
            {
                var supplierId = await ResolveCurrentSupplierIdAsync(conn, tx, User);
                if (!supplierId.HasValue)
                {
                    await tx.RollbackAsync();
                    return Unauthorized(new { message = "Nepavyko patvirtinti prisijungusio tiekėjo paskyros." });
                }

                uint? firstStockId = null;

                foreach (var item in req.Items)
                {
                    const string updStock = @"
                INSERT INTO sandelio_irasas
                    (preke_id, likutis, automatinis_papildymas, papildymo_periodiskumas, papildymo_kiekis, paskutinio_atnaujinimo_data)
                VALUES
                    (@prekeId, @kiekis, TRUE, @period, @kiekis, CURRENT_DATE)
                ON DUPLICATE KEY UPDATE
                    automatinis_papildymas = TRUE,
                    papildymo_periodiskumas = @period,
                    papildymo_kiekis = @kiekis,
                    likutis = likutis + @kiekis,
                    paskutinio_atnaujinimo_data = CURRENT_DATE;
                SELECT id FROM sandelio_irasas WHERE preke_id = @prekeId LIMIT 1;";

                    await using var ucmd = new MySqlCommand(updStock, conn, tx);
                    ucmd.Parameters.AddWithValue("@prekeId", item.PrekeId);
                    ucmd.Parameters.AddWithValue("@kiekis", item.Kiekis);
                    ucmd.Parameters.AddWithValue("@period", periodText);
                    var sid = await ucmd.ExecuteScalarAsync();
                    if (firstStockId is null && sid != null && sid != DBNull.Value)
                        firstStockId = Convert.ToUInt32(sid);
                }

                // Generate a unique pristatymo_nr inside the transaction
                int nextPristatymoNr;
                const string nextNrSql = @"
            SELECT COALESCE(MAX(pristatymo_nr), 10000) + 1
            FROM papildymas
            FOR UPDATE;";

                await using (var nrcmd = new MySqlCommand(nextNrSql, conn, tx))
                {
                    nextPristatymoNr = Convert.ToInt32(await nrcmd.ExecuteScalarAsync());
                }

                const string insPap = @"
            INSERT INTO papildymas (tiekejas_id, sandelio_irasas_id, data, kiekis, pristatymo_data, pristatymo_nr)
            VALUES (@tiekejasId, @stockId, CURRENT_DATE, @kiekis, DATE_ADD(CURRENT_DATE, INTERVAL @months MONTH), @pristatymoNr);
            SELECT LAST_INSERT_ID();";

                uint papId;
                await using (var pcmd = new MySqlCommand(insPap, conn, tx))
                {
                    pcmd.Parameters.AddWithValue("@tiekejasId", supplierId.Value);
                    pcmd.Parameters.AddWithValue("@stockId", (object?)firstStockId ?? DBNull.Value);
                    pcmd.Parameters.AddWithValue("@kiekis", totalQty);
                    pcmd.Parameters.AddWithValue("@months", req.EveryMonths);
                    pcmd.Parameters.AddWithValue("@pristatymoNr", nextPristatymoNr);
                    papId = Convert.ToUInt32(await pcmd.ExecuteScalarAsync());
                }

                foreach (var item in req.Items)
                {
                    const string insLine = @"
                INSERT INTO papildymo_preke (papildymas_id, preke_id, kiekis)
                VALUES (@papId, @prekeId, @kiekis)
                ON DUPLICATE KEY UPDATE kiekis = kiekis + VALUES(kiekis);";

                    await using var lcmd = new MySqlCommand(insLine, conn, tx);
                    lcmd.Parameters.AddWithValue("@papId", papId);
                    lcmd.Parameters.AddWithValue("@prekeId", item.PrekeId);
                    lcmd.Parameters.AddWithValue("@kiekis", item.Kiekis);
                    await lcmd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return Ok(new { ok = true, papildymasId = papId, pristatymoNr = nextPristatymoNr });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, new { message = ex.Message });
            }
        }

        private static int ParseMonthsFromPeriod(string? period)
        {
            if (string.IsNullOrWhiteSpace(period))
                return 1;

            var trimmed = period.Trim().ToLowerInvariant();
            if (trimmed.Contains("mėnesį") || trimmed.Contains("menes") || trimmed == "kas 1 mėn.")
                return 1;

            var digits = new string(trimmed.Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out int months) && months >= 1)
                return months;

            return 1;
        }

        private static async Task<int> GetOrderIntervalMonthsAsync(
            MySqlConnection conn,
            MySqlTransaction? tx,
            uint papildymasId,
            uint? sandelioIrasasId)
        {
            const string sql = @"
        SELECT s.papildymo_periodiskumas
        FROM papildymo_preke pp
        INNER JOIN sandelio_irasas s ON s.preke_id = pp.preke_id
        WHERE pp.papildymas_id = @papId
          AND s.papildymo_periodiskumas IS NOT NULL
        LIMIT 1;";

            await using (var cmd = new MySqlCommand(sql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@papId", papildymasId);
                var val = await cmd.ExecuteScalarAsync();
                if (val != null && val != DBNull.Value)
                    return ParseMonthsFromPeriod(val.ToString());
            }

            if (sandelioIrasasId.HasValue)
            {
                const string fallbackSql = @"
            SELECT papildymo_periodiskumas
            FROM sandelio_irasas
            WHERE id = @stockId
            LIMIT 1;";

                await using var fbCmd = new MySqlCommand(fallbackSql, conn, tx);
                fbCmd.Parameters.AddWithValue("@stockId", sandelioIrasasId.Value);
                var fbVal = await fbCmd.ExecuteScalarAsync();
                if (fbVal != null && fbVal != DBNull.Value)
                    return ParseMonthsFromPeriod(fbVal.ToString());
            }

            return 1;
        }

        [HttpGet]
        public async Task<IActionResult> GetDueRecurringOrders()
        {
            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();

            var currentUserId = await ResolveCurrentSupplierIdAsync(conn, null, User);
            if (!currentUserId.HasValue)
                return Unauthorized();

            // 1. Advance orders older than CURRENT_DATE without adding stock
            const string overdueSql = @"
        SELECT id, sandelio_irasas_id
        FROM papildymas
        WHERE tiekejas_id = @tiekejasId
          AND pristatymo_data IS NOT NULL
          AND pristatymo_data < CURRENT_DATE;";

            var overdueOrders = new List<(uint Id, uint? StockId)>();
            await using (var ovCmd = new MySqlCommand(overdueSql, conn))
            {
                ovCmd.Parameters.AddWithValue("@tiekejasId", currentUserId.Value);
                await using var ovReader = await ovCmd.ExecuteReaderAsync();
                while (await ovReader.ReadAsync())
                {
                    var sidOrd = ovReader.GetOrdinal("sandelio_irasas_id");
                    overdueOrders.Add((
                        ovReader.GetUInt32("id"),
                        ovReader.IsDBNull(sidOrd) ? null : ovReader.GetUInt32(sidOrd)
                    ));
                }
            }

            foreach (var ov in overdueOrders)
            {
                int months = await GetOrderIntervalMonthsAsync(conn, null, ov.Id, ov.StockId);
                const string advanceOverdueSql = @"
            UPDATE papildymas
            SET data = CURRENT_DATE,
                pristatymo_data = DATE_ADD(CURRENT_DATE, INTERVAL @months MONTH)
            WHERE id = @id
              AND tiekejas_id = @tiekejasId;";

                await using var updCmd = new MySqlCommand(advanceOverdueSql, conn);
                updCmd.Parameters.AddWithValue("@months", months);
                updCmd.Parameters.AddWithValue("@id", ov.Id);
                updCmd.Parameters.AddWithValue("@tiekejasId", currentUserId.Value);
                await updCmd.ExecuteNonQueryAsync();
            }

            // 2. Fetch orders due today (pristatymo_data <= CURRENT_DATE) for the connected user
            const string sql = @"
        SELECT p.id AS papildymas_id,
               p.data AS uzsakymo_data,
               p.pristatymo_data,
               p.kiekis AS bendras_kiekis,
               pp.preke_id,
               pr.pavadinimas AS preke_pavadinimas,
               pp.kiekis AS prekes_kiekis
        FROM papildymas p
        LEFT JOIN papildymo_preke pp ON pp.papildymas_id = p.id
        LEFT JOIN preke pr ON pr.id = pp.preke_id
        WHERE p.tiekejas_id = @tiekejasId
          AND p.pristatymo_data <= CURRENT_DATE
        ORDER BY p.pristatymo_data ASC, p.id ASC;";

            var ordersById = new Dictionary<uint, DueRecurringOrderDto>();

            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@tiekejasId", currentUserId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                var orderId = reader.GetUInt32("papildymas_id");

                if (!ordersById.TryGetValue(orderId, out var order))
                {
                    order = new DueRecurringOrderDto
                    {
                        Id = orderId,
                        Data = reader.IsDBNull(reader.GetOrdinal("uzsakymo_data"))
                            ? null
                            : reader.GetDateTime("uzsakymo_data"),
                        PristatymoData = reader.IsDBNull(reader.GetOrdinal("pristatymo_data"))
                            ? null
                            : reader.GetDateTime("pristatymo_data"),
                        BendrasKiekis = reader.IsDBNull(reader.GetOrdinal("bendras_kiekis"))
                            ? 0
                            : reader.GetInt32("bendras_kiekis")
                    };
                    ordersById[orderId] = order;
                }

                var prekeIdOrd = reader.GetOrdinal("preke_id");
                if (!reader.IsDBNull(prekeIdOrd))
                {
                    order.Items.Add(new DueRecurringOrderItemDto
                    {
                        PrekeId = reader.GetUInt32(prekeIdOrd),
                        Pavadinimas = reader.IsDBNull(reader.GetOrdinal("preke_pavadinimas"))
                            ? $"Prekė #{reader.GetUInt32(prekeIdOrd)}"
                            : reader.GetString("preke_pavadinimas"),
                        Kiekis = reader.IsDBNull(reader.GetOrdinal("prekes_kiekis"))
                            ? 0
                            : reader.GetInt32("prekes_kiekis")
                    });
                }
            }

            return Ok(ordersById.Values.ToList());
        }

        [HttpPost]
        public async Task<IActionResult> ConfirmRecurringOrder([FromBody] ConfirmRecurringRequest? req)
        {
            if (req == null || req.Id == 0)
                return BadRequest(new { message = "Nenurodytas užsakymo ID." });

            await using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            try
            {
                var currentUserId = await ResolveCurrentSupplierIdAsync(conn, tx, User);
                if (!currentUserId.HasValue)
                {
                    await tx.RollbackAsync();
                    return Unauthorized();
                }

                uint? stockId = null;
                const string getOrderSql = @"
            SELECT sandelio_irasas_id
            FROM papildymas
            WHERE id = @papId
              AND tiekejas_id = @tiekejasId
            LIMIT 1;";

                await using (var ordCmd = new MySqlCommand(getOrderSql, conn, tx))
                {
                    ordCmd.Parameters.AddWithValue("@papId", req.Id);
                    ordCmd.Parameters.AddWithValue("@tiekejasId", currentUserId.Value);
                    var result = await ordCmd.ExecuteScalarAsync();
                    if (result == null)
                    {
                        await tx.RollbackAsync();
                        return NotFound(new { message = "Pasikartojantis užsakymas nerastas." });
                    }
                    if (result != DBNull.Value)
                        stockId = Convert.ToUInt32(result);
                }

                var lines = new List<(uint PrekeId, int Kiekis)>();

                const string selectLinesSql = @"
            SELECT preke_id, kiekis
            FROM papildymo_preke
            WHERE papildymas_id = @papId;";

                await using (var selCmd = new MySqlCommand(selectLinesSql, conn, tx))
                {
                    selCmd.Parameters.AddWithValue("@papId", req.Id);
                    await using var reader = await selCmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        lines.Add((reader.GetUInt32("preke_id"), reader.GetInt32("kiekis")));
                    }
                }

                if (lines.Count == 0)
                {
                    const string fallbackSql = @"
                SELECT s.preke_id, p.kiekis
                FROM papildymas p
                INNER JOIN sandelio_irasas s ON s.id = p.sandelio_irasas_id
                WHERE p.id = @papId AND p.sandelio_irasas_id IS NOT NULL;";

                    await using var fbCmd = new MySqlCommand(fallbackSql, conn, tx);
                    fbCmd.Parameters.AddWithValue("@papId", req.Id);
                    await using var reader = await fbCmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        lines.Add((reader.GetUInt32("preke_id"), reader.GetInt32("kiekis")));
                    }
                }

                const string addStockSql = @"
            INSERT INTO sandelio_irasas (preke_id, likutis, paskutinio_atnaujinimo_data)
            VALUES (@prekeId, @kiekis, CURRENT_DATE)
            ON DUPLICATE KEY UPDATE
                likutis = likutis + @kiekis,
                paskutinio_atnaujinimo_data = CURRENT_DATE;";

                foreach (var line in lines)
                {
                    await using var stockCmd = new MySqlCommand(addStockSql, conn, tx);
                    stockCmd.Parameters.AddWithValue("@prekeId", line.PrekeId);
                    stockCmd.Parameters.AddWithValue("@kiekis", line.Kiekis);
                    await stockCmd.ExecuteNonQueryAsync();
                }

                int months = await GetOrderIntervalMonthsAsync(conn, tx, req.Id, stockId);

                const string updateDateSql = @"
            UPDATE papildymas
            SET data = CURRENT_DATE,
                pristatymo_data = DATE_ADD(CURRENT_DATE, INTERVAL @months MONTH)
            WHERE id = @papId
              AND tiekejas_id = @tiekejasId;";

                await using (var updCmd = new MySqlCommand(updateDateSql, conn, tx))
                {
                    updCmd.Parameters.AddWithValue("@months", months);
                    updCmd.Parameters.AddWithValue("@papId", req.Id);
                    updCmd.Parameters.AddWithValue("@tiekejasId", currentUserId.Value);
                    await updCmd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return Ok(new { ok = true, nextDeliveryMonths = months });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, new { message = ex.Message });
            }
        }
    }
}