using System.Globalization;
using Alkobaronas.Data;
using Microsoft.EntityFrameworkCore;

// Always parse/format numbers with a dot ("24.99"), whatever the PC's language is.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// ---- Shared provider database -------------------------------------------
// Switch between SQLite and MySQL/phpMyAdmin with "Database:Provider" in appsettings.json.
// MySQL instructions: see DATABASE.md
var dbProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString(dbProvider)
        ?? throw new InvalidOperationException($"Missing connection string '{dbProvider}' in appsettings.json.");

    switch (dbProvider)
    {
        case "Sqlite":
            options.UseSqlite(connectionString);
            break;

        // MySQL / MariaDB (phpMyAdmin): install the package from DATABASE.md,
        // then uncomment these two lines and set "Database:Provider" to "MySql".
        // case "MySql":
        //     options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)); break;

        default:
            throw new InvalidOperationException($"Unknown Database:Provider '{dbProvider}'.");
    }
});

var app = builder.Build();

// Create the tables (if missing) and add starter data to an empty database.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    SchemaUpdater.EnsureCustomerTables(db); // adds the purchase tables to an older database
    DbSeeder.Seed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // serves product photos uploaded at runtime (wwwroot/uploads)
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}")
    .WithStaticAssets();


app.Run();
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<Alkobaronas.Data.AccountModel>();
builder.Services
    .AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o => { o.LoginPath = "/Account/Login"; o.ExpireTimeSpan = TimeSpan.FromHours(8); });
builder.Services.AddHttpClient<Alkobaronas.Services.MailClient>((sp, c) =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    c.BaseAddress = new Uri(cfg["MailService:Url"]!);
    c.DefaultRequestHeaders.Add("X-Api-Key", cfg["MailService:ApiKey"]);
    c.Timeout = TimeSpan.FromSeconds(15);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}")
    .WithStaticAssets();


app.Run();
