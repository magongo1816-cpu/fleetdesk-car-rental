namespace FleetDesk.Api.Services;

/// <summary>Pure pricing rules, kept free of the database so they are easy to test.</summary>
public static class Pricing
{
    public const decimal GpsPerDay = 45m;
    public const decimal ChildSeatPerDay = 60m;
    public const int WeeklyDiscountFromDays = 7;
    public const decimal WeeklyDiscount = 0.10m;
    public const int MaxRentalDays = 30;

    public static int RentalDays(DateOnly pickup, DateOnly ret) => ret.DayNumber - pickup.DayNumber;

    public static Quote Quote(decimal dailyRate, DateOnly pickup, DateOnly ret, bool gps, bool childSeat)
    {
        int days = RentalDays(pickup, ret);
        if (days < 1) throw new ArgumentException("Return date must be after pickup date.");
        decimal baseCost = dailyRate * days;
        decimal discount = days >= WeeklyDiscountFromDays ? Math.Round(baseCost * WeeklyDiscount, 2) : 0m;
        decimal extras = days * ((gps ? GpsPerDay : 0m) + (childSeat ? ChildSeatPerDay : 0m));
        return new Quote(days, baseCost, discount, extras, baseCost - discount + extras);
    }
}

public record Quote(int Days, decimal BaseCost, decimal Discount, decimal Extras, decimal Total);
