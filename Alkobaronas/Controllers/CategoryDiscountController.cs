using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Controllers
{
    /// <summary>Employee: promotion (nuolaida) for a WHOLE category - create, edit, delete.</summary>
    public class CategoryDiscountController : EmployeeApiControllerBase
    {
        public CategoryDiscountController(IConfiguration configuration) : base(configuration) { }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] SaveDiscountRequest? req)
            => Respond(await EmployeeDb.SaveDiscountAsync(ConnectionString, req, forCategory: true));

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] IdRequest? req)
            => Respond(req == null
                ? DbResult.Bad("Neteisinga užklausos struktūra.")
                : await EmployeeDb.DeleteDiscountAsync(ConnectionString, req.Id, forCategory: true));
    }
}
