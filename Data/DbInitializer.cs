using EfCoreNPlusOneDemo.Models;
using Microsoft.EntityFrameworkCore;

namespace EfCoreNPlusOneDemo.Data;

/// <summary>
/// Creates the SQLite database on startup and seeds deterministic sample data
/// so the N+1 performance impact is immediately observable out of the box.
/// </summary>
public static class DbInitializer
{
    public static async Task SeedAsync(AppDbContext context)
    {
        await context.Database.EnsureCreatedAsync();

        if (await context.Orders.AnyAsync())
        {
            return;
        }

        // Fixed seed ensures every run generates the exact same dataset (15 customers, 60 orders, ~210 line items).
        var rng = new Random(42);
        var baseDate = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);

        var customerSeeds = new (string Name, string Email, string City)[]
        {
            ("Nadia Hassan", "nadia.hassan@example.com", "Cairo"),
            ("Liam Carter", "liam.carter@example.com", "London"),
            ("Sofia Rossi", "sofia.rossi@example.com", "Milan"),
            ("Omar Farouk", "omar.farouk@example.com", "Alexandria"),
            ("Hannah Brooks", "hannah.brooks@example.com", "Austin"),
            ("Kenji Takahashi", "kenji.takahashi@example.com", "Tokyo"),
            ("Elena Morales", "elena.morales@example.com", "Madrid"),
            ("Noah Lindqvist", "noah.lindqvist@example.com", "Stockholm"),
            ("Priya Nair", "priya.nair@example.com", "Bengaluru"),
            ("Lucas Meyer", "lucas.meyer@example.com", "Berlin"),
            ("Amina Diallo", "amina.diallo@example.com", "Paris"),
            ("Daniel Kim", "daniel.kim@example.com", "Seoul"),
            ("Chloe Bennett", "chloe.bennett@example.com", "Toronto"),
            ("Tariq Mansour", "tariq.mansour@example.com", "Dubai"),
            ("Maya Patel", "maya.patel@example.com", "Chicago")
        };

        var customers = customerSeeds.Select((c, idx) => new Customer
        {
            FullName = c.Name,
            Email = c.Email,
            City = c.City,
            CreatedAtUtc = baseDate.AddDays(-90 + idx * 3)
        }).ToList();

        context.Customers.AddRange(customers);
        await context.SaveChangesAsync();

        var catalog = new (string Name, decimal Price)[]
        {
            ("Mechanical Keyboard (75%)", 129.99m),
            ("USB-C Docking Station", 89.50m),
            ("Ergonomic Wireless Mouse", 64.00m),
            ("27-inch 4K Monitor", 389.00m),
            ("Noise-Cancelling Headphones", 249.00m),
            ("Laptop Aluminum Stand", 42.50m),
            ("1TB NVMe External SSD", 114.99m),
            ("4K Webcam with Privacy Shutter", 79.95m),
            ("Desk Mat (Wool Felt)", 29.00m),
            ("65W GaN Fast Charger", 39.99m),
            ("Monitor Light Bar", 54.00m),
            ("Braided USB-C Cable (2m)", 14.99m)
        };

        var statuses = new[] { "Paid", "Shipped", "Delivered", "Processing" };
        var orders = new List<Order>(capacity: 60);

        for (var i = 1; i <= 60; i++)
        {
            var customer = customers[rng.Next(customers.Count)];
            var itemCount = rng.Next(2, 6); // 2 to 5 items per order

            var selectedProducts = catalog
                .OrderBy(_ => rng.Next())
                .Take(itemCount)
                .ToList();

            var order = new Order
            {
                OrderNumber = $"ORD-2026-{i:D4}",
                OrderDateUtc = baseDate.AddHours(i * 11 + rng.Next(0, 8)),
                Status = statuses[rng.Next(statuses.Length)],
                CustomerId = customer.Id,
                Items = selectedProducts.Select(p => new OrderItem
                {
                    ProductName = p.Name,
                    Quantity = rng.Next(1, 4),
                    UnitPrice = p.Price
                }).ToList()
            };

            orders.Add(order);
        }

        context.Orders.AddRange(orders);
        await context.SaveChangesAsync();
    }
}
