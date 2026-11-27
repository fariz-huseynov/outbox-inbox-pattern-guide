using Microsoft.EntityFrameworkCore;
using Shipping.Worker;
using Shipping.Worker.Data;
using Shipping.Worker.Messaging;
using Shipping.Worker.Shipments;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDbContext<ShippingDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Shipping")
        ?? throw new InvalidOperationException("Connection string 'Shipping' is missing."))
    .UseSnakeCaseNamingConvention());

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
