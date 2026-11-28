using FleetDesk.Api.Domain;

namespace FleetDesk.Api.Services;

public record UtilisationRow(int VehicleId, string Vehicle, string RegistrationPlate, int BookedDays, int PeriodDays,
    double UtilisationPct, decimal Revenue);

public record MonthRevenue(string Month, int Bookings, decimal RentalRevenue, decimal CancellationFees, decimal Total);

/// <summary>Pure report calculations (no database), so every number can be unit tested.</summary>
public static class Reports
{
    /// <summary>
    /// Share of the days in [from, to) that each active car was out on a non-cancelled booking.
    /// Bookings that start before or end after the period only count the days inside it, and the revenue
    /// is split the same way (pro rata per day).
    /// </summary>
    public static List<UtilisationRow> Utilisation(IEnumerable<Vehicle> cars, IEnumerable<Booking> bookings,
        DateOnly from, DateOnly to)
    {
        if (to <= from) throw new ArgumentException("to must be after from");
        int span = to.DayNumber - from.DayNumber;
        var live = bookings.Where(b => b.Status != BookingStatus.Cancelled && b.PickupDate < to && from < b.ReturnDate)
                           .ToList();
        return cars.Where(v => v.Active).Select(v =>
        {
            int days = 0;
            decimal revenue = 0;
            foreach (var b in live.Where(b => b.VehicleId == v.Id))
            {
                int inside = Math.Min(b.ReturnDate.DayNumber, to.DayNumber) - Math.Max(b.PickupDate.DayNumber, from.DayNumber);
                int total = b.ReturnDate.DayNumber - b.PickupDate.DayNumber;
                days += inside;
                revenue += total == 0 ? 0 : Math.Round(b.TotalPrice * inside / total, 2);
            }
            return new UtilisationRow(v.Id, $"{v.Make} {v.Model}", v.RegistrationPlate, days, span,
                Math.Round(100.0 * days / span, 1), revenue);
        }).OrderByDescending(r => r.UtilisationPct).ThenBy(r => r.Vehicle).ToList();
    }

    /// <summary>
    /// Revenue for each month of a year, by pickup month. Completed and upcoming rentals count at their full
    /// price; cancelled bookings only count their cancellation fee.
    /// </summary>
    public static List<MonthRevenue> RevenueByMonth(IEnumerable<Booking> bookings, int year)
    {
        var inYear = bookings.Where(b => b.PickupDate.Year == year).ToList();
        return Enumerable.Range(1, 12).Select(m =>
        {
            var month = inYear.Where(b => b.PickupDate.Month == m).ToList();
            var kept = month.Where(b => b.Status != BookingStatus.Cancelled).ToList();
            decimal rental = kept.Sum(b => b.TotalPrice);
            decimal fees = month.Where(b => b.Status == BookingStatus.Cancelled).Sum(b => b.CancellationFee);
            return new MonthRevenue($"{year}-{m:00}", kept.Count, rental, fees, rental + fees);
        }).ToList();
    }
}
