using System.Security.Claims;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record StatusChange(BookingStatus Status);
public record DeskBookingDto(int Id, string Vehicle, string Plate, string Customer, DateOnly PickupDate,
    DateOnly ReturnDate, decimal TotalPrice, string Status);

/// <summary>The rental desk: staff and admins see every booking and record pick-ups and returns.</summary>
public static class DeskEndpoints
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

    public static void MapDesk(this WebApplication app)
    {
        var g = app.MapGroup("/api/desk").RequireAuthorization("StaffOrAdmin").WithTags("Desk (staff and admin)");

        g.MapGet("/bookings", async (FleetDbContext db, BookingStatus? status) =>
        {
            var q = db.Bookings.Include(b => b.Vehicle).Include(b => b.User).AsQueryable();
            if (status is not null) q = q.Where(b => b.Status == status);
            var list = await q.ToListAsync();
            return Results.Ok(list.OrderBy(b => b.PickupDate).Select(b => new DeskBookingDto(b.Id,
                $"{b.Vehicle!.Make} {b.Vehicle.Model}", b.Vehicle.RegistrationPlate, b.User!.FullName,
                b.PickupDate, b.ReturnDate, b.TotalPrice, b.Status.ToString())));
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
    }
}
