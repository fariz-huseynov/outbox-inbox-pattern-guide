using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Data;
using Orders.Api.Outbox;
using Orders.Contracts;

namespace Orders.Api.Orders;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/orders");
        orders.MapPost("/", PlaceOrder);
        orders.MapGet("/{id:guid}", GetOrder).WithName(nameof(GetOrder));
        return app;
    }

    private static async Task<CreatedAtRoute<OrderResponse>> PlaceOrder(
        PlaceOrderRequest request, OrdersDbContext db, TimeProvider clock, ILogger<Order> logger, CancellationToken ct)
    {
        var order = new Order
        {
            // Version 7 GUIDs are time-ordered, so new rows land at the end of the primary key index.
            Id = Guid.CreateVersion7(),
            CustomerEmail = request.CustomerEmail,
            PlacedAt = clock.GetUtcNow(),
            Lines = [.. request.Items.Select(i => new OrderLine { Sku = i.Sku, Quantity = i.Quantity })],
        };

        var orderPlaced = new OrderPlaced(
            order.Id,
            order.CustomerEmail,
            order.PlacedAt,
            [.. order.Lines.Select(l => new OrderPlacedLine(l.Sku, l.Quantity))]);

        db.Orders.Add(order);
        db.OutboxMessages.Add(OutboxMessage.Create(OrderPlaced.MessageType, orderPlaced, order.PlacedAt));

        // One SaveChangesAsync is one database transaction: the order and its event are saved together or not at all.
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Placed order {OrderId} with {LineCount} lines", order.Id, order.Lines.Count);
        return TypedResults.CreatedAtRoute(OrderResponse.From(order), nameof(GetOrder), new { id = order.Id });
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetOrder(Guid id, OrdersDbContext db, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(OrderResponse.From(order));
    }
}
