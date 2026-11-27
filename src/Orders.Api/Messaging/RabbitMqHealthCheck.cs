using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Orders.Api.Messaging;

/// <summary>Reuses the app's own connection, so the check reports what the publisher actually sees.</summary>
public sealed class RabbitMqHealthCheck(RabbitMqConnection rabbit) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await rabbit.GetAsync(cancellationToken);
            return connection.IsOpen
                ? HealthCheckResult.Healthy("Connected to RabbitMQ.")
                : HealthCheckResult.Unhealthy("The RabbitMQ connection is closed; the client is trying to recover it.");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Cannot connect to RabbitMQ.", ex);
        }
    }
}
