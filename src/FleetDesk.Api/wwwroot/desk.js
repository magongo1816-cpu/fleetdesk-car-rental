"use strict";
// Rental desk for Staff and Admin: every booking, with pick-up and return buttons.
const H = { "Content-Type": "application/json", "X-FleetDesk-Request": "1" };
const $ = (s) => document.querySelector(s);
const NEXT = { Confirmed: ["PickedUp", "Pick up"], PickedUp: ["Returned", "Return"] };

function el(tag, text, cls) {
  const e = document.createElement(tag);
  if (text !== undefined) e.textContent = text;
  if (cls) e.className = cls;
  return e;
}

function say(text, bad = false) { const m = $("#message"); m.textContent = text; m.className = bad ? "bad" : "good"; }

async function load() {
  const res = await fetch("/api/desk/bookings", { credentials: "same-origin" });
  if (res.status === 401 || res.status === 403) { say("Staff only. Sign in with a staff or admin account on the home page.", true); return; }
  const rows = await res.json();
  const me = await (await fetch("/api/auth/me", { credentials: "same-origin" })).json();
  const nav = $("#account");
  nav.replaceChildren(el("span", `Signed in as ${me.name} (${me.role})`));
  if (me.role === "Admin") { const a = el("a", "Reports"); a.href = "/reports.html"; nav.append(a); }
  const tbody = $("#desk-rows");
  tbody.replaceChildren();
  for (const b of rows) {
    const tr = el("tr");
    [String(b.id), b.vehicle, b.plate, b.customer, b.pickupDate, b.returnDate, b.status].forEach((v) => tr.append(el("td", v)));
    const td = el("td");
    const next = NEXT[b.status];
    if (next) {
      const btn = el("button", next[1], "small");
      btn.onclick = async () => {
        const r = await fetch(`/api/desk/bookings/${b.id}/status`,
          { method: "POST", headers: H, credentials: "same-origin", body: JSON.stringify({ status: next[0] }) });
        say(r.ok ? `Booking ${b.id}: ${next[1].toLowerCase()} recorded.` : (await r.json()).error, !r.ok);
        load();
      };
      td.append(btn);
    }
    tr.append(td);
    tbody.append(tr);
  }
}

load();
