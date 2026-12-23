// The customer's page, to Carter's design (2026-12-23). It never names the customer.
import { readFileSync } from "node:fs";
import { html, raw } from "hono/html";
import { catalog } from "./catalog.ts";
import { approvedItems, money, total, type Item, type Offer } from "./offer.ts";

const beside = (file: string) => raw(readFileSync(new URL(file, import.meta.url), "utf8"));
const css = beside("./page.css"), script = beside("./page.client.js");

const icon = (size: number, box: number, width: number, path: string) => raw(`<svg viewBox="0 0 ${box} ${box}" width="${size}" height="${size}"
  fill="none" stroke="currentColor" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${path}</svg>`);
const cross = icon(20, 20, 1.6, '<path d="M5.500 5.500l9 9M14.500 5.500l-9 9"/>');
const tick = icon(16, 16, 1.8, '<path d="M3 8.500l3.300 3.300L13 4.500"/>');
const arrow = icon(18, 18, 1.8, '<path d="M3 9h12M10.500 4.500L15 9l-4.500 4.500"/>');

const day = (visitDate: string) => { const [year, month, date] = visitDate.split("-"); return `${month}/${date}/${year}`; };
const row = (name: string, cents: number, kind = "") => html`<div class="r ${kind}"><span>${name}</span><span>${money(cents)}</span></div>`;
const title = (item: Item) => catalog[item.kind].title;

export const openPage = (offer: Offer) => shell("Service follow-up", html`
  <section class="c v"><h1>Service follow-up</h1>
    <dl>${[["Account ID", offer.customerRef], ["Visit date", day(offer.visitDate)], ["Technician", offer.technician], ["Address", offer.address.split(",")[0]]]
      .map(([name, value]) => html`<div><dt>${name}</dt><dd>${value}</dd></div>`)}</dl></section>
  <div class="cols">
    <section class="c is">
      <div class="ls"><h2>Issues reported</h2>${offer.items.map((item, n) =>
        html`<button class="i" type="button" data-n="${n}" aria-expanded="false"><div class="hd">${issue(item)}<span class="go">Details</span></div></button>`)}</div>
      ${offer.items.map(item => html`<template>${detail(item)}</template>`)}
    </section>
    <section class="c"><h2>Recommended parts and services</h2>
      <form method="post">
        <div class="list">${offer.items.length === 1
          ? offer.items.map(item => html`<input type="hidden" name="item" value="${item.kind}">${row(title(item), item.priceCents)}`)
          : offer.items.map(item => html`<label class="r"><input type="checkbox" name="item" value="${item.kind}" data-cents="${item.priceCents}" checked><span>${title(item)}</span><span>${money(item.priceCents)}</span></label>`)}</div>
        ${row("Total", total(offer.items), "t")}
        <button class="ok"><span>Approve ${offer.items.length} item${offer.items.length > 1 ? "s" : ""}</span>${arrow}</button>
      </form>
    </section>
  </div>
  <script>${script}</script>`);

export const approvedPage = (offer: Offer) => {
  const left = offer.items.filter(item => !item.approved);
  return shell("Thank you", html`<div class="c done"><h1>Thank you</h1>
    <p class="ad">Our office will contact you to schedule.</p>
    <div class="list">${approvedItems(offer).map(item => row(title(item), item.priceCents))}</div>
    ${row("Total", total(approvedItems(offer)), "t")}
    ${left.length ? html`<p class="x">Not approved: ${left.map(title).join(", ")}</p>` : ""}</div>`);
};

export const closedPage = () => shell("Link no longer active", html`<div class="c done"><h1>Link no longer active</h1>
  <p class="ad">This link has expired or was replaced. Please call the office and we will help you.</p></div>`);

const issue = (item: Item) => html`<div><b>${catalog[item.kind].equipment}</b><span>${
  item.issue.findings.map((one, n, all) => html`<i>${n ? one[0]!.toLowerCase() + one.slice(1) : one}${n < all.length - 1 ? "," : ""}</i> `)}</span></div>`;

// Every opened issue has the same sections in the same order.
const detail = (item: Item) => {
  const { equipment, why, includes, separate, howOften } = catalog[item.kind];
  return html`<button class="hd" type="button" aria-expanded="true" aria-label="Close ${equipment}">${issue(item)}${cross}</button>
    <div class="d">${item.issue.details ? html`<p>${item.issue.details}</p>` : ""}
      <section><h3>Why it matters</h3>${why}</section>
      <section><h3>What's included</h3>${includes.map(line => html`<div class="ck">${tick}<span>${line}</span></div>`)}</section>
      <section><h3>Why it's a separate service</h3>${separate}</section>
      <section><h3>How often</h3>${howOften}</section></div>`;
};

const shell = (name: string, body: unknown) => html`<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex"><title>${name} | Jeff's Pool &amp; Spa Service</title><style>${css}</style></head>
<body><header><div class="w"><div class="pill">Jeff's Pool &amp; Spa Service</div><a class="pill" href="tel:+19125540636">Call Us: (912) 554-0636</a></div></header>
<main class="w">${body}</main></body></html>`;
