using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Shipping.Worker;
using Shipping.Worker.Data;
using Shipping.Worker.Messaging;
using Shipping.Worker.Shipments;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDbContext<ShippingDbContext>(options => options
    .UseNpgsql(
        builder.Configuration.GetConnectionString("Shipping")
            ?? throw new InvalidOperationException("Connection string 'Shipping' is missing."),
        // Trace SQL only inside a message's trace, so startup queries do not show up as traces of their own.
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
        .AddNpgsql()
        .AddSource(InboxTelemetry.SourceName))
    .UseOtlpExporter();

builder.Services.AddOptions<RabbitMqOptions>()
    .BindConfiguration(RabbitMqOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddScoped<OrderPlacedHandler>();
builder.Services.AddHostedService<OrderPlacedConsumer>();

var host = builder.Build();

if (host.Services.GetRequiredService<IHostEnvironment>().IsDevelopment())
{
    // A local convenience, as in Orders.Api. Real deployments apply migrations before the worker starts.
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ShippingDbContext>().Database.MigrateAsync();
}

host.Run();
