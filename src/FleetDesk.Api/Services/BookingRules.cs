using FleetDesk.Api.Domain;

namespace FleetDesk.Api.Services;

public static class BookingRules
{
    public const int MinimumDriverAge = 21;
    public const int FreeCancellationHours = 48;
    public static readonly TimeOnly PickupTime = new(9, 0);
    public const int MaxDaysAhead = 365;

    public static List<string> ValidateDates(DateOnly pickup, DateOnly ret, DateOnly today)
    {
        var errors = new List<string>();
        if (pickup <= today) errors.Add("Pickup must be from tomorrow onwards.");
        if (ret <= pickup) errors.Add("Return date must be after pickup date.");
        if (Pricing.RentalDays(pickup, ret) > Pricing.MaxRentalDays)
            errors.Add($"Rentals are limited to {Pricing.MaxRentalDays} days.");
        if (pickup.DayNumber - today.DayNumber > MaxDaysAhead) errors.Add("Bookings open one year ahead.");
        return errors;
    }

    /// <summary>Two date ranges overlap when each starts before the other ends. Return day is free for the next renter.</summary>
    public static bool Overlaps(DateOnly aStart, DateOnly aEnd, DateOnly bStart, DateOnly bEnd)
        => aStart < bEnd && bStart < aEnd;

    public static int Age(DateOnly dob, DateOnly today)
    {
        int age = today.Year - dob.Year;
        if (dob > today.AddYears(-age)) age--;
        return age;
    }

    /// <summary>Free until 48 hours before pickup, then one day's base rate.</summary>
    public static decimal CancellationFee(Booking booking, decimal dailyRate, DateTimeOffset now)
    {
        var pickup = new DateTimeOffset(booking.PickupDate.ToDateTime(PickupTime), now.Offset);
        return pickup - now >= TimeSpan.FromHours(FreeCancellationHours) ? 0m : dailyRate;
    }
}
