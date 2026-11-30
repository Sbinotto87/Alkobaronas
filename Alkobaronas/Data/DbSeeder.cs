using Alkobaronas.Models;

namespace Alkobaronas.Data
{
    public static class DbSeeder
    {
        /// <summary>Fills an empty database with the starter catalogue + two demo promotions.</summary>
        public static void Seed(AppDbContext db)
        {
            SeedCatalogue(db);
            SeedDemoBuyers(db);
        }

        private static void SeedCatalogue(AppDbContext db)
        {
            if (db.Categories.Any()) return;

            var wine = new Category { Name = "Wine" };
            var beer = new Category { Name = "Beer" };
            var ciders = new Category { Name = "Ciders" };
            var spirits = new Category { Name = "Spirits" };
            db.Categories.AddRange(wine, beer, ciders, spirits);

            var gin = new Product
            {
                Name = "London Dry Gin", Brand = "Botanist Guild", Category = spirits,
                BulkCost = 21.50m, RetailPrice = 36.99m, Stock = 20, Unit = "cases",
                Volume = "750ml", Abv = "40.0% ABV", Tags = "Gin,Botanical,Cocktail",
                Description = "Distilled with hand-forged botanicals, juniper berries, fresh cucumber, and citrus peel.",
                ImageUrl = "/img/menu/spirit2.jpg"
            };

            db.Products.AddRange(
                new Product
                {
                    Name = "Cabernet Sauvignon", Brand = "Reserve Estates", Category = wine,
                    BulkCost = 14.50m, RetailPrice = 24.99m, Stock = 45, Unit = "cases",
                    Volume = "750ml", Abv = "13.5% ABV", Tags = "Red Wine,Reserve,Dry",
                    Description = "Rich full-bodied red wine with deep notes of blackberry, cassis, and a hint of French oak finish.",
                    ImageUrl = "/img/menu/wine1.jpg"
                },
                new Product
                {
                    Name = "Hazy IPA", Brand = "Craft Brew Co.", Category = beer,
                    BulkCost = 8.20m, RetailPrice = 14.99m, Stock = 32, Unit = "cases",
                    Volume = "4-pack (330ml)", Abv = "6.8% ABV", Tags = "IPA,Craft,Unfiltered",
                    Description = "Juicy, unfiltered India Pale Ale loaded with tropical citrus and stone fruit hop aromas.",
                    ImageUrl = "/img/menu/beer1.jpg"
                },
                new Product
                {
                    Name = "Crisp Orchard Apple Cider", Brand = "Orchard House", Category = ciders,
                    BulkCost = 6.75m, RetailPrice = 11.99m, Stock = 18, Unit = "cases",
                    Volume = "4-pack (500ml)", Abv = "4.5% ABV", Tags = "Gluten-Free,Sweet,Refreshing",
                    Description = "Crafted from hand-picked fresh pressed heritage apples. Naturally gluten-free.",
                    ImageUrl = "/img/menu/cider1.jpg"
                },
                new Product
                {
                    Name = "Small Batch Bourbon", Brand = "Kentucky Heritage", Category = spirits,
                    BulkCost = 28.00m, RetailPrice = 49.99m, Stock = 14, Unit = "cases",
                    Volume = "750ml", Abv = "45.0% ABV", Tags = "Bourbon,Oak,Sipping",
                    Description = "Small batch bourbon aged in charred oak with notes of caramel, vanilla and toasted spice.",
                    ImageUrl = "/img/menu/spirit1.jpg"
                },
                new Product
                {
                    Name = "Sparkling Prosecco DOC", Brand = "Villa Bella", Category = wine,
                    BulkCost = 10.00m, RetailPrice = 18.99m, Stock = 27, Unit = "cases",
                    Volume = "750ml", Abv = "11.0% ABV", Tags = "Sparkling,Dry,Celebration",
                    Description = "Light and lively sparkling wine with crisp green apple, pear and white blossom aromas.",
                    ImageUrl = "/img/menu/wine2.jpg"
                },
                gin);

            var today = DateOnly.FromDateTime(DateTime.Today);
            db.Discounts.AddRange(
                new Discount { Name = "Winter Wine Sale", Percentage = 15, Category = wine, StartDate = today.AddDays(3), EndDate = today.AddDays(17) },
                new Discount { Name = "Gin Week", Percentage = 20, Product = gin, StartDate = today.AddDays(-2), EndDate = today.AddDays(5) });

            db.SaveChanges();
        }

        /// <summary>
        /// Demo buyers so the "User List" page has something to show.
        /// Real purchases will be added to the same tables once checkout is connected.
        /// </summary>
        private static void SeedDemoBuyers(AppDbContext db)
        {
            if (db.Customers.Any()) return;

            var products = db.Products.ToList();
            OrderItem Line(string name, decimal price, int qty)
            {
                var p = products.FirstOrDefault(x => x.Name == name);
                return new OrderItem { ProductId = p?.Id, ProductName = name, UnitPrice = p?.RetailPrice ?? price, Quantity = qty };
            }
            Order Buy(int daysAgo, int hour, params OrderItem[] items)
                => new Order { OrderDate = DateTime.Today.AddDays(-daysAgo).AddHours(hour), Items = items.ToList() };

            db.Customers.AddRange(
                new Customer
                {
                    FullName = "Jonas Kazlauskas", Email = "jonas.kazlauskas@example.com", Phone = "+370 600 11111",
                    Orders = { Buy(2, 18, Line("Cabernet Sauvignon", 24.99m, 2), Line("Hazy IPA", 14.99m, 3)),
                               Buy(21, 12, Line("Small Batch Bourbon", 49.99m, 1)) }
                },
                new Customer
                {
                    FullName = "Ieva Petrauskaite", Email = "ieva.petrauskaite@example.com", Phone = "+370 600 22222",
                    Orders = { Buy(5, 20, Line("Sparkling Prosecco DOC", 18.99m, 6)) }
                },
                new Customer
                {
                    FullName = "Tomas Jankauskas", Email = "tomas.jankauskas@example.com", Phone = "+370 600 33333",
                    Orders = { Buy(1, 16, Line("London Dry Gin", 36.99m, 1), Line("Crisp Orchard Apple Cider", 11.99m, 4)),
                               Buy(14, 19, Line("Hazy IPA", 14.99m, 6)),
                               Buy(40, 13, Line("Cabernet Sauvignon", 24.99m, 1)) }
                },
                new Customer
                {
                    FullName = "Ruta Vaitkute", Email = "ruta.vaitkute@example.com", Phone = "+370 600 44444",
                    Orders = { Buy(9, 15, Line("Crisp Orchard Apple Cider", 11.99m, 2), Line("Sparkling Prosecco DOC", 18.99m, 2)) }
                });

            db.SaveChanges();
        }
    }
}
