using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FleetDesk.Api.Domain;
using FleetDesk.Api.Services;

namespace FleetDesk.Tests;

public class ReportsTests
{
    private static Vehicle Car(int id, bool active = true) => new()
    {
        Id = id, Make = "Make", Model = $"Car{id}", RegistrationPlate = $"FD {id}", DailyRate = 100m, Active = active,
    };

    private static Booking B(int vehicleId, string from, string to, decimal price,
        BookingStatus status = BookingStatus.Confirmed, decimal fee = 0) => new()
    {
        VehicleId = vehicleId, PickupDate = DateOnly.Parse(from), ReturnDate = DateOnly.Parse(to), TotalPrice = price,
        Status = status, CancellationFee = fee,
    };

    [Fact]
    public void Utilisation_counts_only_days_inside_the_period_and_splits_revenue_pro_rata()
    {
        var rows = Reports.Utilisation([Car(1), Car(2)],
            [B(1, "2026-02-27", "2026-03-03", 400m)],     // 4 days, only 1-2 March (2 days) are inside
            DateOnly.Parse("2026-03-01"), DateOnly.Parse("2026-03-11"));
        var car1 = rows.Single(r => r.VehicleId == 1);
        Assert.Equal(2, car1.BookedDays);
        Assert.Equal(10, car1.PeriodDays);
        Assert.Equal(20.0, car1.UtilisationPct);
        Assert.Equal(200m, car1.Revenue);
        Assert.Equal(0.0, rows.Single(r => r.VehicleId == 2).UtilisationPct);
        Assert.Equal(1, rows[0].VehicleId);                                  // busiest car first
    }

    [Fact]
    public void Utilisation_ignores_cancelled_bookings_and_inactive_cars()
    {
        var rows = Reports.Utilisation([Car(1), Car(2, active: false)],
            [B(1, "2026-03-01", "2026-03-05", 400m, BookingStatus.Cancelled), B(2, "2026-03-01", "2026-03-05", 400m)],
            DateOnly.Parse("2026-03-01"), DateOnly.Parse("2026-03-11"));
        Assert.Single(rows);
        Assert.Equal(0, rows[0].BookedDays);
    }

    [Fact]
    public void Utilisation_rejects_an_empty_period()
        => Assert.Throws<ArgumentException>(() =>
            Reports.Utilisation([], [], DateOnly.Parse("2026-03-05"), DateOnly.Parse("2026-03-05")));

    [Fact]
    public void Revenue_by_month_counts_rentals_and_cancellation_fees_by_pickup_month()
    {
        var months = Reports.RevenueByMonth([
            B(1, "2026-03-10", "2026-03-12", 760m),
            B(1, "2026-03-20", "2026-03-21", 380m, BookingStatus.Returned),
            B(2, "2026-03-25", "2026-03-27", 900m, BookingStatus.Cancelled, fee: 450m),
            B(1, "2026-04-01", "2026-04-03", 500m),
            B(1, "2025-03-01", "2025-03-03", 999m),                       // other year, ignored
        ], 2026);
        Assert.Equal(12, months.Count);
        var march = months.Single(m => m.Month == "2026-03");
        Assert.Equal(2, march.Bookings);
        Assert.Equal(1140m, march.RentalRevenue);
        Assert.Equal(450m, march.CancellationFees);
        Assert.Equal(1590m, march.Total);
        Assert.Equal(500m, months.Single(m => m.Month == "2026-04").Total);
        Assert.Equal(0m, months.Single(m => m.Month == "2026-01").Total);
    }
}

public class ReportsApiTests : IDisposable
{
    private readonly TestApp _app = new();
    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Revenue_endpoint_returns_twelve_months_from_real_bookings()
    {
        var c = await _app.Customer();
        await c.PostAsJsonAsync("/api/bookings",
            new { vehicleId = 1, pickupDate = "2026-03-10", returnDate = "2026-03-12", gps = false, childSeat = false });
        var admin = await _app.Admin();
        var months = await admin.GetFromJsonAsync<JsonElement>("/api/admin/reports/revenue?year=2026");
        Assert.Equal(12, months.GetArrayLength());
        var march = months.EnumerateArray().Single(m => m.GetProperty("month").GetString() == "2026-03");
        Assert.Equal(760m, march.GetProperty("total").GetDecimal());      // Suzuki Swift, 2 days x R380
    }

    [Theory]
    [InlineData("/api/admin/reports/utilisation?from=2026-03-10&to=2026-03-10")]
    [InlineData("/api/admin/reports/utilisation?from=2026-01-01&to=2027-06-01")]
    [InlineData("/api/admin/reports/revenue?year=1800")]
    public async Task Bad_report_parameters_are_rejected(string url)
    {
        var admin = await _app.Admin();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Reports_and_desk_pages_are_served()
    {
        var b = _app.Browser();
        Assert.Contains("Revenue per month", await b.GetStringAsync("/reports.html"));
        Assert.Contains("All bookings", await b.GetStringAsync("/desk.html"));
    }
}
