using System.Text.Json;
using Microsoft.Extensions.Options;
using Orders.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shipping.Worker.Messaging;

namespace Shipping.Worker;

public sealed class OrderPlacedConsumer(IOptions<RabbitMqOptions> options, ILogger<OrderPlacedConsumer> logger) : BackgroundService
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
        var message = TryDeserialize(delivery.Body);
        if (message is null)
        {
            // Retrying cannot fix a message we cannot read, so it must not go back to the queue.
            logger.LogWarning("Rejected unreadable message {MessageId}", delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, ct);
            return;
        }

        logger.LogInformation(
            "Received order {OrderId} (message {MessageId}, redelivered: {Redelivered}) with {LineCount} lines",
            message.OrderId, delivery.BasicProperties.MessageId, delivery.Redelivered, message.Lines.Count);

        // Ack only after the work is done: if the worker dies before this line, the broker delivers the message again.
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
