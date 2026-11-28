"use strict";
// Admin reports page. Bars are sized through element.style (CSSOM), which the Content-Security-Policy allows.
const $ = (s) => document.querySelector(s);
const rand = (n) => `R ${Number(n).toLocaleString("en-ZA", { minimumFractionDigits: 2 })}`;

function el(tag, text, cls) {
  const e = document.createElement(tag);
  if (text !== undefined) e.textContent = text;
  if (cls) e.className = cls;
  return e;
}

async function get(path) {
  const res = await fetch(path, { credentials: "same-origin" });
  if (res.status === 401 || res.status === 403) throw new Error("Admins only. Sign in with an admin account on the home page.");
  const body = await res.json();
  if (!res.ok) throw new Error(body.error || res.statusText);
  return body;
}

function say(text, bad = false) { const m = $("#message"); m.textContent = text; m.className = bad ? "bad" : "good"; }

function bar(pct) {
  const wrap = el("div", undefined, "bar");
  const fill = el("span");
  fill.style.width = `${Math.min(100, pct)}%`;
  wrap.append(fill, el("small", `${pct}%`));
  return wrap;
}

async function loadUtilisation(from, to) {
  const rows = await get(`/api/admin/reports/utilisation?from=${from}&to=${to}`);
  const tbody = $("#util-rows");
  tbody.replaceChildren();
  for (const r of rows) {
    const tr = el("tr");
    tr.append(el("td", r.vehicle), el("td", r.registrationPlate), el("td", String(r.bookedDays)));
    const td = el("td"); td.append(bar(r.utilisationPct)); tr.append(td);
    tr.append(el("td", rand(r.revenue)));
    tbody.append(tr);
  }
}

async function loadRevenue(year) {
  const months = await get(`/api/admin/reports/revenue?year=${year}`);
  const tbody = $("#revenue-rows");
  const chart = $("#revenue-chart");
  tbody.replaceChildren();
  chart.replaceChildren();
  const max = Math.max(1, ...months.map((m) => m.total));
  for (const m of months) {
    const tr = el("tr");
    [m.month, String(m.bookings), rand(m.rentalRevenue), rand(m.cancellationFees), rand(m.total)]
      .forEach((v) => tr.append(el("td", v)));
    tbody.append(tr);
    const col = el("div", undefined, "col");
    const fill = el("span");
    fill.style.height = `${(100 * m.total) / max}%`;
    fill.title = `${m.month}: ${rand(m.total)}`;
    col.append(fill, el("small", m.month.slice(5)));
    chart.append(col);
  }
  $("#rev-bookings").textContent = String(months.reduce((a, m) => a + m.bookings, 0));
  $("#rev-total").textContent = rand(months.reduce((a, m) => a + m.total, 0));
}

const today = new Date();
const iso = (d) => d.toISOString().slice(0, 10);
const first = new Date(Date.UTC(today.getFullYear(), today.getMonth(), 1));
const next = new Date(Date.UTC(today.getFullYear(), today.getMonth() + 1, 1));
$("#util").from.value = iso(first);
$("#util").to.value = iso(next);
$("#revenue").year.value = today.getFullYear();

$("#util").addEventListener("submit", (e) => {
  e.preventDefault();
  loadUtilisation(e.target.from.value, e.target.to.value).catch((err) => say(err.message, true));
});
$("#revenue").addEventListener("submit", (e) => {
  e.preventDefault();
  loadRevenue(e.target.year.value).catch((err) => say(err.message, true));
});

Promise.all([loadUtilisation(iso(first), iso(next)), loadRevenue(today.getFullYear())])
  .catch((err) => say(err.message, true));
