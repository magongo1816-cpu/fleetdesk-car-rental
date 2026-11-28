using System.Security.Claims;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record CreateBookingRequest(int VehicleId, DateOnly PickupDate, DateOnly ReturnDate, bool Gps, bool ChildSeat);
public record BookingDto(int Id, string Vehicle, DateOnly PickupDate, DateOnly ReturnDate, decimal TotalPrice,
    decimal CancellationFee, string Status);

public static class BookingEndpoints
{
    public static BookingDto ToDto(this Booking b) => new(b.Id, b.Vehicle is null ? "" : $"{b.Vehicle.Make} {b.Vehicle.Model}",
        b.PickupDate, b.ReturnDate, b.TotalPrice, b.CancellationFee, b.Status.ToString());

    public static void MapBookings(this WebApplication app)
    {
        var g = app.MapGroup("/api/bookings").RequireAuthorization();

        g.MapPost("/", async (CreateBookingRequest req, ClaimsPrincipal user, FleetDbContext db, TimeProvider clock, Audit audit) =>
        {
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            var errors = BookingRules.ValidateDates(req.PickupDate, req.ReturnDate, today);
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["dates"] = [.. errors] });

            // The availability check and the insert run in one write transaction, so two people
            // cannot book the same car for overlapping dates at the same moment.
            await using var tx = await db.Database.BeginTransactionAsync();
            var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == req.VehicleId && v.Active);
            if (vehicle is null) return Results.NotFound(new { error = "Vehicle not found." });
            bool clash = await db.Bookings.AnyAsync(b => b.VehicleId == vehicle.Id && b.Status != BookingStatus.Cancelled
                                                         && b.PickupDate < req.ReturnDate && req.PickupDate < b.ReturnDate);
            if (clash) return Results.Conflict(new { error = "This car is already booked for some of those dates." });

            var quote = Pricing.Quote(vehicle.DailyRate, req.PickupDate, req.ReturnDate, req.Gps, req.ChildSeat);
            var booking = new Booking
            {
                VehicleId = vehicle.Id, UserId = user.UserId()!.Value, PickupDate = req.PickupDate,
                ReturnDate = req.ReturnDate, Gps = req.Gps, ChildSeat = req.ChildSeat,
                TotalPrice = quote.Total, CreatedAt = clock.GetUtcNow(),
            };
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.WriteAsync("booking_created", booking.UserId, $"booking {booking.Id}");
            booking.Vehicle = vehicle;
            return Results.Created($"/api/bookings/{booking.Id}", booking.ToDto());
        });

        g.MapGet("/mine", async (ClaimsPrincipal user, FleetDbContext db) =>
        {
            int id = user.UserId()!.Value;
            var list = await db.Bookings.Include(b => b.Vehicle).Where(b => b.UserId == id).ToListAsync();
            return Results.Ok(list.OrderBy(b => b.PickupDate).Select(b => b.ToDto()));
        });

        g.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, FleetDbContext db) =>
        {
            var b = await db.Bookings.Include(x => x.Vehicle).FirstOrDefaultAsync(x => x.Id == id);
            // Return 404 (not 403) for other people's bookings so IDs cannot be probed.
            if (b is null || (b.UserId != user.UserId() && !user.IsInRole(nameof(Role.Admin)))) return Results.NotFound();
            return Results.Ok(b.ToDto());
        });

        g.MapPost("/{id:int}/cancel", async (int id, ClaimsPrincipal user, FleetDbContext db, TimeProvider clock, Audit audit) =>
        {
            var b = await db.Bookings.Include(x => x.Vehicle).FirstOrDefaultAsync(x => x.Id == id);
            if (b is null || (b.UserId != user.UserId() && !user.IsInRole(nameof(Role.Admin)))) return Results.NotFound();
            if (b.Status != BookingStatus.Confirmed)
                return Results.Conflict(new { error = "Only confirmed bookings can be cancelled." });
            b.CancellationFee = BookingRules.CancellationFee(b, b.Vehicle!.DailyRate, clock.GetLocalNow());
            b.Status = BookingStatus.Cancelled;
            await db.SaveChangesAsync();
            await audit.WriteAsync("booking_cancelled", user.UserId(), $"booking {b.Id}, fee {b.CancellationFee}");
            return Results.Ok(b.ToDto());
        });
    }
}
