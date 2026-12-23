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

export const viaResend = (key: string, to: string): TellOffice => async offer => {
  const response = await fetch("https://api.resend.com/emails", {
    method: "POST", signal: AbortSignal.timeout(15_000),
    headers: { Authorization: `Bearer ${key}`, "Content-Type": "application/json", "Idempotency-Key": `${offer.id}-${offer.order}` },
    body: JSON.stringify({
      from: "Jeff's Pool & Spa Service <notifications@jeffspoolspa.com>", to, subject: officeSubject(offer), html: await officeBody(offer),
    }),
  });
  if (!response.ok) console.error(`the office was not told of offer ${offer.id}: Resend answered ${response.status}`);
  return response.ok;
};
