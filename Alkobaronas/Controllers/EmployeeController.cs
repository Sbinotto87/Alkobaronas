using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace Alkobaronas.Controllers
{
    /// <summary>
    /// Employee pages (GET only): main inventory page, buyers list and the DB connection test.
    /// The changes themselves are done by AddProductController, EditProductController,
    /// ProductDiscountController and CategoryDiscountController.
    /// </summary>
    public class EmployeeController : Controller
    {
        private readonly string _connectionString;
        private readonly IWebHostEnvironment _env;

        public EmployeeController(IConfiguration configuration, IWebHostEnvironment env)
        {
            // appsettings.json key is "Default" (older versions used "DefaultConnection")
            _connectionString = configuration.GetConnectionString("Default")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Missing connection string (ConnectionStrings:Default)");
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = new EmployeeHomeViewModel { Today = DateOnly.FromDateTime(DateTime.Today) };

            try
            {
                await using var conn = await EmployeeDb.OpenAsync(_connectionString);
                vm.Categories = await EmployeeDb.ReadCategoriesAsync(conn);
                vm.Products = await EmployeeDb.ReadProductsAsync(conn);
                vm.Discounts = await EmployeeDb.ReadDiscountsAsync(conn);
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
                await using var conn = await EmployeeDb.OpenAsync(_connectionString);
                buyers = await EmployeeDb.ReadBuyersAsync(conn);
            }
            catch (Exception ex)
            {
                ViewBag.DbError = ex.Message;
            }

            return View(buyers);
        }

        /// <summary>Connection test (Development only): /Employee/DbCheck</summary>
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
                await using var conn = await EmployeeDb.OpenAsync(_connectionString);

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
    }
}
