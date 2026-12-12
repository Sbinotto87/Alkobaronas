using Microsoft.EntityFrameworkCore;

namespace Alkobaronas.Data
{
    /// <summary>
    /// EnsureCreated() only builds an EMPTY database. If alkobaronas.db (or your MySQL database)
    /// already existed before the purchase tables were added, this creates just the missing ones.
    /// Safe to run on every start (CREATE TABLE IF NOT EXISTS).
    /// </summary>
    public static class SchemaUpdater
    {
        private static readonly string[] SqliteDdl =
        {
            @"CREATE TABLE IF NOT EXISTS ""Customers"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Customers"" PRIMARY KEY AUTOINCREMENT,
                ""FullName"" TEXT NOT NULL,
                ""Email"" TEXT NOT NULL,
                ""Phone"" TEXT NOT NULL)",
            @"CREATE TABLE IF NOT EXISTS ""Orders"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Orders"" PRIMARY KEY AUTOINCREMENT,
                ""CustomerId"" INTEGER NOT NULL,
                ""OrderDate"" TEXT NOT NULL,
                CONSTRAINT ""FK_Orders_Customers_CustomerId"" FOREIGN KEY (""CustomerId"") REFERENCES ""Customers"" (""Id"") ON DELETE CASCADE)",
            @"CREATE TABLE IF NOT EXISTS ""OrderItems"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_OrderItems"" PRIMARY KEY AUTOINCREMENT,
                ""OrderId"" INTEGER NOT NULL,
                ""ProductId"" INTEGER NULL,
                ""ProductName"" TEXT NOT NULL,
                ""UnitPrice"" TEXT NOT NULL,
                ""Quantity"" INTEGER NOT NULL,
                CONSTRAINT ""FK_OrderItems_Orders_OrderId"" FOREIGN KEY (""OrderId"") REFERENCES ""Orders"" (""Id"") ON DELETE CASCADE,
                CONSTRAINT ""FK_OrderItems_Products_ProductId"" FOREIGN KEY (""ProductId"") REFERENCES ""Products"" (""Id"") ON DELETE SET NULL)"
        };

        private static readonly string[] MySqlDdl =
        {
            @"CREATE TABLE IF NOT EXISTS `Customers` (
                `Id` INT NOT NULL AUTO_INCREMENT,
                `FullName` VARCHAR(100) NOT NULL,
                `Email` VARCHAR(120) NOT NULL DEFAULT '',
                `Phone` VARCHAR(40) NOT NULL DEFAULT '',
                PRIMARY KEY (`Id`)) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
            @"CREATE TABLE IF NOT EXISTS `Orders` (
                `Id` INT NOT NULL AUTO_INCREMENT,
                `CustomerId` INT NOT NULL,
                `OrderDate` DATETIME(6) NOT NULL,
                PRIMARY KEY (`Id`),
                KEY `IX_Orders_CustomerId` (`CustomerId`),
                CONSTRAINT `FK_Orders_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
            @"CREATE TABLE IF NOT EXISTS `OrderItems` (
                `Id` INT NOT NULL AUTO_INCREMENT,
                `OrderId` INT NOT NULL,
                `ProductId` INT NULL,
                `ProductName` VARCHAR(120) NOT NULL,
                `UnitPrice` DECIMAL(10,2) NOT NULL,
                `Quantity` INT NOT NULL,
                PRIMARY KEY (`Id`),
                KEY `IX_OrderItems_OrderId` (`OrderId`),
                KEY `IX_OrderItems_ProductId` (`ProductId`),
                CONSTRAINT `FK_OrderItems_Orders_OrderId` FOREIGN KEY (`OrderId`) REFERENCES `Orders` (`Id`) ON DELETE CASCADE,
                CONSTRAINT `FK_OrderItems_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE SET NULL) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"
        };

        public static void EnsureCustomerTables(AppDbContext db)
        {
            var isSqlite = db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;
            foreach (var sql in isSqlite ? SqliteDdl : MySqlDdl)
                db.Database.ExecuteSqlRaw(sql);
        }
    }
}
