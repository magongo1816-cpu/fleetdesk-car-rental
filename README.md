# FleetDesk

**Live demo:** https://fleetdesk-car-rental.onrender.com (placeholder link until it is deployed on Render's free plan; the first request after idle can take up to a minute while the free service wakes up).

![CI](https://github.com/magongo1816-cpu/fleetdesk-car-rental/actions/workflows/ci.yml/badge.svg)
![.NET](https://img.shields.io/badge/.NET-8-512BD4)
![Tests](https://img.shields.io/badge/tests-77%20xUnit%20%2B%205%20Playwright-brightgreen)

## The problem it solves

A small car rental business taking bookings by phone or WhatsApp runs into the same problems again and again: two customers promised the same car, prices worked out by hand, no record of who picked up or returned which car, and no clear view of which cars earn their keep. FleetDesk is a booking system that handles all of that. Customers search for free cars and book online at a price the server calculates. Desk staff record pick-ups and returns. The owner sees utilisation per car and revenue per month.

I built it as a personal project to practise C# back-end development, with correct business rules and security proven by automated tests at three levels: unit, API integration and real-browser end-to-end.

> Demo only: the cars, prices and number plates are made up, and there are no payments.

![Searching and booking](docs/booking.png)

## What I learned

- Business rules belong on the server: the browser never sends a price, and the availability check and insert share one transaction so two people cannot book the same car at once.
- Role-based access needs more than "is logged in". Adding a Staff role between Customer and Admin made me write a permission matrix test, and showed that role claims in a cookie go stale unless the server re-checks them on each request.
- Report logic is easiest to trust when it is a pure function: utilisation and revenue are calculated without the database, so every edge case (bookings that cross the period boundary, cancellation fees) has a unit test.
- End-to-end tests with Playwright catch what API tests cannot, such as a button that never appears for the right role.
- A strict Content-Security-Policy and third-party tools like Swagger UI pull in different directions; the fix was a relaxed policy only on `/swagger`.
- A multi-stage Dockerfile keeps the SDK out of the final image and lets the app run as a non-root user.

## Features

- **Availability search** by date range, car type, gearbox and seats. Cars already booked for any of those days are hidden.
- **Server-side pricing**: daily rate times days, 10% off for 7 days or more, optional GPS (R45 per day) and child seat (R60 per day).
- **No double booking**: a test fires five simultaneous requests for the same car and dates and expects exactly one to succeed.
- **Cancellation policy**: free until 48 hours before the 09:00 pickup, then one day's rate.
- **Three roles**
  - Customer: search, book, cancel own bookings
  - Staff: the rental desk page with every booking; record pick-up and return; open or cancel any booking
  - Admin: everything staff can do, plus reports, the audit log and moving accounts between Customer and Staff
- **Admin reports page**: utilisation per car for any period (booked days, percentage, pro-rata revenue) and revenue per month for a year (rentals plus cancellation fees) with a bar chart.
- **Swagger UI** at `/swagger` with the OpenAPI document at `/swagger/v1/swagger.json`.
- **Booking lifecycle**: Confirmed, Picked up, Returned or Cancelled, with illegal moves refused.
- **Rules**: drivers must be 21 or older, rentals up to 30 days, bookings open up to a year ahead.

| Rental desk (staff) | Reports (admin) | Swagger UI |
|---|---|---|
| ![Desk](docs/desk.png) | ![Reports](docs/reports.png) | ![Swagger](docs/swagger.png) |

## Security

| Area | What FleetDesk does |
|---|---|
| Passwords | ASP.NET Core Identity `PasswordHasher` (salted PBKDF2), automatic rehash when the algorithm is upgraded, minimum 12 characters |
| Brute force | Account lockout for 15 minutes after 5 failures, plus a per-IP rate limit on the login endpoint |
| User enumeration | Same error message for an unknown email and a wrong password |
| Sessions | Cookie authentication with HttpOnly, SameSite=Strict and a 2 hour sliding expiry; the role is re-checked against the database on every request, so a demotion takes effect at once |
| CSRF | State-changing API calls must carry a custom `X-FleetDesk-Request` header, which other sites cannot send without a CORS preflight |
| Access control | Policies `StaffOrAdmin` and `AdminOnly`; customers get 404 for other people's bookings so IDs cannot be probed; nobody can be made Admin through the API |
| XSS and clickjacking | Content-Security-Policy with no inline scripts (relaxed for styles only on `/swagger`), `X-Frame-Options: DENY`, `nosniff`; the front end writes data with `textContent`, never `innerHTML` |
| Secrets | No credentials in the repo: admin and staff accounts are created from environment variables only |
| Proxies | Forwarded headers are trusted only when `FleetDesk__TrustProxy=true` |
| Audit | Logins, failed logins, lockouts, bookings, cancellations, status and role changes are recorded with time and user |
| Dependencies | CI fails the build on compiler warnings and lists any vulnerable NuGet packages |

## How to run

### With the .NET 8 SDK

```bash
# optional: admin and desk staff accounts (choose your own passwords)
export FleetDesk__AdminEmail=admin@example.com
export FleetDesk__AdminPassword='choose-a-long-password'
export FleetDesk__StaffEmail=desk@example.com
export FleetDesk__StaffPassword='another-long-password'

dotnet run --project src/FleetDesk.Api
```

On Windows PowerShell use `$env:FleetDesk__AdminEmail="admin@example.com"` and so on. Open the URL shown in the terminal. The database file `fleetdesk.db` is created and stocked with demo cars on first run. Register a customer account in the page to try booking; sign in as staff or admin to see the **Desk** and **Reports** links. The API is documented at `/swagger`.

### With Docker

```bash
cp .env.example .env      # fill in the passwords
docker compose up --build
```

Open http://localhost:8080. See [docs/DEPLOY.md](docs/DEPLOY.md) for a cloud VM, Render and Azure App Service.

## API overview

| Method and path | Who | Purpose |
|---|---|---|
| `POST /api/auth/register` | anyone | Create a customer account |
| `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me` | anyone / signed in | Session |
| `GET /api/vehicles?from=&to=&category=&transmission=&minSeats=` | anyone | Available cars |
| `GET /api/vehicles/{id}/quote?from=&to=&gps=&childSeat=` | anyone | Price breakdown |
| `POST /api/bookings`, `GET /api/bookings/mine`, `GET /api/bookings/{id}`, `POST /api/bookings/{id}/cancel` | customer (staff for any booking) | Bookings |
| `GET /api/desk/bookings`, `POST /api/desk/bookings/{id}/status` | staff, admin | Rental desk |
| `GET /api/admin/reports/utilisation?from=&to=`, `GET /api/admin/reports/revenue?year=` | admin | Reports |
| `GET /api/admin/users`, `POST /api/admin/users/{id}/role`, `GET /api/admin/audit` | admin | Accounts and audit |

The full contract with request and response schemas is in Swagger UI.

## Tests

```bash
dotnet test                       # 77 xUnit tests

pip install -r e2e/requirements.txt
python -m playwright install chromium
pytest e2e                        # 5 Playwright tests; starts the app on a throwaway database
```

- **Unit tests** for pricing, date overlap rules, driver age including leap-day birthdays, date validation, the 48 hour cancellation cut-off, the booking lifecycle, and the report calculations (period boundaries, pro-rata revenue, cancellation fees).
- **Integration tests** that start the real app in memory with `WebApplicationFactory`, a throwaway SQLite file and a fake clock: registration, hashing, cookie flags, lockout, rate limiting, CSRF, security headers, pricing, overlap and race conditions, a role-by-endpoint permission matrix, promotion and demotion, reports, Swagger coverage of every route, proxy handling and audit entries.
- **End-to-end tests** (Python Playwright, real Chromium): a visitor searches but cannot book, a customer registers, books and cancels, staff record a pick-up and return on the desk page, an admin opens the reports, and a customer is turned away from staff pages.

GitHub Actions builds with warnings as errors, runs the xUnit tests, checks for vulnerable packages, runs the Playwright tests, and builds the Docker image and checks its health endpoint on every push.

## Project structure

```
src/FleetDesk.Api/
  Program.cs            services, security middleware, Swagger, endpoints
  Domain/               entities and enums (Customer, Staff, Admin roles)
  Data/                 EF Core context and demo seed
  Services/             pricing, booking rules, reports, audit
  Endpoints/            auth, vehicles, bookings, desk, admin
  Security/             security headers and CSRF check
  wwwroot/              booking page, desk page, reports page (vanilla JS)
tests/FleetDesk.Tests/  unit, integration, permission and report tests
e2e/                    Playwright end-to-end tests
Dockerfile  docker-compose.yml  render.yaml  docs/DEPLOY.md
```

## Limitations and next steps

- SQLite suits a demo; production would use SQL Server or PostgreSQL with an exclusion constraint for overlaps.
- No payment provider, email confirmation, password reset or multi-factor authentication.
- Revenue is counted by pickup month, not split across months for long rentals.

## Demo logins and data

The cars, prices and number plates are made up and there are no payments.

- **Customers:** register any email and a password of 12 or more characters on the site. Use a throwaway address; it is demo data.
- **Staff and admin:** these accounts are created only from environment variables (`FleetDesk__StaffEmail`, `FleetDesk__StaffPassword`, `FleetDesk__AdminEmail`, `FleetDesk__AdminPassword`). The Render Blueprint asks for them in the dashboard (`sync: false`), so **no password is in this repo**. I choose them there and share them privately with reviewers.
- **The demo database resets itself.** On Render's free plan the SQLite file lives inside the container with no disk. Every deploy or restart starts empty, the demo cars are seeded again on first run and the staff and admin accounts are re-created from the variables. Bookings made by visitors do not survive a restart, and no paid database is needed (free Postgres on Render expires after 30 days).

## How I would scale this

Right now it is a single instance with SQLite. To run several instances I would move to PostgreSQL with an exclusion constraint on car and date range, which makes double booking impossible at the database level even under heavy load, store the ASP.NET Data Protection keys in a shared place so cookies work on every instance, and replace the in-memory login rate limiter with a shared one (for example Redis). Availability searches could be cached for a few seconds, the reports could read from a nightly summary table instead of scanning bookings, and confirmation emails would go through a queue. The app is stateless apart from the database, so scaling out on Azure App Service or containers is mostly configuration.

## Tech

C#, ASP.NET Core 8 minimal APIs, Entity Framework Core, SQLite, Swashbuckle (OpenAPI and Swagger UI), xUnit, WebApplicationFactory, Playwright, Docker, vanilla JavaScript, GitHub Actions.

## Licence

MIT, see [LICENSE](LICENSE).

## About

Built by Nkosingimele Magongo, a software engineering graduate based in South Africa, as part of my portfolio.

- GitHub: https://github.com/magongo1816-cpu
- LinkedIn: https://www.linkedin.com/in/nkosingimele-magongo-947272266/
- More about the project history: [CHANGELOG.md](CHANGELOG.md) and what I would build next: [docs/ROADMAP.md](docs/ROADMAP.md)
