import { createHash, timingSafeEqual } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Hono } from "hono";
import { catalog, isKind } from "./catalog.ts";
import { workOrderRequest, type Ion } from "./ion.ts";
import { approvedItems, isOpen, makeOffer, total, type Offer } from "./offer.ts";
import { approvedPage, closedPage, openPage } from "./page.ts";
import type { Store } from "./store.ts";

const same = (a: string, b: string) => {
  const digest = (text: string) => createHash("sha256").update(text).digest();
  return timingSafeEqual(digest(a), digest(b));
};
const isDay = (value: unknown) => typeof value === "string" && /^\d{4}-\d\d-\d\d$/.test(value)
  && new Date(`${value}T00:00:00Z`).toJSON()?.slice(0, 10) === value;
const uuid = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

export function server(store: Store, ion: Ion, settings: { apiKey: string; publicUrl: string }, now = () => new Date()) {
  const app = new Hono();

  const shape = (offer: Offer) => ({
    id: offer.id, url: `${settings.publicUrl.replace(/\/$/, "")}/approve/${offer.token}`,
    customerName: offer.customerName, address: offer.address, visitDate: offer.visitDate,
    technician: offer.technician, nameOnPage: offer.nameOnPage,
    items: offer.items.map(item => ({ kind: item.kind, title: catalog[item.kind].title, ...item.issue, price: item.priceCents / 100, approved: item.approved })),
    total: total(offer.items) / 100, approvedTotal: total(approvedItems(offer)) / 100,
    createdAt: offer.createdAt, expiresAt: offer.expiresAt, openedAt: offer.openedAt, withdrawnAt: offer.withdrawnAt,
    approvedAt: offer.approvedAt, order: offer.order, workOrder: offer.workOrder, problem: offer.problem,
  });

  app.get("/health", c => c.text("ok"));

  const font = readFile(new URL("./figtree.woff2", import.meta.url));
  app.get("/figtree.woff2", async c =>
    c.body(new Uint8Array(await font), 200, { "Content-Type": "font/woff2", "Cache-Control": "public, max-age=31536000, immutable" }));

  // ---- ours: make, read and withdraw a link ----

  app.use("/offers/*", async (c, next) => {
    if (!same(c.req.header("Authorization") ?? "", `Bearer ${settings.apiKey}`)) return c.json({ code: "unauthorized" }, 401);
    await next();
  });

  app.post("/offers", async c => {
    const body = await c.req.json().catch(() => null) as any;
    const items = Array.isArray(body?.items) ? body.items : [];
    const missing = ["ionCustomerId", "by", "nameOnPage", "technician"].filter(field => typeof body?.[field] !== "string" || !body[field].trim());
    if (missing.length || !items.length) return c.json({ code: "missing", fields: items.length ? missing : [...missing, "items"] }, 400);
    if (!items.every((item: any) => isKind(item?.kind))) return c.json({ code: "unknown_kind", kinds: Object.keys(catalog) }, 400);
    if (!items.every((item: any) => item.price == null || typeof item.price === "number")) return c.json({ code: "price_not_a_number" }, 400);
    if (!isDay(body.visitDate)) return c.json({ code: "visit_date_not_a_date" }, 400);
    if (!items.every((item: any) => Array.isArray(item.findings) && (item.details == null || typeof item.details === "string")))
      return c.json({ code: "findings_required" }, 400);
    const made = makeOffer(await ion.customer(body.ionCustomerId.trim()),
      { visitDate: body.visitDate, technician: body.technician.trim(), nameOnPage: body.nameOnPage.trim() },
      items.map((item: any) => ({ kind: item.kind, issue: { findings: item.findings, details: item.details?.trim() || null }, ...(item.price == null ? {} : { priceCents: Math.round(item.price * 100) }) })), body.by.trim(), now());
    if (typeof made === "string") return c.json({ code: made }, made === "no_such_customer" ? 404 : 422);
    return c.json(shape(await store.add(made)));
  });

  app.get("/offers/:id", async c => {
    const id = c.req.param("id"), offer = uuid.test(id) ? await store.find("id", id) : null;
    return offer ? c.json(shape(offer)) : c.json({ code: "no_such_offer" }, 404);
  });

  app.post("/offers/:id/withdraw", async c => {
    const id = c.req.param("id");
    const offer = uuid.test(id) ? await store.change("id", id, held => held.approvedAt || held.withdrawnAt ? null : { ...held, withdrawnAt: now() }) : null;
    if (!offer) return c.json({ code: "no_such_offer" }, 404);
    return offer.approvedAt ? c.json({ code: "already_approved" }, 409) : c.json(shape(offer));
  });

  // ---- the customer's: opening the link approves nothing, because mail scanners open links; the button does ----

  app.use("/approve/*", async (c, next) => {
    await next();
    c.header("Cache-Control", "no-store");
    c.header("Referrer-Policy", "no-referrer");
    c.header("X-Frame-Options", "DENY");
  });

  app.get("/approve/:token", async c => {
    const offer = await store.find("token", c.req.param("token"));
    if (offer?.approvedAt) return c.html(approvedPage(offer));
    if (!offer || !isOpen(offer, now())) return c.html(closedPage());
    if (!offer.openedAt) await store.change("id", offer.id, held => held.openedAt ? null : { ...held, openedAt: now() });
    return c.html(openPage(offer));
  });

  app.post("/approve/:token", async c => {
    const token = c.req.param("token");
    const chosen = (await c.req.formData().catch(() => new FormData())).getAll("item").filter(isKind);
    await store.approve(token, chosen, now(), workOrderRequest);
    return c.redirect(`/approve/${encodeURIComponent(token)}`, 303);   // so a refresh posts nothing
  });

  app.onError((failed, c) => {
    console.error(`${c.req.method} ${c.req.path.replace(/^\/approve\/.*/, "/approve")}:`, failed.message);   // never the token
    return c.req.path.startsWith("/approve/")
      ? c.text("Something went wrong on our side. Please try again, or call the office at (912) 554-0636.", 500)
      : c.json({ code: "failed" }, 500);
  });

  return app;
}
