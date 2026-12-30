namespace EfCoreNPlusOneDemo.DTOs;

/// <summary>
/// Standardized response envelope returned by both the slow (N+1) and fast (optimized) endpoints
/// so reviewers can compare queryCount, elapsedMs, and payload parity side by side.
/// </summary>
public sealed class OrdersResponseDto
{
    public string Strategy { get; init; } = string.Empty;
    public int QueryCount { get; init; }
    public double ElapsedMs { get; init; }
    public int OrderCount { get; init; }
    public IReadOnlyList<OrderDto> Orders { get; init; } = [];
}
