using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Orders.Api.Data;
using Orders.Api.Health;
using Orders.Api.Messaging;
using Orders.Api.Orders;
using Orders.Api.Outbox;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDbContext<OrdersDbContext>(options => options
    .UseNpgsql(
        builder.Configuration.GetConnectionString("Orders")
            ?? throw new InvalidOperationException("Connection string 'Orders' is missing."),
        // Trace SQL only when it is part of a larger operation; otherwise the publisher's polling query
        // would add a new trace every second.
        npgsql => npgsql.ConfigureDataSource(dataSource => dataSource
            .ConfigureTracing(tracing => tracing.ConfigureCommandFilter(_ => Activity.Current is not null))))
    .UseSnakeCaseNamingConvention());

builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
});
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddNpgsql()
        .AddSource(OutboxTelemetry.SourceName))
    // Reads OTEL_EXPORTER_OTLP_ENDPOINT from configuration; sends traces and logs.
    .UseOtlpExporter();

builder.Services.AddOptions<RabbitMqOptions>()
    .BindConfiguration(RabbitMqOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddOptions<OutboxOptions>()
    .BindConfiguration(OutboxOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton<RabbitMqConnection>();
builder.Services.AddHostedService<OutboxPublisher>();
builder.Services.AddHostedService<OutboxCleanup>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<OrdersDbContext>("postgresql", tags: ["ready"])
    .AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: ["ready"])
    // Never worse than Degraded (which still answers 200): a lagging outbox is a problem for every instance alike,
    // and taking all of them out of the load balancer would stop orders too.
    .AddCheck<OutboxLagHealthCheck>("outbox", failureStatus: HealthStatus.Degraded, tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // A local convenience. Real deployments apply migrations before the app starts (migration bundles).
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.MigrateAsync();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.MapGet("/", () => TypedResults.Ok(new { service = "Orders.Api" }));

// Liveness runs no checks: it only proves the process answers. A restart would not fix a database outage.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthResponseWriter.WriteAsync,
});
app.MapOrderEndpoints();

app.Run();
