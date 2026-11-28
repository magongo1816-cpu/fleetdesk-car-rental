using FleetDesk.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace FleetDesk.Api.Data;

public static class Seed
{
    public static void Run(FleetDbContext db, IConfiguration config, IPasswordHasher<User> hasher, ILogger logger)
    {
        if (!db.Vehicles.Any())
        {
            db.Vehicles.AddRange(
                Car("Suzuki", "Swift", 2023, VehicleCategory.Economy, Transmission.Manual, 5, 380m, "FD 101 GP"),
                Car("Toyota", "Starlet", 2024, VehicleCategory.Economy, Transmission.Automatic, 5, 420m, "FD 102 GP"),
                Car("Volkswagen", "Polo", 2023, VehicleCategory.Compact, Transmission.Manual, 5, 480m, "FD 103 GP"),
                Car("Toyota", "Corolla Cross", 2024, VehicleCategory.Suv, Transmission.Automatic, 5, 780m, "FD 104 GP"),
                Car("Ford", "Ranger", 2023, VehicleCategory.Bakkie, Transmission.Manual, 5, 950m, "FD 105 GP"),
                Car("Hyundai", "Staria", 2024, VehicleCategory.Van, Transmission.Automatic, 9, 1350m, "FD 106 GP"),
                Car("BMW", "3 Series", 2024, VehicleCategory.Luxury, Transmission.Automatic, 5, 1650m, "FD 107 GP"));
            db.SaveChanges();
        }

        // The admin account comes from configuration (environment variables or user secrets),
        // never from source code. Without it the app runs with customer accounts only.
        string? email = config["FleetDesk:AdminEmail"];
        string? password = config["FleetDesk:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("No admin configured (set FleetDesk__AdminEmail and FleetDesk__AdminPassword).");
            return;
        }
        email = email.Trim().ToLowerInvariant();
        if (!db.Users.Any(u => u.Email == email))
        {
            var admin = new User { Email = email, FullName = "Fleet Administrator", DateOfBirth = new DateOnly(1990, 1, 1),
                                   PasswordHash = "", Role = Role.Admin };
            admin.PasswordHash = hasher.HashPassword(admin, password);
            db.Users.Add(admin);
            db.SaveChanges();
        }
    }

    private static Vehicle Car(string make, string model, int year, VehicleCategory c, Transmission t, int seats,
        decimal rate, string plate)
        => new() { Make = make, Model = model, Year = year, Category = c, Transmission = t, Seats = seats,
                   DailyRate = rate, RegistrationPlate = plate };
}
