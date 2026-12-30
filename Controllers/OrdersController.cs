using System.Diagnostics;
using EfCoreNPlusOneDemo.Data;
using EfCoreNPlusOneDemo.DTOs;
using EfCoreNPlusOneDemo.Interceptors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EfCoreNPlusOneDemo.Controllers;

[ApiController]
[Route("api/orders")]
[Produces("application/json")]
public class OrdersController(
    AppDbContext dbContext,
    QueryCountInterceptor queryCounter) : ControllerBase
{
    /// <summary>
    /// Slow (N+1 Bug): Fetches all orders first, then issues separate queries inside a loop
    /// to load each order's customer and line items (1 + 2N total SQL queries).
    /// </summary>
    [HttpGet("slow")]
    [ProducesResponseType(typeof(OrdersResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OrdersResponseDto>> GetOrdersSlow(CancellationToken cancellationToken)
    {
        queryCounter.Reset();
        var stopwatch = Stopwatch.StartNew();

        // Query 1: Load all orders without eager loading related entities.
        var orders = await dbContext.Orders
            .OrderByDescending(o => o.OrderDateUtc)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);

        var orderDtos = new List<OrderDto>(orders.Count);

        // N+1 Bottleneck: Each iteration executes two additional round-trip queries
        // (1 for the customer + 1 for the order items) => 1 + (2 * N) queries total.
        foreach (var order in orders)
        {
            var customer = await dbContext.Customers
                .FirstAsync(c => c.Id == order.CustomerId, cancellationToken);

            var items = await dbContext.OrderItems
                .Where(i => i.OrderId == order.Id)
                .OrderBy(i => i.Id)
                .ToListAsync(cancellationToken);

            var itemDtos = items.Select(i => new OrderItemDto
            {
                Id = i.Id,
                ProductName = i.ProductName,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                LineTotal = i.Quantity * i.UnitPrice
            }).ToList();

            orderDtos.Add(new OrderDto
            {
                Id = order.Id,
                OrderNumber = order.OrderNumber,
                OrderDateUtc = order.OrderDateUtc,
                Status = order.Status,
                CustomerName = customer.FullName,
                CustomerEmail = customer.Email,
                TotalAmount = itemDtos.Sum(i => i.LineTotal),
                Items = itemDtos
            });
        }

        stopwatch.Stop();

        return Ok(new OrdersResponseDto
        {
            Strategy = "Slow (N+1 anti-pattern: per-order queries inside foreach loop)",
            QueryCount = queryCounter.QueryCount,
            ElapsedMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
            OrderCount = orderDtos.Count,
            Orders = orderDtos
        });
    }

    /// <summary>
    /// Fast (Optimized): Eliminates the N+1 bottleneck using AsNoTracking(), eager loading
    /// with Include(), and DTO projection with Select() so all data is fetched in 1 SQL query.
    /// </summary>
    [HttpGet("fast")]
    [ProducesResponseType(typeof(OrdersResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OrdersResponseDto>> GetOrdersFast(CancellationToken cancellationToken)
    {
        queryCounter.Reset();
        var stopwatch = Stopwatch.StartNew();

        // Single SQL query:
        // - AsNoTracking() disables EF Core change tracking for faster read-only execution.
        // - Include() eagerly loads Customer and Items via SQL JOINs in one round-trip.
        var orders = await dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .OrderByDescending(o => o.OrderDateUtc)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);

        // Project entities into lean response DTOs.
        var orderDtos = orders.Select(o =>
        {
            var itemDtos = o.Items
                .OrderBy(i => i.Id)
                .Select(i => new OrderItemDto
                {
                    Id = i.Id,
                    ProductName = i.ProductName,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    LineTotal = i.Quantity * i.UnitPrice
                })
                .ToList();

            return new OrderDto
            {
                Id = o.Id,
                OrderNumber = o.OrderNumber,
                OrderDateUtc = o.OrderDateUtc,
                Status = o.Status,
                CustomerName = o.Customer.FullName,
                CustomerEmail = o.Customer.Email,
                TotalAmount = itemDtos.Sum(i => i.LineTotal),
                Items = itemDtos
            };
        }).ToList();

        stopwatch.Stop();

        return Ok(new OrdersResponseDto
        {
            Strategy = "Fast (Optimized: AsNoTracking + Include eager loading + Select projection)",
            QueryCount = queryCounter.QueryCount,
            ElapsedMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
            OrderCount = orderDtos.Count,
            Orders = orderDtos
        });
    }
}
