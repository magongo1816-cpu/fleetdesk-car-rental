"use strict";
// Small vanilla JS client. Every write request sends the CSRF header the API requires.
const H = { "Content-Type": "application/json", "X-FleetDesk-Request": "1" };
const $ = (sel) => document.querySelector(sel);
const rand = (n) => `R ${Number(n).toLocaleString("en-ZA", { minimumFractionDigits: 2 })}`;
let me = null;

async function api(path, options = {}) {
  const res = await fetch(path, { credentials: "same-origin", ...options });
  const body = res.status === 204 ? null : await res.json().catch(() => null);
  if (!res.ok) {
    const msg = body?.error || (body?.errors && Object.values(body.errors).flat().join(" ")) || res.statusText;
    throw new Error(msg);
  }
  return body;
}

function say(text, bad = false) {
  const m = $("#message");
  m.textContent = text;
  m.className = bad ? "bad" : "good";
}

function el(tag, text, cls) {
  const e = document.createElement(tag);
  if (text !== undefined) e.textContent = text;   // textContent, never innerHTML, so data cannot inject HTML
  if (cls) e.className = cls;
  return e;
}

async function refreshAccount() {
  try { me = await api("/api/auth/me"); } catch { me = null; }
  const box = $("#account");
  box.replaceChildren();
  $("#auth").hidden = !!me;
  $("#mine").hidden = !me;
  if (me) {
    box.append(el("span", `Signed in as ${me.name}`));
    if (me.role === "Staff" || me.role === "Admin") { const a = el("a", "Desk"); a.href = "/desk.html"; box.append(a); }
    if (me.role === "Admin") { const a = el("a", "Reports"); a.href = "/reports.html"; box.append(a); }
    const out = el("button", "Sign out", "link");
    out.onclick = async () => { await api("/api/auth/logout", { method: "POST", headers: H }); refreshAccount(); };
    box.append(out);
    loadBookings();
  }
}

async function loadBookings() {
  const rows = await api("/api/bookings/mine");
  const tbody = $("#bookings");
  tbody.replaceChildren();
  for (const b of rows) {
    const tr = el("tr");
    [b.vehicle, b.pickupDate, b.returnDate, rand(b.totalPrice), b.status].forEach((v) => tr.append(el("td", v)));
    const td = el("td");
    if (b.status === "Confirmed") {
      const btn = el("button", "Cancel", "small");
      btn.onclick = async () => {
        const r = await api(`/api/bookings/${b.id}/cancel`, { method: "POST", headers: H });
        say(r.cancellationFee > 0 ? `Cancelled. Late cancellation fee: ${rand(r.cancellationFee)}` : "Cancelled free of charge.");
        loadBookings();
      };
      td.append(btn);
    }
    tr.append(td);
    tbody.append(tr);
  }
}

$("#search").addEventListener("submit", async (e) => {
  e.preventDefault();
  const f = new FormData(e.target);
  const q = new URLSearchParams({ from: f.get("from"), to: f.get("to") });
  if (f.get("category")) q.set("category", f.get("category"));
  const extras = { gps: f.has("gps"), childSeat: f.has("childSeat") };
  try {
    const cars = await api(`/api/vehicles?${q}`);
    const grid = $("#results");
    grid.replaceChildren();
    say(cars.length ? `${cars.length} cars available` : "No cars free for those dates.");
    for (const c of cars) {
      const quote = await api(`/api/vehicles/${c.id}/quote?${q}&gps=${extras.gps}&childSeat=${extras.childSeat}`);
      const card = el("div", undefined, "car");
      card.append(el("h3", c.name), el("p", `${c.category} | ${c.transmission} | ${c.seats} seats`),
        el("p", `${rand(c.dailyRate)} per day`),
        el("p", `${quote.days} days: ${rand(quote.total)}${quote.discount ? " (weekly discount applied)" : ""}`, "price"));
      const btn = el("button", me ? "Book" : "Sign in to book");
      btn.disabled = !me;
      btn.onclick = async () => {
        try {
          await api("/api/bookings", { method: "POST", headers: H, body: JSON.stringify({
            vehicleId: c.id, pickupDate: f.get("from"), returnDate: f.get("to"), ...extras }) });
          say(`Booked the ${c.name}.`);
          card.remove();
          loadBookings();
        } catch (err) { say(err.message, true); }
      };
      card.append(btn);
      grid.append(card);
    }
  } catch (err) { say(err.message, true); }
});

$("#login").addEventListener("submit", async (e) => {
  e.preventDefault();
  const f = Object.fromEntries(new FormData(e.target));
  try { await api("/api/auth/login", { method: "POST", headers: H, body: JSON.stringify(f) }); e.target.reset(); refreshAccount(); }
  catch (err) { say(err.message, true); }
});

$("#register").addEventListener("submit", async (e) => {
  e.preventDefault();
  const f = Object.fromEntries(new FormData(e.target));
  try {
    await api("/api/auth/register", { method: "POST", headers: H, body: JSON.stringify(f) });
    await api("/api/auth/login", { method: "POST", headers: H, body: JSON.stringify({ email: f.email, password: f.password }) });
    e.target.reset();
    refreshAccount();
  } catch (err) { say(err.message, true); }
});

refreshAccount();
