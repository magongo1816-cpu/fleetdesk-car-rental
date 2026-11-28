using FleetDesk.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FleetDesk.Api.Data;

public class FleetDbContext(DbContextOptions<FleetDbContext> options) : DbContext(options)
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // SQLite has no native decimal or DateTimeOffset ordering, so store them in sortable forms.
        var money = new ValueConverter<decimal, long>(v => (long)(v * 100), v => v / 100m);
        var instant = new ValueConverter<DateTimeOffset, long>(v => v.ToUnixTimeMilliseconds(),
            v => DateTimeOffset.FromUnixTimeMilliseconds(v));

        b.Entity<Vehicle>(e =>
        {
            e.HasIndex(v => v.RegistrationPlate).IsUnique();
            e.Property(v => v.DailyRate).HasConversion(money);
            e.Property(v => v.Category).HasConversion<string>();
            e.Property(v => v.Transmission).HasConversion<string>();
            e.ToTable(t => t.HasCheckConstraint("CK_Vehicle_Rate", "DailyRate > 0"));
        });
        b.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Role).HasConversion<string>();
        });
        b.Entity<Booking>(e =>
        {
            e.Property(x => x.TotalPrice).HasConversion(money);
            e.Property(x => x.CancellationFee).HasConversion(money);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.CreatedAt).HasConversion(instant);
            e.HasIndex(x => new { x.VehicleId, x.PickupDate, x.ReturnDate });
            e.ToTable(t => t.HasCheckConstraint("CK_Booking_Dates", "ReturnDate > PickupDate"));
        });
        b.Entity<AuditEntry>(e => e.Property(a => a.At).HasConversion(instant));
    }
}
