using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FleetDesk.Api.Data;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Endpoints;
using FleetDesk.Api.Security;
using FleetDesk.Api.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FleetDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Fleet") ?? "Data Source=fleetdesk.db"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Audit>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();   // PBKDF2 with salt
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "fleetdesk.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(2);
        o.SlidingExpiration = true;
        // An API should answer 401/403, not redirect to an HTML login page.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
        // Re-check the account on every request, so a role change or demotion takes effect at once
        // instead of when the cookie expires.
        o.Events.OnValidatePrincipal = AuthEndpoints.ValidatePrincipalAsync;
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminOnly", p => p.RequireRole(nameof(Role.Admin)))
    .AddPolicy("StaffOrAdmin", p => p.RequireRole(nameof(Role.Staff), nameof(Role.Admin)));

int loginPermits = builder.Configuration.GetValue("FleetDesk:LoginRequestsPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPermits, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "FleetDesk API",
        Version = "v1",
        Description = "Car rental demo API. Sign in with POST /api/auth/login (sets an HttpOnly cookie). "
                      + "Every POST must also send the header X-FleetDesk-Request: 1 (CSRF defence). "
                      + "All cars, prices and people are made up.",
    });
    o.AddSecurityDefinition("csrf", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Name = SecurityMiddleware.CsrfHeader,
        Description = "Any value, for example 1. Required on every POST.",
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
    db.Database.EnsureCreated();
    Seed.Run(db, app.Configuration, scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>(),
        app.Logger);
}

if (app.Configuration.GetValue("FleetDesk:TrustProxy", false))
{
    // Behind one reverse proxy that terminates HTTPS: trust its X-Forwarded-For/-Proto headers so the app
    // sees the real scheme (Secure cookies) and client IP (login rate limit).
    var fwd = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
    fwd.KnownNetworks.Clear();
    fwd.KnownProxies.Clear();
    app.UseForwardedHeaders(fwd);
}
app.UseSecurityHeaders();
if (app.Configuration.GetValue("FleetDesk:EnableSwagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(o => { o.DocumentTitle = "FleetDesk API"; o.SwaggerEndpoint("/swagger/v1/swagger.json", "FleetDesk v1"); });
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCsrfHeaderCheck();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapAuth();
app.MapVehicles();
app.MapBookings();
app.MapDesk();
app.MapAdmin();

app.Run();

public partial class Program;   // lets the test project start the app in memory
