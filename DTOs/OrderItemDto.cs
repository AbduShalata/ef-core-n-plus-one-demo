namespace EfCoreNPlusOneDemo.DTOs;

public sealed class OrderItemDto
{
    public int Id { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal LineTotal { get; init; }
}
