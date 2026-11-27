using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Orders.Api.Data;

namespace Orders.Api.Outbox;

/// <summary>
/// Reports how far publishing is behind: the age of the oldest message still waiting, and how many messages were
/// given up on. A growing lag means events are not reaching other services, even though every request succeeds.
/// </summary>
public sealed class OutboxLagHealthCheck(OrdersDbContext db, IOptions<OutboxOptions> options, TimeProvider clock) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        var oldestPending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null && m.Attempts < settings.MaxAttempts)
            .MinAsync(m => (DateTimeOffset?)m.OccurredAt, cancellationToken);
        var givenUp = await db.OutboxMessages
            .CountAsync(m => m.ProcessedAt == null && m.Attempts >= settings.MaxAttempts, cancellationToken);

        var lag = oldestPending is { } oldest ? clock.GetUtcNow() - oldest : TimeSpan.Zero;
        var data = new Dictionary<string, object>
        {
            ["lagSeconds"] = Math.Round(lag.TotalSeconds, 1),
            ["givenUp"] = givenUp,
        };

        if (lag > settings.LagUnhealthyThreshold)
        {
            // context.Registration.FailureStatus, so the registration decides how bad "very late" is.
            return new HealthCheckResult(context.Registration.FailureStatus, $"Oldest pending outbox message is {lag:g} old.", data: data);
        }

        if (lag > settings.LagDegradedThreshold || givenUp > 0)
        {
            return HealthCheckResult.Degraded($"Outbox lag {lag:g}, {givenUp} message(s) given up.", data: data);
        }

        return HealthCheckResult.Healthy($"Outbox lag {lag:g}.", data);
    }
}
