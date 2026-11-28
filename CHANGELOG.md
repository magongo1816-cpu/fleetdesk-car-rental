# Changelog

All notable changes to this project are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-11-28

First public release.

### Added

- Availability search and server-side pricing with a 10% weekly discount and optional extras
- No double booking, proven by a five-simultaneous-requests test
- Cancellation policy with a 48 hour cut-off and a fee afterwards
- Customer, Staff and Admin roles with a permission matrix test and role re-check on every request
- Rental desk page for staff and an admin reports page: utilisation per car and revenue per month
- Swagger UI at `/swagger`, Dockerfile, docker-compose, Render Blueprint and deploy notes
- 77 xUnit tests and 5 Playwright end-to-end tests; CI runs both plus a Docker smoke test

[1.0.0]: https://github.com/magongo1816-cpu/fleetdesk-car-rental/releases/tag/v1.0.0
