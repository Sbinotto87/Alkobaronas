using System.Security.Claims;

namespace Alkobaronas.Controllers
{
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
