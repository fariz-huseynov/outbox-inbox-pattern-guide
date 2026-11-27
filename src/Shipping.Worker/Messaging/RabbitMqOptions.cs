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

    /// <summary>Where the broker sends messages this service rejects or gives up on.</summary>
    [Required]
    public string DeadLetterExchange { get; init; } = "";

    /// <summary>Holds dead-lettered messages until a person inspects them.</summary>
    [Required]
    public string DeadLetterQueue { get; init; } = "";

    /// <summary>How many times a requeued message is delivered before the broker dead-letters it.</summary>
    [Range(1, 100)]
    public int DeliveryLimit { get; init; } = 5;

    /// <summary>How long to wait before handing a failed message back to the queue.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan RequeueDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How many unacknowledged messages the broker may push to this consumer at once.</summary>
    [Range(1, 1000)]
    public ushort PrefetchCount { get; init; } = 10;
}
