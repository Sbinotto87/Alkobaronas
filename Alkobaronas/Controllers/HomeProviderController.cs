using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Diagnostics;

namespace Alkobaronas.Controllers
{
    public class HomeProviderController : Controller
    {
        private readonly string _connectionString;
        private const uint DefaultSupplierId = 5; // Iš testinių duomenų (tiekejas)

        public HomeProviderController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Missing DefaultConnection");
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

                const string insPap = @"
                    INSERT INTO papildymas (tiekejas_id, sandelio_irasas_id, data, kiekis, pristatymo_data)
                    VALUES (@tiekejasId, @stockId, CURRENT_DATE, @kiekis, DATE_ADD(CURRENT_DATE, INTERVAL @months MONTH));
                    SELECT LAST_INSERT_ID();";

                uint papId;
                await using (var pcmd = new MySqlCommand(insPap, conn, tx))
                {
                    pcmd.Parameters.AddWithValue("@tiekejasId", DefaultSupplierId);
                    pcmd.Parameters.AddWithValue("@stockId", (object?)firstStockId ?? DBNull.Value);
                    pcmd.Parameters.AddWithValue("@kiekis", totalQty);
                    pcmd.Parameters.AddWithValue("@months", req.EveryMonths);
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
                return Ok(new { ok = true, papildymasId = papId });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, new { message = ex.Message });
            }
        }
    }
}