using System.Security.Claims;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record RoleChange(Role Role);
public record UserDto(int Id, string Email, string FullName, string Role);

public static class AdminEndpoints
{
    public static void MapAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin").RequireAuthorization("AdminOnly");

        g.MapGet("/users", async (FleetDbContext db) =>
            Results.Ok((await db.Users.OrderBy(u => u.Email).ToListAsync())
                .Select(u => new UserDto(u.Id, u.Email, u.FullName, u.Role.ToString()))));

        // Admins can move accounts between Customer and Staff. Nobody can be made Admin through the API
        // (admins come from configuration), and an admin cannot change their own role.
        g.MapPost("/users/{id:int}/role", async (int id, RoleChange change, ClaimsPrincipal me, FleetDbContext db,
            Audit audit) =>
        {
            if (change.Role == Role.Admin)
                return Results.BadRequest(new { error = "Admins are created from configuration, not through the API." });
            var u = await db.Users.FindAsync(id);
            if (u is null) return Results.NotFound();
            if (u.Id == me.UserId() || u.Role == Role.Admin)
                return Results.Conflict(new { error = "Admin accounts cannot be changed here." });
            var old = u.Role;
            u.Role = change.Role;
            await db.SaveChangesAsync();
            await audit.WriteAsync("role_changed", me.UserId(), $"user {id}: {old} -> {change.Role}");
            return Results.Ok(new UserDto(u.Id, u.Email, u.FullName, u.Role.ToString()));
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
