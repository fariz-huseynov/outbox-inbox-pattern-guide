using System.Diagnostics;

namespace Orders.Api.Outbox;

public static class OutboxTelemetry
{
    public const string SourceName = "Orders.Outbox";

    public static readonly ActivitySource Source = new(SourceName);
}
