using System.Diagnostics;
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

        var settings = outboxOptions.Value;
        var now = clock.GetUtcNow();

        // The row locks taken below last until this transaction ends, so no other instance can claim the same rows.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // SKIP LOCKED: rows another instance has already claimed are skipped instead of waited for, so several
        // publishers each take a different batch. FromSql turns the interpolated values into SQL parameters.
        var batch = await db.OutboxMessages
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE processed_at IS NULL
                  AND attempts < {settings.MaxAttempts}
                  AND (next_attempt_at IS NULL OR next_attempt_at <= {now})
                ORDER BY occurred_at
                LIMIT {settings.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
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
            // Continue the trace of the request that wrote the row, even though that request ended long ago.
            ActivityContext.TryParse(message.TraceParent, traceState: null, out var parent);
            using var activity = OutboxTelemetry.Source.StartActivity($"{message.Type} publish", ActivityKind.Producer, parent);
            activity?.SetTag("messaging.system", "rabbitmq");
            activity?.SetTag("messaging.destination.name", exchange);
            activity?.SetTag("messaging.message.id", message.Id.ToString());

            var properties = new BasicProperties
            {
                MessageId = message.Id.ToString(),
                Type = message.Type,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(message.OccurredAt.ToUnixTimeSeconds()),
                // The consumer reads this header to continue the same trace on its side.
                Headers = activity?.Id is { } traceParent ? new Dictionary<string, object?> { ["traceparent"] = traceParent } : null,
            };

            try
            {
                // mandatory: true makes the broker hand the message back if no queue is bound, instead of dropping it.
                await channel.BasicPublishAsync(exchange, message.Type, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), ct);
            }
            catch (PublishException ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

                // Back off this message only, so one bad message cannot hold up all the others behind it.
                message.RecordFailure(ex.Message, clock.GetUtcNow() + RetryDelay(message.Attempts + 1, settings));
                if (message.Attempts >= settings.MaxAttempts)
                {
                    logger.LogError(ex, "Gave up on outbox message {MessageId} ({MessageType}) after {Attempts} attempts",
                        message.Id, message.Type, message.Attempts);
                }
                else
                {
                    logger.LogWarning(ex, "Broker did not accept outbox message {MessageId} ({MessageType}), attempt {Attempts}, next try at {NextAttemptAt}",
                        message.Id, message.Type, message.Attempts, message.NextAttemptAt);
                }

                continue;
            }

            message.ProcessedAt = clock.GetUtcNow();
            logger.LogInformation("Published outbox message {MessageId} ({MessageType})", message.Id, message.Type);
        }

        // Not cancellable: the messages above are already at the broker, so recording that is worth finishing.
        await db.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
    }

    /// <summary>Exponential backoff (base, 2x base, 4x base, ...) capped at the maximum, with ±20% jitter.</summary>
    private static TimeSpan RetryDelay(int attempt, OutboxOptions settings)
    {
        var exponential = settings.RetryBaseDelay * Math.Pow(2, attempt - 1);
        var capped = exponential < settings.RetryMaxDelay ? exponential : settings.RetryMaxDelay;
        // Jitter spreads retries out, so many messages that failed together do not all retry in the same second.
        return capped * (0.8 + Random.Shared.NextDouble() * 0.4);
    }
}
