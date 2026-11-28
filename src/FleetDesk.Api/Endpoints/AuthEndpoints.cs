using System.Net.Mail;
using System.Security.Claims;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FleetDesk.Api.Endpoints;

public record RegisterRequest(string Email, string FullName, DateOnly DateOfBirth, string Password);
public record LoginRequest(string Email, string Password);

public static class AuthEndpoints
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    public static void MapAuth(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Account");

        g.MapPost("/register", async (RegisterRequest req, FleetDbContext db, IPasswordHasher<User> hasher,
            TimeProvider clock, Audit audit) =>
        {
            var errors = new List<string>();
            string email = (req.Email ?? "").Trim().ToLowerInvariant();
            if (!MailAddress.TryCreate(email, out _) || email.Length > 254) errors.Add("Enter a valid email address.");
            if (string.IsNullOrWhiteSpace(req.FullName) || req.FullName.Length > 100) errors.Add("Full name is required (max 100).");
            if ((req.Password ?? "").Length < 12) errors.Add("Password must be at least 12 characters.");
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            if (BookingRules.Age(req.DateOfBirth, today) < BookingRules.MinimumDriverAge)
                errors.Add($"Drivers must be at least {BookingRules.MinimumDriverAge}.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [.. errors] });
            if (await db.Users.AnyAsync(u => u.Email == email))
                return Results.Conflict(new { error = "An account with this email already exists." });

            var user = new User { Email = email, FullName = req.FullName!.Trim(), DateOfBirth = req.DateOfBirth, PasswordHash = "" };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            await audit.WriteAsync("register", user.Id);
            return Results.Created($"/api/auth/me", new { user.Id, user.Email, user.FullName });
        });

        g.MapPost("/login", async (LoginRequest req, HttpContext http, FleetDbContext db, IPasswordHasher<User> hasher,
            TimeProvider clock, Audit audit) =>
        {
            string email = (req.Email ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            var now = clock.GetUtcNow();
            if (user is null)
            {
                await audit.WriteAsync("login_failed", null, email);
                return Results.Json(new { error = "Incorrect email or password." }, statusCode: 401);
            }
            if (user.LockedUntil is { } until && until > now)
            {
                await audit.WriteAsync("login_locked", user.Id);
                return Results.Json(new { error = "Account temporarily locked. Try again later." }, statusCode: 423);
            }
            var check = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password ?? "");
            if (check == PasswordVerificationResult.Failed)
            {
                user.FailedLogins++;
                if (user.FailedLogins >= MaxFailedLogins) { user.LockedUntil = now + Lockout; user.FailedLogins = 0; }
                await db.SaveChangesAsync();
                await audit.WriteAsync("login_failed", user.Id);
                return Results.Json(new { error = "Incorrect email or password." }, statusCode: 401);
            }
            if (check == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = hasher.HashPassword(user, req.Password!);
            user.FailedLogins = 0;
            user.LockedUntil = null;
            await db.SaveChangesAsync();

            var identity = new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Role, user.Role.ToString()),
            ], CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            await audit.WriteAsync("login_ok", user.Id);
            return Results.Ok(new { user.FullName, Role = user.Role.ToString() });
        }).RequireRateLimiting("login");

        g.MapPost("/logout", async (HttpContext http, Audit audit) =>
        {
            await audit.WriteAsync("logout", http.User.UserId());
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();

        g.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(new
        {
            Id = user.UserId(),
            Name = user.Identity!.Name,
            Role = user.FindFirstValue(ClaimTypes.Role),
        })).RequireAuthorization();
    }

    public static int? UserId(this ClaimsPrincipal p)
        => int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>Staff and admins work the rental desk and may see or act on any booking.</summary>
    public static bool IsDesk(this ClaimsPrincipal p) => p.IsInRole(nameof(Role.Staff)) || p.IsInRole(nameof(Role.Admin));

    /// <summary>Rejects the cookie if the user no longer exists or their role has changed since sign-in.</summary>
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext ctx)
    {
        var id = ctx.Principal?.UserId();
        var db = ctx.HttpContext.RequestServices.GetRequiredService<FleetDbContext>();
        var role = id is null ? null : await db.Users.Where(u => u.Id == id).Select(u => (Role?)u.Role).FirstOrDefaultAsync();
        if (role is null || role.ToString() != ctx.Principal!.FindFirstValue(ClaimTypes.Role))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
