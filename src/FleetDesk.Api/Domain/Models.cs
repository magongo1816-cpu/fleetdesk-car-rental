namespace FleetDesk.Api.Domain;

public enum VehicleCategory { Economy, Compact, Suv, Bakkie, Van, Luxury }
public enum Transmission { Manual, Automatic }
public enum BookingStatus { Confirmed, PickedUp, Returned, Cancelled }
/// <summary>
/// Customer: own bookings. Staff: the rental desk (all bookings, pick-up and return). Admin: reports, users, audit.
/// Numbers are fixed so existing databases keep their meaning (Staff was added after Admin).
/// </summary>
public enum Role { Customer = 0, Admin = 1, Staff = 2 }

public class Vehicle
{
    public int Id { get; set; }
    public required string Make { get; set; }
    public required string Model { get; set; }
    public int Year { get; set; }
    public VehicleCategory Category { get; set; }
    public Transmission Transmission { get; set; }
    public int Seats { get; set; }
    public decimal DailyRate { get; set; }
    public required string RegistrationPlate { get; set; }
    public bool Active { get; set; } = true;
}

public class User
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string FullName { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public required string PasswordHash { get; set; }
    public Role Role { get; set; } = Role.Customer;
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}

public class Booking
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateOnly PickupDate { get; set; }
    public DateOnly ReturnDate { get; set; }
    public bool Gps { get; set; }
    public bool ChildSeat { get; set; }
    public decimal TotalPrice { get; set; }
    public decimal CancellationFee { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Confirmed;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Append-only record of security-relevant actions. The app never updates or deletes rows.</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
    public required string Action { get; set; }
    public string? Detail { get; set; }
}
