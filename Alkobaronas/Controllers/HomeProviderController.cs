using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Alkobaronas.Controllers
{
    public class HomeProviderController : Controller
    {
        private readonly AppDbContext _db;

        public HomeProviderController(AppDbContext db)
        {
            _db = db;
        }

        // The provider sees the same products the employee manages (shared database).
        public async Task<IActionResult> Index()
        {
            var vm = new ProviderIndexViewModel
            {
                Today = DateOnly.FromDateTime(DateTime.Today),
                Categories = await _db.Categories.OrderBy(c => c.Name).ToListAsync(),
                Products = await _db.Products.Include(p => p.Category).OrderBy(p => p.Name).ToListAsync()
            };
            return View(vm);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
