using Microsoft.EntityFrameworkCore;
using Orders.Api.Orders;

namespace Orders.Api.Data;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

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
    }
}
