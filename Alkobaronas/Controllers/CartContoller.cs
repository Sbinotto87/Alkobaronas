using Alkobaronas.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Alkobaronas.Controllers
{
    [Authorize]
    public class CartController : Controller
    {
        // form value -> DB enum value (uzsakymas.apmokejimo_budas)
        private static readonly Dictionary<string, string> PaymentMethods = new()
        {
            ["bank"] = "el. bankininkyste",
            ["card"] = "kortele",
            ["locker"] = "susimoketi pastomate"
        };

        private readonly CartRepository _cart;
        private readonly AccountModel _users;

        public CartController(CartRepository cart, AccountModel users)
        {
            _cart = cart;
            _users = users;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!User.TryGetUserId(out var id)) return Challenge();
            var lines = await _cart.GetCartAsync(id);
            var address = await _users.GetAddressAsync(id);
            return View(new CartViewModel(lines, address));
        }

        // Called with fetch() from the catalogue modal, so it answers with JSON instead of redirecting.
        [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(uint prekeId, int kiekis)
        {
            if (!User.TryGetUserId(out var id))
                return Json(new
                {
                    ok = false,
                    message = "Please sign in to add items to your cart.",
                    redirect = Url.Action("Login", "Account")
                });

            if (!User.IsInRole("klientas"))
                return Json(new { ok = false, message = "Only customer accounts can place orders." });

            if (kiekis < 1 || kiekis > 99)
                return Json(new { ok = false, message = "Invalid quantity." });

            if (!await _cart.IsCustomerAsync(id))
                return Json(new
                {
                    ok = false,
                    message = "Please add your delivery address first, then you can start shopping.",
                    redirect = Url.Action("Manage", "Account")
                });

            var result = await _cart.AddAsync(id, prekeId, kiekis);
            return result.Result switch
            {
                AddResult.Ok => Json(new { ok = true, message = "Added to cart" }),
                AddResult.NotFound => Json(new { ok = false, message = "Product not found." }),
                _ => Json(new
                {
                    ok = false,
                    message = result.Available > 0
                        ? $"Only {result.Available} more available."
                        : "Not enough stock (you may already have the maximum in your cart)."
                })
            };
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(uint prekeId, int delta)
        {
            if (!User.TryGetUserId(out var id)) return Challenge();
            if (delta != 1 && delta != -1) return BadRequest();
            await _cart.ChangeQuantityAsync(id, prekeId, delta);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(uint prekeId)
        {
            if (!User.TryGetUserId(out var id)) return Challenge();
            await _cart.RemoveAsync(id, prekeId);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Checkout(string paymentMethod, string? notes)
        {
            if (!User.TryGetUserId(out var id)) return Challenge();

            if (!PaymentMethods.TryGetValue(paymentMethod ?? "", out var method))
            {
                TempData["CartError"] = "Please choose a payment method.";
                return RedirectToAction(nameof(Index));
            }
            if (notes is { Length: > 500 }) notes = notes[..500];

            var result = await _cart.PlaceOrderAsync(id, method, notes);
            if (!result.Success)
            {
                TempData["CartError"] = result.Error;
                return RedirectToAction(nameof(Index));
            }

            TempData["OrderMessage"] =
                $"Order #{result.OrderId} placed! Total: {ShopFormat.Money(result.Total)}. Thank you!";
            return RedirectToAction(nameof(Index));
        }

    }
    public static class ClaimsExtensions
    {
        /// <summary>Gets the logged-in user's id (naudotojas.id / klientas.id) from the auth cookie.</summary>
        public static bool TryGetUserId(this ClaimsPrincipal user, out uint id)
        {
            id = 0;
            return user.Identity?.IsAuthenticated == true &&
                   uint.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
        }
    }
}
