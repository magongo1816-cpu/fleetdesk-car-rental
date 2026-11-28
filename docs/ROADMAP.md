# Roadmap

Follow-up work, written so each item can be pasted into a GitHub issue (title, suggested label, description and acceptance criteria). Nothing here is promised; it is what I would do next and in roughly this order.

## 1. Move to PostgreSQL with an exclusion constraint for overlaps

**Suggested label:** `enhancement`

Use a database-level guarantee against double booking and prepare for several instances.

**Done when:** Integration tests run against Postgres in CI; the race test still passes.

## 2. Email confirmations and password reset

**Suggested label:** `enhancement`

Send booking confirmations and a reset link through a provider behind an interface.

**Done when:** Token expiry and single use tested; no emails sent in tests.

## 3. Split revenue across months for long rentals

**Suggested label:** `enhancement`

Revenue is counted in the pickup month today. Allocate by day instead.

**Done when:** Unit tests for rentals that cross a month and year boundary; reports page updated.

## 4. Two-factor authentication for staff and admin

**Suggested label:** `security`

Add TOTP for desk and admin accounts.

**Done when:** Enrolment, recovery and lockout covered by tests.

## 5. Accessibility pass on the booking and desk pages

**Suggested label:** `quality`

Run an automated accessibility check in the Playwright suite and fix findings.

**Done when:** No serious violations reported by the checker in CI.
