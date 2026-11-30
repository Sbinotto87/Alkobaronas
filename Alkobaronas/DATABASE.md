# Provider database

The provider page (`/HomeProvider`) now reads and writes a shared database
(tables: `Categories`, `Products`, `Discounts`). Customer pages are not connected to it yet.

## Default: SQLite (nothing to install)
On first run the app creates `alkobaronas.db` next to the project and fills it with the
starter products. Delete that file to reset everything.

## Switch to MySQL / phpMyAdmin (XAMPP, WAMP, hosting...)
1. **Create the tables** - either:
   - phpMyAdmin -> *Import* -> `database/alkobaronas_mysql.sql`, **or**
   - just create an empty database called `alkobaronas`; the app creates the tables itself.
2. **Add the MySQL provider** (the official Pomelo package has no EF Core 10 build yet,
   this fork does and uses the same `UseMySql` API):
   ```
   dotnet add package Microting.EntityFrameworkCore.MySql
   ```
3. **Program.cs** - uncomment the `case "MySql":` block (2 lines).
4. **appsettings.json** - set `"Database": { "Provider": "MySql" }` and edit the
   `ConnectionStrings:MySql` user/password (XAMPP default: user `root`, empty password).

If you target .NET 8 instead of .NET 10, use `Microsoft.EntityFrameworkCore.Sqlite` 8.0.x
(in `Alkobaronas.csproj`) and the 8.0 version of the MySQL package.
