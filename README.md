# FleetDesk

![CI](https://github.com/OWNER/fleetdesk-car-rental/actions/workflows/ci.yml/badge.svg)

A car rental booking system built with **ASP.NET Core 8**, **Entity Framework Core** and **SQLite**, with a small vanilla JavaScript front end. Customers search for cars that are free on their dates, see a price quote, book and cancel. Staff move bookings through pickup and return and see fleet utilisation and an audit trail.

I built FleetDesk as a personal project to practise C# back-end development with a focus on correct business rules and security, all proven by automated tests.

> Demo only: the cars, prices and number plates are made up, and there are no payments.

![Searching and booking](docs/booking.png)

## Features

- **Availability search** by date range, car type, gearbox and seats. Cars already booked for any of those days are hidden.
- **Server-side pricing**: daily rate times days, 10% off for 7 days or more, optional GPS (R45 per day) and child seat (R60 per day). The browser never sends a price.
- **No double booking**: the availability check and the insert happen in one write transaction. A test fires five simultaneous requests for the same car and dates and expects exactly one to succeed.
- **Cancellation policy**: free until 48 hours before the 09:00 pickup, then one day's rate.
- **Booking lifecycle**: Confirmed, Picked up, Returned or Cancelled, with illegal moves (such as Returned back to Confirmed) refused.
- **Fleet utilisation report** for a date range.
- **Rules**: drivers must be 21 or older, rentals up to 30 days, bookings open up to a year ahead.

## Security

| Area | What FleetDesk does |
|---|---|
| Passwords | ASP.NET Core Identity `PasswordHasher` (salted PBKDF2), automatic rehash when the algorithm is upgraded, minimum 12 characters |
| Brute force | Account lockout for 15 minutes after 5 failures, plus a per-IP rate limit on the login endpoint |
| User enumeration | Same error message for an unknown email and a wrong password |
| Sessions | Cookie authentication with HttpOnly, SameSite=Strict and a 2 hour sliding expiry; API returns 401/403 instead of redirects |
| CSRF | State-changing API calls must carry a custom `X-FleetDesk-Request` header, which other sites cannot send without a CORS preflight |
| Access control | Admin endpoints need the Admin role; customers get 404 for other people's bookings so IDs cannot be probed |
| XSS and clickjacking | Content-Security-Policy with no inline scripts, `X-Frame-Options: DENY`, `nosniff`; the front end writes data with `textContent`, never `innerHTML` |
| Secrets | No credentials in the repo: the admin account is created from environment variables only |
| Audit | Logins, failed logins, lockouts, bookings, cancellations and status changes are recorded with time and user |
| Dependencies | CI fails the build on compiler warnings and lists any vulnerable NuGet packages |

## How to run

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run --project src/FleetDesk.Api
```

Open the URL shown in the terminal (for example http://localhost:5112). The database file `fleetdesk.db` is created and stocked with demo cars on first run. Register a customer account in the page to try booking.

To also create an admin account, set two environment variables before running (choose your own password):

```bash
# macOS/Linux
export FleetDesk__AdminEmail=admin@example.com
export FleetDesk__AdminPassword='choose-a-long-password'
# Windows PowerShell
$env:FleetDesk__AdminEmail="admin@example.com"
$env:FleetDesk__AdminPassword="choose-a-long-password"
```

Admin features are API only, for example `GET /api/admin/bookings`, `POST /api/admin/bookings/{id}/status`, `GET /api/admin/utilisation?from=2026-03-01&to=2026-03-31` and `GET /api/admin/audit`.

## API overview

| Method and path | Who | Purpose |
|---|---|---|
| `POST /api/auth/register` | anyone | Create a customer account |
| `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me` | anyone / signed in | Session |
| `GET /api/vehicles?from=&to=&category=&transmission=&minSeats=` | anyone | Available cars |
| `GET /api/vehicles/{id}/quote?from=&to=&gps=&childSeat=` | anyone | Price breakdown |
| `POST /api/bookings`, `GET /api/bookings/mine`, `GET /api/bookings/{id}`, `POST /api/bookings/{id}/cancel` | customer | Bookings |
| `/api/admin/...` | admin | Lifecycle, utilisation, audit |

## Tests

```bash
dotnet test
```

45 xUnit tests:

- **Unit tests** for pricing (weekly discount boundary, extras), date overlap rules (back-to-back bookings allowed), driver age including leap-day birthdays, date validation, the 48 hour cancellation cut-off and the booking lifecycle.
- **Integration tests** that start the real app in memory with `WebApplicationFactory`, a throwaway SQLite file and a fake clock: registration validation, duplicate emails, password hashing, cookie flags, lockout and unlock, rate limiting, CSRF header, security headers, server-side pricing, overlap and race conditions, other users' bookings, cancellation fees, role checks, the utilisation report and audit entries.

GitHub Actions builds with warnings as errors, runs the tests and checks for vulnerable packages on every push.

## Project structure

```
src/FleetDesk.Api/
  Program.cs            services, security middleware, endpoints
  Domain/               entities and enums
  Data/                 EF Core context and demo seed
  Services/             pricing, booking rules, audit
  Endpoints/            auth, vehicles, bookings, admin
  Security/             security headers and CSRF check
  wwwroot/              HTML, CSS and JavaScript front end
tests/FleetDesk.Tests/  unit and integration tests
```

## Limitations and next steps

- SQLite suits a demo; production would use SQL Server or PostgreSQL with an exclusion constraint for overlaps.
- No payment provider, email confirmation, password reset or multi-factor authentication.
- The admin side has no web pages yet, only API endpoints.

## Tech

C#, ASP.NET Core 8 minimal APIs, Entity Framework Core, SQLite, xUnit, WebApplicationFactory, vanilla JavaScript, GitHub Actions.

## Licence

MIT, see [LICENSE](LICENSE).
