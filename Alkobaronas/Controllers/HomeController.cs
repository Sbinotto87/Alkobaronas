using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace Alkobaronas.Controllers
{
    public class HomeController : Controller
    {
        private readonly CatalogRepository _catalog;

        public HomeController(CatalogRepository catalog) => _catalog = catalog;

        public async Task<IActionResult> Index()
        {
            var categories = await _catalog.GetCategoriesAsync();
            var products = await _catalog.GetProductsAsync();
            return View(new HomeViewModel(categories, products));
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

        // Old links to /Home/Cart keep working
        [HttpGet]
        public IActionResult Cart() => RedirectToAction("Index", "Cart");
    }
}
