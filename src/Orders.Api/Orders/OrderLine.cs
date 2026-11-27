namespace Orders.Api.Orders;

public sealed class OrderLine
{
    public required string Sku { get; init; }
    public int Quantity { get; init; }
}
