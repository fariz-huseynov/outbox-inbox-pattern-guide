using System.ComponentModel.DataAnnotations;

namespace Orders.Api.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>How often the publisher looks for new rows. Lower means less delay and more queries.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:01:00")]
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(1);

    [Range(1, 500)]
    public int BatchSize { get; init; } = 20;
}
