using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Controllers
{
    /// <summary>Employee: promotion (nuolaida) for ONE product - create, edit, delete.</summary>
    public class ProductDiscountController : EmployeeApiControllerBase
    {
        public ProductDiscountController(IConfiguration configuration) : base(configuration) { }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] SaveDiscountRequest? req)
            => Respond(await EmployeeDb.SaveDiscountAsync(ConnectionString, req, forCategory: false));

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] IdRequest? req)
            => Respond(req == null
                ? DbResult.Bad("Neteisinga užklausos struktūra.")
                : await EmployeeDb.DeleteDiscountAsync(ConnectionString, req.Id, forCategory: false));
    }
}
