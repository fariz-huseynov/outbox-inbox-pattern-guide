namespace Orders.Api.Orders;

public sealed class Order
{
    public Guid Id { get; init; }
    public required string CustomerEmail { get; init; }
    public DateTimeOffset PlacedAt { get; init; }
    public List<OrderLine> Lines { get; init; } = [];
}
