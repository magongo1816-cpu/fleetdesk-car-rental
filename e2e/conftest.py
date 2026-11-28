"""Starts the real FleetDesk app (Kestrel + SQLite) once per test session and gives each test a fresh browser page.

Run from the repo root:  pytest e2e
Set E2E_BASE_URL to test an app that is already running, or CHROME_PATH to use an installed Chrome
instead of Playwright's own Chromium.
"""
import os
import subprocess
import tempfile
import time
import urllib.request
from datetime import date, timedelta
from pathlib import Path

import pytest
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[1]
PORT = int(os.environ.get("E2E_PORT", "5199"))
# Test-only accounts for a throwaway database that is deleted after the run.
ADMIN = ("admin@fleetdesk.test", "e2e-only-admin-pass-1")
STAFF = ("desk@fleetdesk.test", "e2e-only-staff-pass-1")


def _wait(url, seconds=90):
    end = time.time() + seconds
    while time.time() < end:
        try:
            with urllib.request.urlopen(url, timeout=2) as r:  # noqa: S310 - local test server
                if r.status == 200:
                    return
        except OSError:
            time.sleep(0.5)
    raise RuntimeError(f"app did not start: {url}")


@pytest.fixture(scope="session")
def base_url():
    if os.environ.get("E2E_BASE_URL"):
        yield os.environ["E2E_BASE_URL"].rstrip("/")
        return
    tmp = tempfile.mkdtemp(prefix="fleetdesk-e2e-")
    env = {
        **os.environ,
        "ConnectionStrings__Fleet": f"Data Source={tmp}/e2e.db",
        "FleetDesk__AdminEmail": ADMIN[0], "FleetDesk__AdminPassword": ADMIN[1],
        "FleetDesk__StaffEmail": STAFF[0], "FleetDesk__StaffPassword": STAFF[1],
        "FleetDesk__LoginRequestsPerMinute": "1000",
        "ASPNETCORE_ENVIRONMENT": "Production",
    }
    cmd = ["dotnet", "run", "--project", str(ROOT / "src" / "FleetDesk.Api"), "--urls", f"http://127.0.0.1:{PORT}"]
    log = open(Path(tmp) / "server.log", "w")  # noqa: SIM115
    proc = subprocess.Popen(cmd, env=env, stdout=log, stderr=subprocess.STDOUT)  # noqa: S603
    url = f"http://127.0.0.1:{PORT}"
    try:
        _wait(url + "/api/health")
        yield url
    finally:
        proc.terminate()
        proc.wait(timeout=30)
        log.close()


@pytest.fixture(scope="session")
def browser():
    with sync_playwright() as p:
        kwargs = {"args": ["--no-sandbox"]}
        if os.environ.get("CHROME_PATH"):
            kwargs["executable_path"] = os.environ["CHROME_PATH"]
        b = p.chromium.launch(**kwargs)
        yield b
        b.close()


@pytest.fixture
def page(browser, base_url):
    ctx = browser.new_context(base_url=base_url, viewport={"width": 1280, "height": 900})
    pg = ctx.new_page()
    pg.set_default_timeout(15000)
    yield pg
    ctx.close()


_windows = iter(range(1000))


@pytest.fixture
def window():
    """A fresh pickup/return window for each call, far enough ahead to avoid cancellation fees and clashes."""
    def make(days=2):
        start = date.today() + timedelta(days=30 + 10 * next(_windows))
        return start.isoformat(), (start + timedelta(days=days)).isoformat()
    return make


@pytest.fixture
def snap():
    """Save a screenshot when SCREENSHOT_DIR is set (used to refresh the README images)."""
    folder = os.environ.get("SCREENSHOT_DIR")

    def take(page, name):
        if folder:
            page.screenshot(path=str(Path(folder) / f"{name}.png"))
    return take
