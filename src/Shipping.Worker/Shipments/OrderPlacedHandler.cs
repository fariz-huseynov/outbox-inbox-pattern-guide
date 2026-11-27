using Microsoft.EntityFrameworkCore;
using Npgsql;
using Orders.Contracts;
using Shipping.Worker.Data;
using Shipping.Worker.Inbox;

namespace Shipping.Worker.Shipments;

public sealed class OrderPlacedHandler(ShippingDbContext db, TimeProvider clock, ILogger<OrderPlacedHandler> logger)
{
    public async Task HandleAsync(Guid messageId, OrderPlaced message, CancellationToken ct)
    {
        if (await db.InboxMessages.AnyAsync(m => m.MessageId == messageId, ct))
        {
            logger.LogInformation("Skipped duplicate message {MessageId} for order {OrderId}", messageId, message.OrderId);
            return;
        }

        var now = clock.GetUtcNow();
        db.InboxMessages.Add(new InboxMessage { MessageId = messageId, Type = OrderPlaced.MessageType, ProcessedAt = now });
        db.Shipments.Add(new Shipment
        {
            Id = Guid.CreateVersion7(),
            OrderId = message.OrderId,
            CustomerEmail = message.CustomerEmail,
            ItemCount = message.Lines.Sum(l => l.Quantity),
            CreatedAt = now,
        });

        try
        {
            // The inbox row and the shipment commit together: the message counts as handled exactly when its effect exists.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two copies arrived at the same time and the other one committed first.
            logger.LogInformation("Skipped duplicate message {MessageId} for order {OrderId}", messageId, message.OrderId);
            return;
        }

        logger.LogInformation("Created shipment for order {OrderId} from message {MessageId}", message.OrderId, messageId);
    }
}
