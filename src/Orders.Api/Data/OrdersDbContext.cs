using Microsoft.EntityFrameworkCore;
using Orders.Api.Orders;
using Orders.Api.Outbox;

namespace Orders.Api.Data;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(order =>
        {
            order.HasKey(o => o.Id);
            order.Property(o => o.CustomerEmail).HasMaxLength(254);
            // Lines only exist as part of an order, so they are owned: saved and loaded with it.
            order.OwnsMany(o => o.Lines, line =>
            {
                line.ToTable("order_lines");
                line.Property(l => l.Sku).HasMaxLength(32);
            });
        });

        modelBuilder.Entity<OutboxMessage>(message =>
        {
            message.HasKey(m => m.Id);
            message.Property(m => m.Type).HasMaxLength(200);
            message.Property(m => m.Payload).HasColumnType("jsonb");
            message.Property(m => m.LastError).HasMaxLength(OutboxMessage.MaxErrorLength);
            message.Property(m => m.TraceParent).HasMaxLength(55); // 00-<32 hex trace id>-<16 hex span id>-<2 hex flags>
            // The publisher only ever asks for unprocessed rows, oldest first; a partial index keeps that cheap
            // no matter how many processed rows pile up.
            message.HasIndex(m => m.OccurredAt).HasFilter("processed_at IS NULL");
        });
    }
}
