using System.Diagnostics;
using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Alkobaronas.Controllers
{
    public class EmployeeController : Controller
    {
        private static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
        private const long MaxImageBytes = 3 * 1024 * 1024;

        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;

        public EmployeeController(AppDbContext db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        public async Task<IActionResult> Index()
        {
            var vm = new ProviderIndexViewModel
            {
                Today = DateOnly.FromDateTime(DateTime.Today),
                Categories = await _db.Categories.OrderBy(c => c.Name).ToListAsync(),
                Products = await _db.Products.Include(p => p.Category).OrderBy(p => p.Name).ToListAsync(),
                Discounts = await _db.Discounts.Include(d => d.Product).Include(d => d.Category)
                                    .OrderBy(d => d.StartDate).ThenBy(d => d.Id).ToListAsync()
            };
            return View(vm);
        }

        // ===================== USER LIST (everyone who bought something) =====================

        public async Task<IActionResult> UserList()
        {
            var customers = await _db.Customers
                .Include(c => c.Orders).ThenInclude(o => o.Items)
                .OrderBy(c => c.FullName)
                .ToListAsync();
            return View(customers);
        }

        // ===================== PRODUCTS =====================

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateProduct(ProductInput input, IFormFile? image)
        {
            var product = new Product();
            var error = await FillProductAsync(product, input, image);
            if (error != null) return Fail(error);

            _db.Products.Add(product);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"\"{product.Name}\" was added to the inventory.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProduct(ProductInput input, IFormFile? image)
        {
            var product = await _db.Products.FindAsync(input.Id);
            if (product == null) return Fail("Product not found.");

            var oldImage = product.ImageUrl;
            var error = await FillProductAsync(product, input, image);
            if (error != null) return Fail(error);

            await _db.SaveChangesAsync();
            if (oldImage != product.ImageUrl) DeleteUploadedFile(oldImage);

            TempData["Success"] = $"\"{product.Name}\" was updated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product == null) return Fail("Product not found.");

            var name = product.Name;
            var image = product.ImageUrl;

            _db.Products.Remove(product); // its promotions are removed by the cascade rule
            await _db.SaveChangesAsync();
            DeleteUploadedFile(image);

            TempData["Success"] = $"\"{name}\" was deleted.";
            return RedirectToAction(nameof(Index));
        }

        // ===================== PROMOTIONS =====================

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateDiscount(DiscountInput input)
        {
            var discount = new Discount();
            var error = await FillDiscountAsync(discount, input);
            if (error != null) return Fail(error, "#promos");

            _db.Discounts.Add(discount);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"Promotion \"{discount.Name}\" (-{discount.Percentage:0.##}%) was scheduled.";
            return Redirect(Url.Action(nameof(Index))! + "#promos");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateDiscount(DiscountInput input)
        {
            var discount = await _db.Discounts.FindAsync(input.Id);
            if (discount == null) return Fail("Promotion not found.", "#promos");

            var error = await FillDiscountAsync(discount, input);
            if (error != null) return Fail(error, "#promos");

            await _db.SaveChangesAsync();

            TempData["Success"] = $"Promotion \"{discount.Name}\" was updated.";
            return Redirect(Url.Action(nameof(Index))! + "#promos");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDiscount(int id)
        {
            var discount = await _db.Discounts.FindAsync(id);
            if (discount == null) return Fail("Promotion not found.", "#promos");

            _db.Discounts.Remove(discount);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"Promotion \"{discount.Name}\" was deleted.";
            return Redirect(Url.Action(nameof(Index))! + "#promos");
        }

        // ===================== error page =====================

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        // ===================== helpers =====================

        private IActionResult Fail(string message, string anchor = "")
        {
            TempData["Error"] = message;
            return Redirect(Url.Action(nameof(Index))! + anchor);
        }

        private string FirstModelError()
        {
            var msg = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
            return msg ?? "Some of the entered values are not valid.";
        }

        /// <summary>Validates the form and copies it onto the product. Returns an error text, or null when OK.</summary>
        private async Task<string?> FillProductAsync(Product p, ProductInput input, IFormFile? image)
        {
            if (!ModelState.IsValid) return FirstModelError();

            var category = await ResolveCategoryAsync(input);
            if (category == null) return "Please choose a category or type a new one.";

            var (uploadedUrl, imageError) = await SaveImageAsync(image);
            if (imageError != null) return imageError;

            string? newImageUrl = uploadedUrl;
            if (newImageUrl == null && !string.IsNullOrWhiteSpace(input.ImageUrl))
            {
                newImageUrl = NormalizeImageUrl(input.ImageUrl);
                if (newImageUrl == null) return "Image path must start with /, ~/, http:// or https://.";
            }

            p.Name = input.Name.Trim();
            p.Brand = input.Brand?.Trim() ?? "";
            p.Category = category;
            p.BulkCost = input.BulkCost;
            p.RetailPrice = input.RetailPrice;
            p.Stock = input.Stock;
            p.Unit = string.IsNullOrWhiteSpace(input.Unit) ? "cases" : input.Unit.Trim();
            p.Volume = input.Volume?.Trim() ?? "";
            p.Abv = input.Abv?.Trim() ?? "";
            p.Description = input.Description?.Trim() ?? "";
            p.Tags = input.Tags?.Trim() ?? "";
            if (newImageUrl != null) p.ImageUrl = newImageUrl;
            return null;
        }

        private async Task<Category?> ResolveCategoryAsync(ProductInput input)
        {
            var name = input.NewCategory?.Trim();
            if (!string.IsNullOrEmpty(name))
            {
                var existing = await _db.Categories.FirstOrDefaultAsync(c => c.Name.ToLower() == name.ToLower());
                if (existing != null) return existing;

                var created = new Category { Name = name };
                _db.Categories.Add(created);
                return created;
            }
            return await _db.Categories.FindAsync(input.CategoryId);
        }

        /// <summary>Validates the promotion form and copies it onto the discount. Returns an error text, or null when OK.</summary>
        private async Task<string?> FillDiscountAsync(Discount d, DiscountInput input)
        {
            if (!ModelState.IsValid) return FirstModelError();
            if (input.StartDate == default || input.EndDate == default) return "Please choose a start and an end date.";
            if (input.EndDate < input.StartDate) return "The end date must be on or after the start date.";

            int? productId = null, categoryId = null;
            if (input.TargetType == "category")
            {
                if (!await _db.Categories.AnyAsync(c => c.Id == input.CategoryId)) return "Category not found.";
                categoryId = input.CategoryId;
            }
            else
            {
                if (!await _db.Products.AnyAsync(p => p.Id == input.ProductId)) return "Product not found.";
                productId = input.ProductId;
            }

            // The same product (or the same category) cannot have two promotions on the same days.
            var clash = await _db.Discounts.AnyAsync(x =>
                x.Id != input.Id &&
                x.ProductId == productId && x.CategoryId == categoryId &&
                x.StartDate <= input.EndDate && x.EndDate >= input.StartDate);
            if (clash) return "This product/category already has a promotion on some of these days. Edit or delete it first.";

            d.Name = string.IsNullOrWhiteSpace(input.Name) ? "Promotion" : input.Name.Trim();
            d.Percentage = input.Percentage;
            d.StartDate = input.StartDate;
            d.EndDate = input.EndDate;
            d.ProductId = productId;
            d.CategoryId = categoryId;
            return null;
        }

        private async Task<(string? url, string? error)> SaveImageAsync(IFormFile? image)
        {
            if (image == null || image.Length == 0) return (null, null);

            var ext = Path.GetExtension(image.FileName).ToLowerInvariant();
            if (!AllowedImageExtensions.Contains(ext) || !(image.ContentType?.StartsWith("image/") ?? false))
                return (null, "Only JPG, PNG, WEBP or GIF images can be uploaded.");
            if (image.Length > MaxImageBytes)
                return (null, "The image must be 3 MB or smaller.");

            var folder = Path.Combine(_env.WebRootPath, "uploads");
            Directory.CreateDirectory(folder);

            var fileName = Guid.NewGuid().ToString("N") + ext;
            await using (var stream = System.IO.File.Create(Path.Combine(folder, fileName)))
            {
                await image.CopyToAsync(stream);
            }
            return ("/uploads/" + fileName, null);
        }

        private static string? NormalizeImageUrl(string value)
        {
            value = value.Trim();
            if (value.StartsWith("~/")) value = value[1..];
            bool ok = value.StartsWith("/") || value.StartsWith("http://") || value.StartsWith("https://");
            return ok ? value : null;
        }

        /// <summary>Removes a photo from disk, but only if it was uploaded through this page.</summary>
        private void DeleteUploadedFile(string? url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("/uploads/")) return;
            var path = Path.Combine(_env.WebRootPath, "uploads", Path.GetFileName(url));
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }
}
