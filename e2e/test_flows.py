"""End-to-end flows through the real UI in a real browser."""
import uuid

from playwright.sync_api import Page, expect

from .conftest import ADMIN, STAFF


def sign_in(page: Page, email, password):
    page.goto("/")
    page.locator("#login input[name=email]").fill(email)
    page.locator("#login input[name=password]").fill(password)
    page.locator("#login button").click()
    expect(page.locator("#account")).to_contain_text("Signed in as")


def register(page: Page):
    email = f"e2e-{uuid.uuid4().hex[:8]}@example.com"
    page.goto("/")
    form = page.locator("#register")
    form.locator("input[name=fullName]").fill("Lerato Test")
    form.locator("input[name=email]").fill(email)
    form.locator("input[name=dateOfBirth]").fill("1994-04-12")
    form.locator("input[name=password]").fill("e2e-customer-pass-7")
    form.locator("button").click()
    expect(page.locator("#account")).to_contain_text("Signed in as Lerato Test")
    return email


def search(page: Page, start, end, category=""):
    page.locator("#search input[name=from]").fill(start)
    page.locator("#search input[name=to]").fill(end)
    if category:
        page.locator("#search select[name=category]").select_option(category)
    page.locator("#search button").click()
    expect(page.locator("#message")).to_contain_text("available")


def test_visitor_can_search_but_must_sign_in_to_book(page: Page, window):
    start, end = window(3)
    page.goto("/")
    search(page, start, end)
    cards = page.locator(".car")
    expect(cards.first).to_contain_text("per day")
    expect(cards.first).to_contain_text("3 days")
    expect(cards.first.get_by_role("button")).to_be_disabled()
    expect(cards.first.get_by_role("button")).to_have_text("Sign in to book")


def test_customer_registers_books_and_cancels(page: Page, window, snap):
    start, end = window(2)
    register(page)
    search(page, start, end, category="Suv")
    card = page.locator(".car").first
    car_name = card.locator("h3").inner_text()
    card.get_by_role("button", name="Book").click()
    expect(page.locator("#message")).to_contain_text(f"Booked the {car_name}")
    snap(page, "booking")
    row = page.locator("#bookings tr").filter(has_text=car_name)
    expect(row).to_contain_text("Confirmed")
    row.get_by_role("button", name="Cancel").click()
    expect(page.locator("#message")).to_contain_text("Cancelled free of charge")
    expect(row).to_contain_text("Cancelled")


def test_staff_records_pickup_and_return_on_the_desk(page: Page, browser, base_url, window, snap):
    start, end = window(2)
    register(page)
    search(page, start, end, category="Van")
    page.locator(".car").first.get_by_role("button", name="Book").click()
    expect(page.locator("#message")).to_contain_text("Booked the")

    desk = browser.new_context(base_url=base_url).new_page()
    sign_in(desk, *STAFF)
    desk.get_by_role("link", name="Desk").click()
    def row():
        return desk.locator("#desk-rows tr").filter(has_text=start).filter(has_text="Lerato Test").first

    expect(row()).to_contain_text("Confirmed")
    row().get_by_role("button", name="Pick up").click()
    expect(desk.locator("#message")).to_contain_text("pick up recorded")
    expect(row()).to_contain_text("PickedUp")
    snap(desk, "desk")
    row().get_by_role("button", name="Return").click()
    expect(row()).to_contain_text("Returned")
    expect(desk.get_by_role("link", name="Reports")).to_have_count(0)        # staff do not get reports


def test_admin_sees_utilisation_and_revenue_reports(page: Page, snap):
    sign_in(page, *ADMIN)
    page.get_by_role("link", name="Reports").click()
    expect(page.locator("#util-rows tr")).to_have_count(7)                   # one row per car
    expect(page.locator("#revenue-rows tr")).to_have_count(12)               # one row per month
    expect(page.locator("#revenue-chart .col")).to_have_count(12)
    expect(page.locator("#rev-total")).to_contain_text("R ")
    snap(page, "reports")


def test_customer_is_turned_away_from_staff_pages(page: Page):
    register(page)
    page.goto("/desk.html")
    expect(page.locator("#message")).to_contain_text("Staff only")
    page.goto("/reports.html")
    expect(page.locator("#message")).to_contain_text("Admins only")
