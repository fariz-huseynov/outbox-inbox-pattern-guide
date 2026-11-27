using System.ComponentModel.DataAnnotations;

namespace Shipping.Worker.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required]
    public string HostName { get; init; } = "";

    [Range(1, 65535)]
    public int Port { get; init; } = 5672;

    [Required]
    public string VirtualHost { get; init; } = "/";

    [Required]
    public string UserName { get; init; } = "";

    [Required]
    public string Password { get; init; } = "";

    /// <summary>The exchange Orders.Api publishes to.</summary>
    [Required]
    public string Exchange { get; init; } = "";

    /// <summary>This service's own queue. Each consuming service gets its own queue and its own copy of every event.</summary>
    [Required]
    public string Queue { get; init; } = "";

    /// <summary>How many unacknowledged messages the broker may push to this consumer at once.</summary>
    [Range(1, 1000)]
    public ushort PrefetchCount { get; init; } = 10;
}
