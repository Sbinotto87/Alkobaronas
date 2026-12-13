using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Controllers
{
    /// <summary>Employee: edit or delete an EXISTING product (tables preke, sandelio_irasas, papildymo_preke).</summary>
    public class EditProductController : EmployeeApiControllerBase
    {
        public EditProductController(IConfiguration configuration) : base(configuration) { }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] SaveProductRequest? req)
            => Respond(await EmployeeDb.SaveProductAsync(ConnectionString, req, create: false));

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] IdRequest? req)
            => Respond(req == null
                ? DbResult.Bad("Neteisinga užklausos struktūra.")
                : await EmployeeDb.DeleteProductAsync(ConnectionString, req.Id));
    }
}
