using System.Diagnostics;

namespace Shipping.Worker;

public static class InboxTelemetry
{
    public const string SourceName = "Shipping.Inbox";

    public static readonly ActivitySource Source = new(SourceName);
}
