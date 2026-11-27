namespace Orders.Contracts;

/// <summary>
/// Published by Orders.Api after an order is saved. Consumers depend on this shape, so change it
/// only by adding optional fields; a breaking change gets a new type name (OrderPlaced.v2).
/// </summary>
public sealed record OrderPlaced(Guid OrderId, string CustomerEmail, DateTimeOffset PlacedAt, IReadOnlyList<OrderPlacedLine> Lines)
{
    public const string MessageType = "orders.order-placed.v1";
}

public sealed record OrderPlacedLine(string Sku, int Quantity);
