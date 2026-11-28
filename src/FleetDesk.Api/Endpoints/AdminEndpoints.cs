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
        var g = app.MapGroup("/api/admin").RequireAuthorization("AdminOnly").WithTags("Admin");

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

        g.MapGet("/reports/utilisation", async (FleetDbContext db, DateOnly from, DateOnly to) =>
        {
            if (to <= from) return Results.BadRequest(new { error = "to must be after from" });
            if (to.DayNumber - from.DayNumber > 366) return Results.BadRequest(new { error = "Choose at most one year." });
            var cars = await db.Vehicles.ToListAsync();
            var bookings = await db.Bookings.Where(b => b.PickupDate < to && from < b.ReturnDate).ToListAsync();
            return Results.Ok(Reports.Utilisation(cars, bookings, from, to));
        });

        g.MapGet("/reports/revenue", async (FleetDbContext db, int year) =>
        {
            if (year is < 2000 or > 2100) return Results.BadRequest(new { error = "Year out of range." });
            var bookings = await db.Bookings.Where(b => b.PickupDate.Year == year).ToListAsync();
            return Results.Ok(Reports.RevenueByMonth(bookings, year));
        });

        g.MapGet("/audit", async (FleetDbContext db) =>
            Results.Ok(await db.AuditLog.OrderByDescending(a => a.Id).Take(200).ToListAsync()));
    }
}
