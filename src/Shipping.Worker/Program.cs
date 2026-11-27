using Shipping.Worker;
using Shipping.Worker.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddOptions<RabbitMqOptions>()
    .BindConfiguration(RabbitMqOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddHostedService<OrderPlacedConsumer>();

var host = builder.Build();
host.Run();
