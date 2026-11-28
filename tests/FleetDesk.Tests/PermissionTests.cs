using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FleetDesk.Tests;

/// <summary>Who may call what: Customer &lt; Staff &lt; Admin, checked endpoint by endpoint.</summary>
public class PermissionTests : IDisposable
{
    private readonly TestApp _app = new();
    public void Dispose() => _app.Dispose();

    private async Task<HttpClient> As(string role) => role switch
    {
        "anonymous" => _app.Browser(),
        "customer" => await _app.Customer(),
        "staff" => await _app.Staff(),
        "admin" => await _app.Admin(),
        _ => throw new ArgumentException(role),
    };

    [Theory]
    [InlineData("anonymous", "/api/desk/bookings", HttpStatusCode.Unauthorized)]
    [InlineData("customer", "/api/desk/bookings", HttpStatusCode.Forbidden)]
    [InlineData("staff", "/api/desk/bookings", HttpStatusCode.OK)]
    [InlineData("admin", "/api/desk/bookings", HttpStatusCode.OK)]
    [InlineData("customer", "/api/admin/users", HttpStatusCode.Forbidden)]
    [InlineData("staff", "/api/admin/users", HttpStatusCode.Forbidden)]
    [InlineData("admin", "/api/admin/users", HttpStatusCode.OK)]
    [InlineData("staff", "/api/admin/audit", HttpStatusCode.Forbidden)]
    [InlineData("admin", "/api/admin/audit", HttpStatusCode.OK)]
    [InlineData("staff", "/api/admin/reports/utilisation?from=2026-03-01&to=2026-03-31", HttpStatusCode.Forbidden)]
    [InlineData("staff", "/api/admin/reports/revenue?year=2026", HttpStatusCode.Forbidden)]
    [InlineData("admin", "/api/admin/reports/revenue?year=2026", HttpStatusCode.OK)]
    [InlineData("customer", "/api/bookings/mine", HttpStatusCode.OK)]
    public async Task Role_matrix_for_reads(string role, string url, HttpStatusCode expected)
    {
        var c = await As(role);
        Assert.Equal(expected, (await c.GetAsync(url)).StatusCode);
    }

    private async Task<int> CustomerBooking(string email = "thabo@example.com", int vehicleId = 3)
    {
        var c = await _app.Customer(email);
        var r = await c.PostAsJsonAsync("/api/bookings",
            new { vehicleId, pickupDate = "2026-03-10", returnDate = "2026-03-12", gps = false, childSeat = false });
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Staff_see_all_bookings_with_customer_and_plate()
    {
        await CustomerBooking("one@example.com");
        await CustomerBooking("two@example.com", vehicleId: 5);
        var rows = await (await _app.Staff()).GetFromJsonAsync<JsonElement>("/api/desk/bookings");
        var first = rows.EnumerateArray().First();
        Assert.Equal("FD 103 GP", first.GetProperty("plate").GetString());
        Assert.Equal("Test Customer", first.GetProperty("customer").GetString());
    }

    [Fact]
    public async Task Staff_record_pickup_and_return_but_customers_cannot()
    {
        int id = await CustomerBooking();
        var customer = await _app.Customer();
        var denied = await customer.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "PickedUp" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var staff = await _app.Staff();
        Assert.Equal(HttpStatusCode.OK,
            (await staff.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "PickedUp" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await staff.PostAsJsonAsync($"/api/desk/bookings/{id}/status", new { status = "Returned" })).StatusCode);
    }

    [Fact]
    public async Task Staff_can_open_and_cancel_any_booking_customers_only_their_own()
    {
        int id = await CustomerBooking("owner@example.com");
        var stranger = await _app.Customer("stranger@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/bookings/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/bookings/{id}/cancel", null)).StatusCode);
        var staff = await _app.Staff();
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/bookings/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/bookings/{id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Admin_promotes_a_customer_to_staff_and_it_is_audited()
    {
        var customer = await _app.Customer("promote@example.com");
        int uid = _app.Db(db => db.Users.Single(u => u.Email == "promote@example.com").Id);
        var admin = await _app.Admin();
        var r = await admin.PostAsJsonAsync($"/api/admin/users/{uid}/role", new { role = "Staff" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        // the old cookie still says Customer, so it is rejected; signing in again picks up the new role
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/desk/bookings")).StatusCode);
        var again = await _app.SignIn("promote@example.com", "a-good-long-password-7");
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/desk/bookings")).StatusCode);
        var log = await admin.GetFromJsonAsync<JsonElement>("/api/admin/audit");
        Assert.Contains(log.EnumerateArray(), a => a.GetProperty("action").GetString() == "role_changed");
    }

    [Fact]
    public async Task Demoted_staff_lose_access_immediately()
    {
        var staff = await _app.Staff();
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/desk/bookings")).StatusCode);
        int uid = _app.Db(db => db.Users.Single(u => u.Email == TestApp.StaffEmail).Id);
        var admin = await _app.Admin();
        await admin.PostAsJsonAsync($"/api/admin/users/{uid}/role", new { role = "Customer" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.GetAsync("/api/desk/bookings")).StatusCode);
    }

    [Fact]
    public async Task Nobody_can_be_made_admin_and_admins_cannot_be_changed()
    {
        var admin = await _app.Admin();
        int staffId = _app.Db(db => db.Users.Single(u => u.Email == TestApp.StaffEmail).Id);
        int adminId = _app.Db(db => db.Users.Single(u => u.Email == TestApp.AdminEmail).Id);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync($"/api/admin/users/{staffId}/role", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync($"/api/admin/users/{adminId}/role", new { role = "Customer" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostAsJsonAsync("/api/admin/users/9999/role", new { role = "Staff" })).StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_change_roles()
    {
        var staff = await _app.Staff();
        var r = await staff.PostAsJsonAsync("/api/admin/users/1/role", new { role = "Staff" });
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }
}
