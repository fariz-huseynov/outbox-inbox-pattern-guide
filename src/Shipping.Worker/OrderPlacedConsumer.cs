using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Orders.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shipping.Worker.Messaging;
using Shipping.Worker.Shipments;

namespace Shipping.Worker;

public sealed class OrderPlacedConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<OrderPlacedConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
            ClientProvidedName = "Shipping.Worker",
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // Declaring is idempotent, so both sides declare what they use and either can start first.
        await channel.ExchangeDeclareAsync(settings.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(settings.DeadLetterExchange, ExchangeType.Fanout, durable: true, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            settings.DeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: stoppingToken);
        await channel.QueueBindAsync(settings.DeadLetterQueue, settings.DeadLetterExchange, routingKey: "", cancellationToken: stoppingToken);

        // Queue arguments are fixed when a queue is created; declaring it again with different ones fails.
        await channel.QueueDeclareAsync(
            settings.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = settings.DeadLetterExchange,
                ["x-delivery-limit"] = settings.DeliveryLimit,
            },
            cancellationToken: stoppingToken);
        await channel.QueueBindAsync(settings.Queue, settings.Exchange, OrderPlaced.MessageType, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: settings.PrefetchCount, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, stoppingToken);
        await channel.BasicConsumeAsync(settings.Queue, autoAck: false, consumer, stoppingToken);

        logger.LogInformation("Consuming {Queue}", settings.Queue);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        // Continue the trace the publisher started; the inbox queries and logs below become part of it.
        using var activity = InboxTelemetry.Source.StartActivity(
            $"{delivery.RoutingKey} process", ActivityKind.Consumer, ParentContext(delivery));
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", options.Value.Queue);
        activity?.SetTag("messaging.message.id", delivery.BasicProperties.MessageId);

        // Without a message id there is no way to detect duplicates, so such a message is as unusable as bad JSON.
        if (!Guid.TryParse(delivery.BasicProperties.MessageId, out var messageId) || TryDeserialize(delivery.Body) is not { } message)
        {
            // Retrying cannot fix a message we cannot read, so it goes straight to the dead-letter queue.
            activity?.SetStatus(ActivityStatusCode.Error, "Unreadable message");
            logger.LogWarning("Dead-lettered unreadable message {MessageId}", delivery.BasicProperties.MessageId);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, ct);
            return;
        }

        logger.LogInformation(
            "Received order {OrderId} (message {MessageId}, redelivered: {Redelivered})",
            message.OrderId, messageId, delivery.Redelivered);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<OrderPlacedHandler>().HandleAsync(messageId, message, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

            // Probably temporary (the database is down): put the message back so it is tried again. The queue's
            // delivery limit dead-letters it if the error never goes away. Since RabbitMQ 4.3 only basic.reject counts
            // towards that limit; basic.nack with requeue would loop forever.
            // The first delivery plus DeliveryLimit redeliveries.
            logger.LogError(ex, "Failed to handle message {MessageId} (attempt {Attempt} of {MaxAttempts}), requeueing it",
                messageId, DeliveryCount(delivery) + 1, options.Value.DeliveryLimit + 1);

            // A short pause, so a database that is down for a moment is not hammered with instant redeliveries.
            await Task.Delay(options.Value.RequeueDelay, ct);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: true, ct);
            return;
        }

        // Ack only after the transaction committed: if the worker dies before this line, the broker delivers the
        // message again and the inbox recognises it.
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
    }

    /// <summary>The trace context from the traceparent header, or none if the message has no (valid) header.</summary>
    private static ActivityContext ParentContext(BasicDeliverEventArgs delivery)
    {
        // RabbitMQ.Client delivers string header values as UTF-8 bytes.
        var traceParent = delivery.BasicProperties.Headers?.TryGetValue("traceparent", out var value) == true && value is byte[] bytes
            ? Encoding.UTF8.GetString(bytes)
            : null;
        return ActivityContext.TryParse(traceParent, traceState: null, out var context) ? context : default;
    }

    /// <summary>How many times a quorum queue has delivered this message before (0 on the first delivery).</summary>
    private static long DeliveryCount(BasicDeliverEventArgs delivery) =>
        delivery.BasicProperties.Headers?.TryGetValue("x-delivery-count", out var value) == true
            ? value switch { long l => l, int i => i, _ => 0 }
            : 0;

    private static OrderPlaced? TryDeserialize(ReadOnlyMemory<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<OrderPlaced>(body.Span, StrictJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A missing or null field makes the message unreadable too, instead of failing later in the handler.
    private static readonly JsonSerializerOptions StrictJson = new(JsonSerializerOptions.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };
}
