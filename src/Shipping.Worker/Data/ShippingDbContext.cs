using Microsoft.EntityFrameworkCore;
using Shipping.Worker.Inbox;
using Shipping.Worker.Shipments;

namespace Shipping.Worker.Data;

public sealed class ShippingDbContext(DbContextOptions<ShippingDbContext> options) : DbContext(options)
{
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<Shipment> Shipments => Set<Shipment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxMessage>(message =>
        {
            message.HasKey(m => m.MessageId);
            message.Property(m => m.Type).HasMaxLength(200);
        });

        modelBuilder.Entity<Shipment>(shipment =>
        {
            shipment.HasKey(s => s.Id);
            shipment.Property(s => s.CustomerEmail).HasMaxLength(254);
            shipment.HasIndex(s => s.OrderId).IsUnique();
        });
    }
}
