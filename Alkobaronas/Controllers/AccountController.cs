using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using Alkobaronas.Models;
using Alkobaronas.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace Alkobaronas.Controllers
{
    public class AccountController : Controller
    {
        // Legal age to buy alcohol in Lithuania is 20 - change if your spec says otherwise.
        private const int MinAge = 20;
        private const int MinPasswordLength = 8;

        private static readonly PasswordHasher<object> Hasher = new();
        private readonly AccountModel _users;
        private readonly MailClient _mail;

        public AccountController(AccountModel users, MailClient mail)
        {
            _users = users;
            _mail = mail;
        }

        private bool TryGetUserId(out uint id) =>
            uint.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id);

        // ---------------------------------------------------------------- Register

        [HttpGet]
        public IActionResult Register() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(string firstName, string lastName, string email,
                                                  string phone, DateTime birthDate, string password)
        {
            firstName = (firstName ?? "").Trim();
            lastName = (lastName ?? "").Trim();
            email = (email ?? "").Trim().ToLowerInvariant();
            phone = (phone ?? "").Trim();

            string? error = null;
            if (firstName.Length == 0 || lastName.Length == 0 || firstName.Length > 50 || lastName.Length > 50)
                error = "Please enter your first and last name (max 50 characters each).";
            else if (!IsValidEmail(email) || email.Length > 255)
                error = "Please enter a valid email address.";
            else if (phone.Length > 20)
                error = "Phone number is too long.";
            else if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
                error = $"Password must be at least {MinPasswordLength} characters.";
            else if (GetAge(birthDate) < MinAge)
                error = $"You must be at least {MinAge} years old to register.";

            if (error != null)
            {
                ViewBag.ErrorMessage = error;
                return View();
            }

            var hash = Hasher.HashPassword(null!, password);
            var created = await _users.CreateUserAsync(firstName, lastName, birthDate, email, phone, hash);
            if (!created)
            {
                ViewBag.ErrorMessage = "An account with this email already exists.";
                return View();
            }

            ViewBag.SuccessMessage = $"Registration successful for {firstName} {lastName}! You can now sign in.";
            return View();
        }

        // ------------------------------------------------------------------- Login

        [HttpGet]
        public IActionResult Login()
        {
            ViewBag.Message = TempData["Message"];
            ViewBag.ErrorMessage = TempData["Error"];
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string password)
        {
            email = (email ?? "").Trim().ToLowerInvariant();
            if (email.Length == 0 || string.IsNullOrEmpty(password))
            {
                ViewBag.ErrorMessage = "Please enter your email and password.";
                return View();
            }

            var user = await _users.FindByEmailAsync(email);
            if (user == null || !PasswordOk(user.SlaptazodisHash, password))
            {
                ViewBag.ErrorMessage = "Invalid email or password.";
                return View();
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, $"{user.Vardas} {user.Pavarde}"),
                new(ClaimTypes.Email, user.ElPastas),
                new(ClaimTypes.Role, user.Role)
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            return user.Role switch
            {
                "tiekejas" => RedirectToAction("Index", "HomeProvider"),
<<<<<<< Updated upstream
                // "pardavejas" has no portal yet - send to Home until you build one
=======
                // "tiekejas" has no portal yet - send to Home until you build one
>>>>>>> Stashed changes
                _ => RedirectToAction("Index", "Home")
            };
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }

        // ------------------------------------------------------------------ Manage

        [Authorize, HttpGet]
        public async Task<IActionResult> Manage()
        {
            if (!TryGetUserId(out var id)) return Challenge();
            var user = await _users.FindByIdAsync(id);
            if (user == null)   // deleted in the meantime
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return RedirectToAction("Login");
            }

            var addr = await _users.GetAddressAsync(id);
            ViewBag.Email = user.ElPastas;
            ViewBag.IsEmailVerified = user.Patvirtintas;
            ViewBag.Street = addr?.Gatve;
            ViewBag.City = addr?.Miestas;
            ViewBag.PostalCode = addr?.PastoKodas;

            ViewBag.AddressMessage = TempData["AddressMessage"];
            ViewBag.AddressError = TempData["AddressError"];
            ViewBag.EmailMessage = TempData["EmailMessage"];
            ViewBag.VerifyLink = TempData["VerifyLink"];
            ViewBag.DeleteError = TempData["DeleteError"];
            return View();
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAddress(string street, string city, string postalCode, string country)
        {
            if (!TryGetUserId(out var id)) return Challenge();

            street = (street ?? "").Trim();
            city = (city ?? "").Trim();
            postalCode = (postalCode ?? "").Trim();

            if (street.Length == 0 || city.Length == 0 || postalCode.Length == 0 ||
                street.Length > 255 || city.Length > 100 || postalCode.Length > 10)
            {
                TempData["AddressError"] = "Please fill in all address fields (postal code max 10 characters).";
                return RedirectToAction("Manage");
            }

            // NOTE: the DB has no `country` column, so country is not stored.
            await _users.UpsertAddressAsync(id, street, postalCode, city);
            TempData["AddressMessage"] = "Delivery address updated successfully!";
            return RedirectToAction("Manage");
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmail()
        {
            if (!TryGetUserId(out var id)) return Challenge();
            var user = await _users.FindByIdAsync(id);
            if (user == null) return RedirectToAction("Login");
            if (user.Patvirtintas) return RedirectToAction("Manage");

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            await _users.CreateVerificationTokenAsync(id, token, validDays: 1);

            var link = Url.Action("ConfirmEmail", "Account", new { token }, Request.Scheme)!;

            var sent = await _mail.SendAsync(
                to: user.ElPastas,
                subject: "Verify your Alkobaronas account",
                message: $"Hi {user.Vardas}, please confirm your email address. The link is valid for 1 day.",
                link: link);

            if (sent)
            {
                TempData["EmailMessage"] = $"Verification email sent to {user.ElPastas}. Check your inbox.";
            }
            else if (normalizedUser == "employee")
            {
                return RedirectToAction("Index", "Employee");
            }
            else
            {
                // Demo fallback: mail service is down, show the link on the page instead
                TempData["EmailMessage"] = "Could not send the email (is the mail service running?). Use this link instead:";
                TempData["VerifyLink"] = link;
            }
            return RedirectToAction("Manage");
        }

        [HttpGet]
        public async Task<IActionResult> ConfirmEmail(string token)
        {
            var ok = !string.IsNullOrWhiteSpace(token) && await _users.ConfirmTokenAsync(token);
            if (ok) TempData["Message"] = "Email verified successfully. You can sign in.";
            else TempData["Error"] = "This verification link is invalid or has expired.";

            return User.Identity?.IsAuthenticated == true
                ? RedirectToAction("Manage")
                : RedirectToAction("Login");
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccount()
        {
            if (!TryGetUserId(out var id)) return Challenge();
            try
            {
                await _users.DeleteUserAsync(id);
            }
            catch (MySqlException)
            {
                // uzsakymas.klientas_id is ON DELETE RESTRICT: customers with orders can't be deleted
                TempData["DeleteError"] = "This account has orders and cannot be deleted. Please contact support.";
                return RedirectToAction("Manage");
            }

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["Message"] = "Your account has been deleted.";
            return RedirectToAction("Login");
        }

        // ----------------------------------------------------------------- helpers

        private static bool PasswordOk(string hash, string password)
        {
            try
            {
                var r = Hasher.VerifyHashedPassword(null!, hash, password);
                return r != PasswordVerificationResult.Failed;
            }
            catch (FormatException)
            {
                return false; // e.g. the placeholder 'HASH_jonas' values from the seed data
            }
        }

        private static bool IsValidEmail(string email) =>
            MailAddress.TryCreate(email, out var a) && a.Address == email;

        private static int GetAge(DateTime birth)
        {
            var today = DateTime.Today;
            var age = today.Year - birth.Year;
            if (birth.Date > today.AddYears(-age)) age--;
            return age;
        }
    }
}
