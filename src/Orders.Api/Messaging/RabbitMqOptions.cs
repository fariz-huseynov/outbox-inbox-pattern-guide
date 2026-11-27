using System.ComponentModel.DataAnnotations;

namespace Orders.Api.Messaging;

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

    /// <summary>The topic exchange Orders.Api publishes its events to.</summary>
    [Required]
    public string Exchange { get; init; } = "";
}
