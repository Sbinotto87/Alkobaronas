using Alkobaronas.Data;
using Alkobaronas.Models;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Controllers
{
    /// <summary>Employee: add a NEW product (tables preke + sandelio_irasas).</summary>
    public class AddProductController : EmployeeApiControllerBase
    {
        public AddProductController(IConfiguration configuration) : base(configuration) { }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] SaveProductRequest? req)
        {
            if (req != null) req.Id = 0;   // always a new row
            return Respond(await EmployeeDb.SaveProductAsync(ConnectionString, req, create: true));
        }
    }
}
