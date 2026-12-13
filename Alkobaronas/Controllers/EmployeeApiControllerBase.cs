using Alkobaronas.Data;
using Microsoft.AspNetCore.Mvc;

namespace Alkobaronas.Controllers
{
    /// <summary>Shared base of the small Employee controllers that answer the page's JSON (fetch) requests.</summary>
    public abstract class EmployeeApiControllerBase : Controller
    {
        protected string ConnectionString { get; }

        protected EmployeeApiControllerBase(IConfiguration configuration)
        {
            // appsettings.json key is "Default" (older versions used "DefaultConnection")
            ConnectionString = configuration.GetConnectionString("Default")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Missing connection string (ConnectionStrings:Default)");
        }

        protected IActionResult Respond(DbResult result) => StatusCode(result.Status, result.Body);
    }
}
