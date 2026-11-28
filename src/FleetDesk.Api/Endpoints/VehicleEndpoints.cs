using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record VehicleDto(int Id, string Name, int Year, string Category, string Transmission, int Seats, decimal DailyRate);

public static class VehicleEndpoints
{
    public static VehicleDto ToDto(this Vehicle v)
        => new(v.Id, $"{v.Make} {v.Model}", v.Year, v.Category.ToString(), v.Transmission.ToString(), v.Seats, v.DailyRate);

    public static void MapVehicles(this WebApplication app)
    {
        var g = app.MapGroup("/api/vehicles").WithTags("Vehicles (public)");

        // Public search: which active cars are free for the whole date range?
        g.MapGet("/", async (FleetDbContext db, TimeProvider clock, DateOnly? from, DateOnly? to,
            VehicleCategory? category, Transmission? transmission, int? minSeats) =>
        {
            var q = db.Vehicles.Where(v => v.Active);
            if (category is not null) q = q.Where(v => v.Category == category);
            if (transmission is not null) q = q.Where(v => v.Transmission == transmission);
            if (minSeats is not null) q = q.Where(v => v.Seats >= minSeats);
            if (from is not null || to is not null)
            {
                if (from is null || to is null) return Results.BadRequest(new { error = "Give both from and to dates." });
                var errors = BookingRules.ValidateDates(from.Value, to.Value, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
                if (errors.Count > 0) return Results.BadRequest(new { errors });
                var f = from.Value; var t = to.Value;
                q = q.Where(v => !db.Bookings.Any(b => b.VehicleId == v.Id && b.Status != BookingStatus.Cancelled
                                                       && b.PickupDate < t && f < b.ReturnDate));
            }
            var cars = await q.ToListAsync();
            return Results.Ok(cars.OrderBy(v => v.DailyRate).Select(v => v.ToDto()));
        });

        g.MapGet("/{id:int}/quote", async (int id, DateOnly from, DateOnly to, bool? gps, bool? childSeat, FleetDbContext db) =>
        {
            var v = await db.Vehicles.FindAsync(id);
            if (v is null || !v.Active) return Results.NotFound();
            if (to <= from) return Results.BadRequest(new { error = "Return date must be after pickup date." });
            return Results.Ok(Pricing.Quote(v.DailyRate, from, to, gps ?? false, childSeat ?? false));
        });
    }
}
