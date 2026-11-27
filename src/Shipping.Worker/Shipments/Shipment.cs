namespace Shipping.Worker.Shipments;

public sealed class Shipment
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public required string CustomerEmail { get; init; }
    public int ItemCount { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
