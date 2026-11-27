using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orders.Api.Data;
using Orders.Api.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Orders.Api.Outbox;

/// <summary>
/// Moves outbox rows to RabbitMQ. A row is marked processed only after the broker confirms it, so a crash at any
/// point means the row is sent again later: delivery is at-least-once, never at-most-once.
/// </summary>
public sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    RabbitMqConnection rabbit,
    IOptions<OutboxOptions> outboxOptions,
    IOptions<RabbitMqOptions> rabbitOptions,
    TimeProvider clock,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(outboxOptions.Value.PollingInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // The database or the broker is unavailable. The rows stay in the outbox; try again on the next tick.
                logger.LogWarning(ex, "Outbox publishing failed, retrying on the next tick");
            }
        }
    }

    private async Task PublishPendingAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();

        var batch = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(outboxOptions.Value.BatchSize)
            .ToListAsync(ct);

        if (batch.Count == 0)
        {
            return;
        }

        var exchange = rabbitOptions.Value.Exchange;
        var connection = await rabbit.GetAsync(ct);

        // With confirmation tracking on, BasicPublishAsync only returns once the broker has confirmed the message.
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        foreach (var message in batch)
        {
            var properties = new BasicProperties
            {
                MessageId = message.Id.ToString(),
                Type = message.Type,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(message.OccurredAt.ToUnixTimeSeconds()),
            };

            try
            {
                // mandatory: true makes the broker hand the message back if no queue is bound, instead of dropping it.
                await channel.BasicPublishAsync(exchange, message.Type, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), ct);
            }
            catch (PublishException ex)
            {
                // Stop here so later messages are not sent ahead of this one; it is retried on the next tick.
                logger.LogWarning(ex, "Broker did not accept outbox message {MessageId} ({MessageType})", message.Id, message.Type);
                break;
            }

            message.ProcessedAt = clock.GetUtcNow();
            logger.LogInformation("Published outbox message {MessageId} ({MessageType})", message.Id, message.Type);
        }

        // Not cancellable: the messages above are already at the broker, so recording that is worth finishing.
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
