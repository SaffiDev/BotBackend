using Microsoft.EntityFrameworkCore;

namespace BotBackend;

public class AppDbContext : DbContext
{
    public DbSet<Booking> Bookings { get; set; } = null!;
    public DbSet<Master> Masters { get; set; } 
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }
    public AppDbContext()
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSqlite("Data Source=bookings.db");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Booking>().HasIndex(b => b.CreateTime);
        modelBuilder.Entity<Booking>().HasIndex(b => b.UserId);
    }
}