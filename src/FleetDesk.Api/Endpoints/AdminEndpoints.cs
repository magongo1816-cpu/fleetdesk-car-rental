using System.Security.Claims;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record StatusChange(BookingStatus Status);

public static class AdminEndpoints
{
    // Allowed lifecycle moves. Anything else (for example Returned -> Confirmed) is rejected.
    private static readonly Dictionary<BookingStatus, BookingStatus[]> Transitions = new()
    {
        [BookingStatus.Confirmed] = [BookingStatus.PickedUp, BookingStatus.Cancelled],
        [BookingStatus.PickedUp] = [BookingStatus.Returned],
        [BookingStatus.Returned] = [],
        [BookingStatus.Cancelled] = [],
    };

    public static bool CanMove(BookingStatus from, BookingStatus to) => Transitions[from].Contains(to);

    public static void MapAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin").RequireAuthorization("AdminOnly");

        g.MapGet("/bookings", async (FleetDbContext db) =>
        {
            var list = await db.Bookings.Include(b => b.Vehicle).ToListAsync();
            return Results.Ok(list.OrderBy(b => b.PickupDate).Select(b => b.ToDto()));
        });

        g.MapPost("/bookings/{id:int}/status", async (int id, StatusChange change, ClaimsPrincipal user,
            FleetDbContext db, Audit audit) =>
        {
            var b = await db.Bookings.Include(x => x.Vehicle).FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            if (!CanMove(b.Status, change.Status))
                return Results.Conflict(new { error = $"Cannot change a {b.Status} booking to {change.Status}." });
            b.Status = change.Status;
            await db.SaveChangesAsync();
            await audit.WriteAsync("booking_status", user.UserId(), $"booking {id} -> {change.Status}");
            return Results.Ok(b.ToDto());
        });

        g.MapGet("/utilisation", async (FleetDbContext db, DateOnly from, DateOnly to) =>
        {
            if (to <= from) return Results.BadRequest(new { error = "to must be after from" });
            int span = to.DayNumber - from.DayNumber;
            var cars = await db.Vehicles.Where(v => v.Active).ToListAsync();
            var bookings = await db.Bookings.Where(b => b.Status != BookingStatus.Cancelled
                                                        && b.PickupDate < to && from < b.ReturnDate).ToListAsync();
            var rows = cars.Select(v =>
            {
                int days = bookings.Where(b => b.VehicleId == v.Id).Sum(b =>
                    Math.Min(b.ReturnDate.DayNumber, to.DayNumber) - Math.Max(b.PickupDate.DayNumber, from.DayNumber));
                return new { Vehicle = $"{v.Make} {v.Model}", v.RegistrationPlate, BookedDays = days,
                             UtilisationPct = Math.Round(100.0 * days / span, 1) };
            }).OrderByDescending(r => r.UtilisationPct);
            return Results.Ok(rows);
        });

        g.MapGet("/audit", async (FleetDbContext db) =>
            Results.Ok(await db.AuditLog.OrderByDescending(a => a.Id).Take(200).ToListAsync()));
    }
}
