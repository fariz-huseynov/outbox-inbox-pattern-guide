namespace Orders.Api.Orders;

public sealed record OrderResponse(Guid Id, string CustomerEmail, DateTimeOffset PlacedAt, IReadOnlyList<OrderLineResponse> Items)
{
    public static OrderResponse From(Order order) => new(
        order.Id,
        order.CustomerEmail,
        order.PlacedAt,
        [.. order.Lines.Select(l => new OrderLineResponse(l.Sku, l.Quantity))]);
}

public sealed record OrderLineResponse(string Sku, int Quantity);
