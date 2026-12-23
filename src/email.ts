import { createHash } from "node:crypto";
import { html } from "hono/html";
import { catalog } from "./catalog.ts";
import type { TellOffice } from "./follow.ts";
import { approvedItems, money, type Offer } from "./offer.ts";

/** Never the customer's name in a subject (Carter, 2026-12-21). */
export const officeSubject = (offer: Offer) =>
  offer.workOrder ? "Approved online: check the work order" : "Approved online: work order not confirmed";

export const officeBody = async (offer: Offer) => String(await html`
  <p>A customer approved this work online. ${offer.workOrder
    ? `Work order ${offer.workOrder} was made, but ION shows something other than what was asked. Please check it.`
    : "The work order is not confirmed in ION. Look in ION for this customer before adding one by hand, so it is not made twice."}</p>
  <table cellpadding="4">
    ${[["Customer", offer.customerName], ["ION customer", offer.customerRef], ["Address", offer.address],
      ["Work", approvedItems(offer).map(item => `${catalog[item.kind].title} ${money(item.priceCents)}`).join(", ")],
      ["What happened", offer.problem ?? ""]].map(([name, value]) => html`<tr><td><b>${name}</b></td><td>${value}</td></tr>`)}
  </table>`);

/** Through commsservice (its docs/api.md), which picks the sender. The key holds the words too: it refuses a key whose
 * message has changed, and an order's problem can change between tries. */
export const viaCommsservice = (url: string, key: string, to: string): TellOffice => async offer => {
  const html = await officeBody(offer);
  const response = await fetch(`${url.replace(/\/$/, "")}/v1/emails`, {
    method: "POST", signal: AbortSignal.timeout(30_000),
    headers: {
      Authorization: `Bearer ${key}`, "Content-Type": "application/json",
      "Idempotency-Key": `${offer.id}-${offer.order}-${createHash("sha256").update(html).digest("hex").slice(0, 16)}`,
    },
    body: JSON.stringify({
      to, subject: officeSubject(offer), html, purpose: "transactional", reason: "online_approval_problem",
      references: [{ kind: "offer", id: offer.id }],
    }),
  });
  if (!response.ok) console.error(`the office was not told of offer ${offer.id}: commsservice answered ${response.status}`);
  return response.ok;
};
