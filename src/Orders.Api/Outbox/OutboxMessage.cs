using System.Diagnostics;
using System.Text.Json;

namespace Orders.Api.Outbox;

/// <summary>An event waiting to be published. Saved in the same transaction as the change it describes.</summary>
public sealed class OutboxMessage
{
    public const int MaxErrorLength = 1000;

    public Guid Id { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? LastError { get; set; }

    /// <summary>The W3C trace context of the request that created the message, so publishing joins the same trace.</summary>
    public string? TraceParent { get; init; }

    public static OutboxMessage Create<T>(string type, T payload, DateTimeOffset occurredAt) => new()
    {
        // The id doubles as the message id consumers use to detect duplicates.
        Id = Guid.CreateVersion7(),
        Type = type,
        Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
        OccurredAt = occurredAt,
        TraceParent = Activity.Current?.Id,
    };

    public void RecordFailure(string error, DateTimeOffset nextAttemptAt)
    {
        Attempts++;
        LastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        NextAttemptAt = nextAttemptAt;
    }
}
