namespace Shipping.Worker.Inbox;

/// <summary>A message this service has already handled. The primary key on MessageId is what makes handling idempotent.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; init; }
    public required string Type { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}
