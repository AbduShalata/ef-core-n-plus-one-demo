# EF Core N+1 Query Demo

A clean, self-contained **ASP.NET Core 8 Web API** showcasing how to diagnose and eliminate the classic **N+1 query bottleneck** in Entity Framework Core.

It uses **SQLite** with automatic database creation and deterministic seeding on startup—so anyone can clone and run it locally with zero external database setup—and includes a **request-scoped `DbCommandInterceptor`** that counts the exact number of SQL statements executed per HTTP request and returns it directly in the API response.

---

## What Is the N+1 Query Problem?

The N+1 query problem happens when an application executes:
1. **1 query** to fetch a list of `N` parent records (e.g., `60` orders), and then
2. **N (or 2N) additional queries** inside a loop to load related records for each parent (e.g., each order's `Customer` and `OrderItems`).

With 60 seeded orders, that single endpoint silently fires **121 SQL queries** (`1 + 60 × 2`) instead of **1**. While an in-process SQLite database hides network latency, against a remote SQL Server or PostgreSQL instance even 2 ms of network round-trip per query turns 121 queries into **240+ ms of pure network overhead** per request and saturates the connection pool under load.

---

## Before vs. After Comparison

Measured against the seeded dataset (**15 customers, 60 orders, 211 order items**) on warmed local SQLite runs, returning byte-for-byte identical order payloads:

| Metric | Before (`GET /api/orders/slow`) | After (`GET /api/orders/fast`) | Improvement |
| --- | --- | --- | --- |
| **SQL Queries Executed** | **121** (`1 + 60 × 2`) | **1** | **99.2% fewer queries** |
| **Query Strategy** | Fetch orders, then query `Customers` & `OrderItems` inside `foreach` | Single `JOIN` via `.Include()` + `.AsNoTracking()` + `.Select()` DTO projection | Eliminates per-row round-trips |
| **EF Core Change Tracking** | Enabled (tracks all loaded entities) | Disabled (`.AsNoTracking()`) | Lower memory & CPU overhead |
| **Warmed Execution Time (SQLite)** | ~84–112 ms | ~9–20 ms | **~5–9× faster** locally (far higher over a network DB) |
| **Response Payload** | 60 `OrderDto` records (211 items) | Identical 60 `OrderDto` records (211 items) | 100% API parity |

### Sample JSON Response Comparison

**`GET /api/orders/slow`**
```json
{
  "strategy": "Slow (N+1 anti-pattern: per-order queries inside foreach loop)",
  "queryCount": 121,
  "elapsedMs": 96.07,
  "orderCount": 60,
  "orders": [ ... ]
}
```

**`GET /api/orders/fast`**
```json
{
  "strategy": "Fast (Optimized: AsNoTracking + Include eager loading + Select projection)",
  "queryCount": 1,
  "elapsedMs": 18.68,
  "orderCount": 60,
  "orders": [ ... ]
}
```

---

## Code Diff: Slow vs. Fast

```diff
- // Query 1: Load all orders without eager loading related entities.
- var orders = await dbContext.Orders
-     .OrderByDescending(o => o.OrderDateUtc)
-     .ThenBy(o => o.Id)
-     .ToListAsync(cancellationToken);
-
- var orderDtos = new List<OrderDto>(orders.Count);
-
- // N+1 Bottleneck: 2 extra SQL queries per order => 1 + (2 * N) queries.
- foreach (var order in orders)
- {
-     var customer = await dbContext.Customers
-         .FirstAsync(c => c.Id == order.CustomerId, cancellationToken);
-
-     var items = await dbContext.OrderItems
-         .Where(i => i.OrderId == order.Id)
-         .OrderBy(i => i.Id)
-         .ToListAsync(cancellationToken);
-
-     // Map to OrderDto ...
- }
+ // Single SQL query:
+ // - AsNoTracking() skips change-tracking overhead for read-only queries.
+ // - Include() eagerly loads Customer and Items in a single JOIN round-trip.
+ var orders = await dbContext.Orders
+     .AsNoTracking()
+     .Include(o => o.Customer)
+     .Include(o => o.Items)
+     .OrderByDescending(o => o.OrderDateUtc)
+     .ThenBy(o => o.Id)
+     .ToListAsync(cancellationToken);
+
+ // Project into lean DTOs using Select().
+ var orderDtos = orders.Select(o => new OrderDto { ... }).ToList();
```

> **Tip for very wide tables:** When tables contain many columns not needed by the response, you can also move `.Select(o => new OrderDto { ... })` directly onto the `IQueryable` before `ToListAsync()` (SQL-level projection). EF Core will automatically generate the required `JOIN`s without needing `.Include()` and fetch only the projected columns. (Note: when running on SQLite, aggregate functions like `Sum()` on `decimal` must be computed in C# after materialization, whereas SQL Server and PostgreSQL translate them natively.)

---

## How Per-Request Query Counting Works

[`Interceptors/QueryCountInterceptor.cs`](Interceptors/QueryCountInterceptor.cs) subclasses EF Core's `DbCommandInterceptor` and overrides `ReaderExecuting[Async]`, `ScalarExecuting[Async]`, and `NonQueryExecuting[Async]` with thread-safe `Interlocked.Increment` calls.

In [`Program.cs`](Program.cs), the interceptor is registered as **scoped** and attached to `AppDbContext` per request:

```csharp
builder.Services.AddScoped<QueryCountInterceptor>();

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    options.UseSqlite(connectionString)
           .AddInterceptors(serviceProvider.GetRequiredService<QueryCountInterceptor>());
});
```

Because `OrdersController` receives the same scoped `QueryCountInterceptor` instance, it reads the exact number of SQL commands executed for that HTTP request without interfering with concurrent requests. EF Core SQL command logging is also enabled at `Information` level in `appsettings.json` so every generated SQL statement prints directly to the console.

---

## Project Structure

```text
ef-core-n-plus-one-demo/
├── Controllers/
│   └── OrdersController.cs         # GET /api/orders/slow and GET /api/orders/fast
├── Data/
│   ├── AppDbContext.cs             # EF Core DbContext, relationships, and indexes
│   └── DbInitializer.cs            # Startup DB creation & deterministic seed data
├── DTOs/
│   ├── OrderDto.cs
│   ├── OrderItemDto.cs
│   └── OrdersResponseDto.cs        # Shared response envelope (queryCount, elapsedMs, orders)
├── Interceptors/
│   └── QueryCountInterceptor.cs    # Request-scoped EF Core DbCommandInterceptor
├── Models/
│   ├── Customer.cs
│   ├── Order.cs
│   └── OrderItem.cs
├── Properties/
│   └── launchSettings.json
├── appsettings.json                # SQLite connection string & EF Core SQL logging
├── EfCoreNPlusOneDemo.csproj
├── Program.cs
├── .gitignore
└── README.md
```

---

## Running Locally

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 1. Clone and Run
```bash
git clone https://github.com/AbduShalata/ef-core-n-plus-one-demo.git
cd ef-core-n-plus-one-demo
dotnet run
```

On first startup, the API automatically creates `orders_demo.db` and seeds **15 customers**, **60 orders**, and **211 order items**.

### 2. Test in Swagger UI
Open your browser to:
```text
http://localhost:5180/swagger
```
(Navigating to `http://localhost:5180/` redirects straight to `/swagger`.)

Run **`GET /api/orders/slow`** and **`GET /api/orders/fast`** side by side, and watch your terminal to see the flood of 121 SQL statements vs. the single `JOIN` query.

### 3. Or Compare via `curl`
```bash
curl -s http://localhost:5180/api/orders/slow | jq '{strategy, queryCount, elapsedMs, orderCount}'
curl -s http://localhost:5180/api/orders/fast | jq '{strategy, queryCount, elapsedMs, orderCount}'
```

---

## Swapping SQLite for SQL Server

The domain configuration (`AppDbContext` precision, max lengths, foreign keys, and indexes) is already provider-agnostic. To run against SQL Server instead of SQLite:

1. **Swap the NuGet package** in `EfCoreNPlusOneDemo.csproj`:
   ```bash
   dotnet remove package Microsoft.EntityFrameworkCore.Sqlite
   dotnet add package Microsoft.EntityFrameworkCore.SqlServer --version 8.0.11
   ```

2. **Update the provider registration** in `Program.cs`:
   ```csharp
   options.UseSqlServer(connectionString)
          .AddInterceptors(serviceProvider.GetRequiredService<QueryCountInterceptor>());
   ```

3. **Update the connection string** in `appsettings.json`:
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=EfCoreNPlusOneDemo;Trusted_Connection=True;TrustServerCertificate=True"
   }
   ```

4. *(Optional)* For production environments, replace `EnsureCreatedAsync()` in `DbInitializer` with EF Core Migrations (`dotnet ef migrations add InitialCreate` + `await context.Database.MigrateAsync()`).
