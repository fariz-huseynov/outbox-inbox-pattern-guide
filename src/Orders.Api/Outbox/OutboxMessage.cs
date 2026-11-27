using System.Text.Json;

namespace Orders.Api.Outbox;

/// <summary>An event waiting to be published. Saved in the same transaction as the change it describes.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }

    public static OutboxMessage Create<T>(string type, T payload, DateTimeOffset occurredAt) => new()
    {
        // The id doubles as the message id consumers use to detect duplicates.
        Id = Guid.CreateVersion7(),
        Type = type,
        Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
        OccurredAt = occurredAt,
    };
}
