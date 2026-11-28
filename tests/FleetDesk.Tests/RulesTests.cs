using FleetDesk.Api.Domain;
using FleetDesk.Api.Endpoints;
using FleetDesk.Api.Services;

namespace FleetDesk.Tests;

public class PricingTests
{
    private static readonly DateOnly Mon = new(2026, 3, 9);

    [Fact]
    public void Three_days_no_extras()
    {
        var q = Pricing.Quote(400m, Mon, Mon.AddDays(3), gps: false, childSeat: false);
        Assert.Equal(3, q.Days);
        Assert.Equal(1200m, q.Total);
        Assert.Equal(0m, q.Discount);
    }

    [Theory]
    [InlineData(6, 0)]
    [InlineData(7, 280)]     // 10% of 7 x 400
    [InlineData(10, 400)]
    public void Weekly_discount_starts_at_seven_days(int days, decimal discount)
        => Assert.Equal(discount, Pricing.Quote(400m, Mon, Mon.AddDays(days), false, false).Discount);

    [Fact]
    public void Extras_are_charged_per_day_and_not_discounted()
    {
        var q = Pricing.Quote(400m, Mon, Mon.AddDays(7), gps: true, childSeat: true);
        Assert.Equal(7 * (45m + 60m), q.Extras);
        Assert.Equal(2800m - 280m + 735m, q.Total);
    }

    [Fact]
    public void Zero_day_rental_is_rejected()
        => Assert.Throws<ArgumentException>(() => Pricing.Quote(400m, Mon, Mon, false, false));
}

public class BookingRuleTests
{
    private static DateOnly D(int day) => new(2026, 3, day);

    [Theory]
    [InlineData(10, 13, 12, 15, true)]    // partial overlap
    [InlineData(10, 20, 12, 14, true)]    // contained
    [InlineData(10, 13, 13, 15, false)]   // return day = next pickup day is allowed
    [InlineData(10, 13, 14, 15, false)]
    public void Overlap_detection(int a1, int a2, int b1, int b2, bool expected)
    {
        Assert.Equal(expected, BookingRules.Overlaps(D(a1), D(a2), D(b1), D(b2)));
        Assert.Equal(expected, BookingRules.Overlaps(D(b1), D(b2), D(a1), D(a2)));   // symmetric
    }

    [Theory]
    [InlineData("2005-03-02", 21)]
    [InlineData("2005-03-03", 20)]   // birthday tomorrow
    [InlineData("2000-02-29", 26)]
    public void Age_on_a_given_day(string dob, int age)
        => Assert.Equal(age, BookingRules.Age(DateOnly.Parse(dob), D(2)));

    [Fact]
    public void Date_validation_messages()
    {
        var today = D(2);
        Assert.Empty(BookingRules.ValidateDates(D(3), D(5), today));
        Assert.Contains(BookingRules.ValidateDates(D(2), D(5), today), e => e.Contains("tomorrow"));
        Assert.Contains(BookingRules.ValidateDates(D(5), D(5), today), e => e.Contains("after pickup"));
        Assert.Contains(BookingRules.ValidateDates(D(3), D(3).AddDays(31), today), e => e.Contains("30 days"));
    }

    [Fact]
    public void Cancellation_is_free_until_48_hours_before_pickup()
    {
        var booking = new Booking { PickupDate = D(10), ReturnDate = D(12) };
        var sast = TimeSpan.FromHours(2);
        Assert.Equal(0m, BookingRules.CancellationFee(booking, 500m, new DateTimeOffset(2026, 3, 8, 9, 0, 0, sast)));
        Assert.Equal(500m, BookingRules.CancellationFee(booking, 500m, new DateTimeOffset(2026, 3, 8, 9, 1, 0, sast)));
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed, BookingStatus.PickedUp, true)]
    [InlineData(BookingStatus.PickedUp, BookingStatus.Returned, true)]
    [InlineData(BookingStatus.Returned, BookingStatus.Confirmed, false)]
    [InlineData(BookingStatus.Cancelled, BookingStatus.PickedUp, false)]
    [InlineData(BookingStatus.Confirmed, BookingStatus.Returned, false)]
    public void Booking_lifecycle(BookingStatus from, BookingStatus to, bool allowed)
        => Assert.Equal(allowed, AdminEndpoints.CanMove(from, to));
}
