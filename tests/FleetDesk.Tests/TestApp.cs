using System.Net.Http.Json;
using FleetDesk.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FleetDesk.Tests;

/// <summary>A clock the tests control. "Now" is Monday 2 March 2026, 10:00 SAST.</summary>
public class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 3, 2, 10, 0, 0, TimeSpan.FromHours(2));
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("SAST", TimeSpan.FromHours(2), "SAST", "SAST");
}

/// <summary>Runs the real app in memory with its own throwaway SQLite file.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@fleetdesk.test";
    public const string AdminPassword = "test-only-admin-pass-1";   // used only by this in-memory test app
    public const string StaffEmail = "desk@fleetdesk.test";
    public const string StaffPassword = "test-only-staff-pass-1";   // used only by this in-memory test app
    public FakeClock Clock { get; } = new();
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"fleetdesk-test-{Guid.NewGuid():N}.db");
    private readonly int _loginPermits;

    public TestApp(int loginPermits = 1000) => _loginPermits = loginPermits;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Fleet", $"Data Source={_dbPath};Pooling=False");
        builder.UseSetting("FleetDesk:AdminEmail", AdminEmail);
        builder.UseSetting("FleetDesk:AdminPassword", AdminPassword);
        builder.UseSetting("FleetDesk:StaffEmail", StaffEmail);
        builder.UseSetting("FleetDesk:StaffPassword", StaffPassword);
        builder.UseSetting("FleetDesk:LoginRequestsPerMinute", _loginPermits.ToString());
        builder.ConfigureServices(s => s.AddSingleton<TimeProvider>(Clock));
    }

    public HttpClient Browser()
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        c.DefaultRequestHeaders.Add("X-FleetDesk-Request", "1");
        return c;
    }

    public T Db<T>(Func<FleetDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }

    public async Task<HttpClient> Customer(string email = "thabo@example.com", string password = "a-good-long-password-7")
    {
        var c = Browser();
        var reg = await c.PostAsJsonAsync("/api/auth/register",
            new { email, fullName = "Test Customer", dateOfBirth = "1995-05-05", password });
        if (reg.StatusCode != System.Net.HttpStatusCode.Conflict) reg.EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password })).EnsureSuccessStatusCode();
        return c;
    }

    public Task<HttpClient> Admin() => SignIn(AdminEmail, AdminPassword);

    public Task<HttpClient> Staff() => SignIn(StaffEmail, StaffPassword);

    public async Task<HttpClient> SignIn(string email, string password)
    {
        var c = Browser();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password })).EnsureSuccessStatusCode();
        return c;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_dbPath); } catch (IOException) { }
    }
}
