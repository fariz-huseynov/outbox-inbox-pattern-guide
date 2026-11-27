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
        await channel.QueueDeclareAsync(
            settings.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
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
        // Without a message id there is no way to detect duplicates, so such a message is as unusable as bad JSON.
        if (!Guid.TryParse(delivery.BasicProperties.MessageId, out var messageId) || TryDeserialize(delivery.Body) is not { } message)
        {
            // Retrying cannot fix a message we cannot read, so it must not go back to the queue.
            logger.LogWarning("Rejected unreadable message {MessageId}", delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, ct);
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
            // Probably temporary (the database is down): put the message back so it is tried again.
            logger.LogError(ex, "Failed to handle message {MessageId}, requeueing it", messageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, ct);
            return;
        }

        // Ack only after the transaction committed: if the worker dies before this line, the broker delivers the
        // message again and the inbox recognises it.
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
    }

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
