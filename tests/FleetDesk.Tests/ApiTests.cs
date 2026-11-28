using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FleetDesk.Api.Domain;

namespace FleetDesk.Tests;

public class ApiTests : IDisposable
{
    private readonly TestApp _app = new();
    public void Dispose() => _app.Dispose();

    private static object Booking(int vehicleId, string from, string to, bool gps = false)
        => new { vehicleId, pickupDate = from, returnDate = to, gps, childSeat = false };

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Health_and_security_headers()
    {
        var r = await _app.Browser().GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Static_frontend_is_served()
    {
        var html = await _app.Browser().GetStringAsync("/");
        Assert.Contains("FleetDesk", html);
    }

    [Fact]
    public async Task Vehicle_search_is_public_and_sorted_by_price()
    {
        var cars = await _app.Browser().GetFromJsonAsync<JsonElement>("/api/vehicles");
        var rates = cars.EnumerateArray().Select(c => c.GetProperty("dailyRate").GetDecimal()).ToList();
        Assert.Equal(7, rates.Count);
        Assert.Equal(rates.OrderBy(x => x), rates);
        var suvs = await _app.Browser().GetFromJsonAsync<JsonElement>("/api/vehicles?category=Suv");
        Assert.All(suvs.EnumerateArray(), c => Assert.Equal("Suv", c.GetProperty("category").GetString()));
    }

    [Theory]
    [InlineData("not-an-email", "Valid Name", "1990-01-01", "long-enough-password", "valid email")]
    [InlineData("a@b.co", "Valid Name", "1990-01-01", "short", "12 characters")]
    [InlineData("a@b.co", "Valid Name", "2010-01-01", "long-enough-password", "at least 21")]
    public async Task Registration_is_validated(string email, string name, string dob, string pw, string expected)
    {
        var r = await _app.Browser().PostAsJsonAsync("/api/auth/register",
            new { email, fullName = name, dateOfBirth = dob, password = pw });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains(expected, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_case_insensitively()
    {
        await _app.Customer("dup@example.com");
        var r = await _app.Browser().PostAsJsonAsync("/api/auth/register",
            new { email = "DUP@example.com", fullName = "X", dateOfBirth = "1990-01-01", password = "long-enough-password" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Passwords_are_hashed_never_stored_plainly()
    {
        await _app.Customer("hash@example.com", "my-secret-password-9");
        var hash = _app.Db(db => db.Users.Single(u => u.Email == "hash@example.com").PasswordHash);
        Assert.DoesNotContain("my-secret-password-9", hash);
        Assert.True(hash.Length > 40);
    }

    [Fact]
    public async Task Login_cookie_is_httponly_and_samesite_strict()
    {
        var c = _app.Browser();
        await c.PostAsJsonAsync("/api/auth/register",
            new { email = "c@example.com", fullName = "C", dateOfBirth = "1990-01-01", password = "long-enough-password" });
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "c@example.com", password = "long-enough-password" });
        var cookie = r.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("fleetdesk.auth"));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("samesite=strict", cookie.ToLowerInvariant());
    }

    [Fact]
    public async Task Wrong_password_then_lockout()
    {
        await _app.Customer("lock@example.com", "right-password-123");
        var c = _app.Browser();
        for (int i = 0; i < 5; i++)
        {
            var bad = await c.PostAsJsonAsync("/api/auth/login", new { email = "lock@example.com", password = "wrong-password" });
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        }
        var locked = await c.PostAsJsonAsync("/api/auth/login", new { email = "lock@example.com", password = "right-password-123" });
        Assert.Equal((HttpStatusCode)423, locked.StatusCode);
        _app.Clock.Now = _app.Clock.Now.AddMinutes(16);
        var later = await c.PostAsJsonAsync("/api/auth/login", new { email = "lock@example.com", password = "right-password-123" });
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_gets_the_same_message_as_wrong_password()
    {
        var r = await _app.Browser().PostAsJsonAsync("/api/auth/login", new { email = "ghost@example.com", password = "whatever-123" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Equal("Incorrect email or password.", (await Json(r)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Write_requests_without_csrf_header_are_rejected()
    {
        var c = _app.CreateClient();   // no X-FleetDesk-Request header
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@b.co", password = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Booking_requires_sign_in()
    {
        var r = await _app.Browser().PostAsJsonAsync("/api/bookings", Booking(1, "2026-03-10", "2026-03-12"));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Booking_is_priced_on_the_server()
    {
        var c = await _app.Customer();
        var r = await c.PostAsJsonAsync("/api/bookings", Booking(1, "2026-03-10", "2026-03-17", gps: true));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        // Suzuki Swift R380/day x 7 = 2660, minus 10% = 2394, plus GPS 7 x 45 = 315
        Assert.Equal(2709m, (await Json(r)).GetProperty("totalPrice").GetDecimal());
    }

    [Fact]
    public async Task Overlapping_booking_is_refused_but_back_to_back_is_fine()
    {
        var a = await _app.Customer("a@example.com");
        var b = await _app.Customer("b@example.com");
        Assert.Equal(HttpStatusCode.Created, (await a.PostAsJsonAsync("/api/bookings", Booking(2, "2026-03-10", "2026-03-13"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync("/api/bookings", Booking(2, "2026-03-12", "2026-03-15"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await b.PostAsJsonAsync("/api/bookings", Booking(2, "2026-03-13", "2026-03-15"))).StatusCode);
    }

    [Fact]
    public async Task Simultaneous_requests_cannot_double_book()
    {
        var clients = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => _app.Customer($"race{i}@example.com")));
        var results = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync("/api/bookings", Booking(3, "2026-04-01", "2026-04-03"))));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, _app.Db(db => db.Bookings.Count(x => x.VehicleId == 3)));
    }

    [Fact]
    public async Task Search_hides_cars_booked_for_those_dates()
    {
        var c = await _app.Customer();
        await c.PostAsJsonAsync("/api/bookings", Booking(1, "2026-03-10", "2026-03-12"));
        var free = await _app.Browser().GetFromJsonAsync<JsonElement>("/api/vehicles?from=2026-03-11&to=2026-03-14");
        Assert.DoesNotContain(free.EnumerateArray(), v => v.GetProperty("id").GetInt32() == 1);
        Assert.Equal(6, free.GetArrayLength());
    }

    [Fact]
    public async Task Past_dates_are_rejected()
    {
        var c = await _app.Customer();
        var r = await c.PostAsJsonAsync("/api/bookings", Booking(1, "2026-03-01", "2026-03-04"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_see_or_cancel_each_others_bookings()
    {
        var owner = await _app.Customer("owner@example.com");
        var other = await _app.Customer("other@example.com");
        var created = await Json(await owner.PostAsJsonAsync("/api/bookings", Booking(4, "2026-03-20", "2026-03-22")));
        int id = created.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/bookings/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/bookings/{id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/bookings/{id}")).StatusCode);
        Assert.Empty(await other.GetFromJsonAsync<JsonElement[]>("/api/bookings/mine") ?? []);
    }

    [Fact]
    public async Task Late_cancellation_charges_one_day()
    {
        var c = await _app.Customer();
        var early = await Json(await c.PostAsJsonAsync("/api/bookings", Booking(5, "2026-03-20", "2026-03-22")));
        var late = await Json(await c.PostAsJsonAsync("/api/bookings", Booking(6, "2026-03-03", "2026-03-05")));
        var e = await Json(await c.PostAsync($"/api/bookings/{early.GetProperty("id").GetInt32()}/cancel", null));
        var l = await Json(await c.PostAsync($"/api/bookings/{late.GetProperty("id").GetInt32()}/cancel", null));
        Assert.Equal(0m, e.GetProperty("cancellationFee").GetDecimal());
        Assert.Equal(1350m, l.GetProperty("cancellationFee").GetDecimal());   // the van's daily rate
        var again = await c.PostAsync($"/api/bookings/{early.GetProperty("id").GetInt32()}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Customers_are_kept_out_of_admin_endpoints()
    {
        var c = await _app.Customer();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.Browser().GetAsync("/api/admin/audit")).StatusCode);
    }

    [Fact]
    public async Task Admin_moves_bookings_through_the_lifecycle_only()
    {
        var c = await _app.Customer();
        var b = await Json(await c.PostAsJsonAsync("/api/bookings", Booking(7, "2026-03-10", "2026-03-12")));
        int id = b.GetProperty("id").GetInt32();
        var admin = await _app.Admin();
        var skip = await admin.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "Returned" });
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "PickedUp" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "Returned" })).StatusCode);
        Assert.Equal(BookingStatus.Returned, _app.Db(db => db.Bookings.Single(x => x.Id == id).Status));
    }

    [Fact]
    public async Task Utilisation_report()
    {
        var c = await _app.Customer();
        await c.PostAsJsonAsync("/api/bookings", Booking(1, "2026-03-10", "2026-03-15"));
        var admin = await _app.Admin();
        var rows = await admin.GetFromJsonAsync<JsonElement>("/api/admin/reports/utilisation?from=2026-03-10&to=2026-03-20");
        var first = rows.EnumerateArray().First();
        Assert.Equal(5, first.GetProperty("bookedDays").GetInt32());
        Assert.Equal(50.0, first.GetProperty("utilisationPct").GetDouble());
    }

    [Fact]
    public async Task Security_events_are_audited()
    {
        await _app.Browser().PostAsJsonAsync("/api/auth/login", new { email = TestApp.AdminEmail, password = "wrong-guess-1" });
        var admin = await _app.Admin();
        var log = await admin.GetFromJsonAsync<JsonElement>("/api/admin/audit");
        var actions = log.EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("login_failed", actions);
        Assert.Contains("login_ok", actions);
    }
}

public class RateLimitTests : IDisposable
{
    private readonly TestApp _app = new(loginPermits: 3);
    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Login_endpoint_is_rate_limited()
    {
        var c = _app.Browser();
        var codes = new List<HttpStatusCode>();
        for (int i = 0; i < 5; i++)
            codes.Add((await c.PostAsJsonAsync("/api/auth/login", new { email = "x@example.com", password = "nope-nope-nope" })).StatusCode);
        Assert.Equal(3, codes.Count(s => s == HttpStatusCode.Unauthorized));
        Assert.Equal(2, codes.Count(s => s == HttpStatusCode.TooManyRequests));
    }
}
