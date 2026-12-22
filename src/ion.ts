// The only file that knows ION: our customer and our offer in, ionservice's calls out (its docs/client-guide.md).
import type { Kind } from "./catalog.ts";
import { approvedItems, approvedOn, description, techNote, type Customer, type Offer, type OrderAnswer } from "./offer.ts";

// ION's own form ids, from 2026's salt cell clean work orders; proven by test work order 5262632 (2026-12-22).
const ASSIGNMENT_PENDING = "14912";   // -A ASSIGN PEND, (BWK): St. Marys' orders wait on it too
const NET_15 = "13232";
const INVOICED_WHEN_CLOSED = "1";
const work: Record<Kind, { typeId: string; itemId: string; sku: string }> = {
  salt_cell_clean: { typeId: "54844", itemId: "932207", sku: "SALT CELL CLEAN" },
};

export type Ion = { customer(ref: string): Promise<Customer | null>; order(offer: Offer): Promise<OrderAnswer> };

/** Built only from the offer, so asking again is the same request byte for byte. */
export const orderBody = (offer: Offer) => JSON.stringify({
  customerId: offer.customerRef,
  date: approvedOn(offer),
  typeId: work[approvedItems(offer)[0]!.kind].typeId,   // one work order for all approved, of the first item's type
  assignedToId: ASSIGNMENT_PENDING,
  termId: NET_15,
  billingTypeId: INVOICED_WHEN_CLOSED,
  description: description(offer),
  techNote: techNote(offer),
  lines: approvedItems(offer).map(item => ({
    itemId: work[item.kind].itemId, sku: work[item.kind].sku, quantity: 1, price: item.priceCents / 100,
  })),
});

export function ionservice(url: string, key: string, fetcher: typeof fetch = fetch): Ion {
  const call = (path: string, init: RequestInit = {}) => fetcher(`${url.replace(/\/$/, "")}${path}`, {
    ...init, signal: AbortSignal.timeout(30_000),
    headers: { Authorization: `Bearer ${key}`, "Content-Type": "application/json", ...init.headers },
  });

  return {
    async customer(ref) {
      const response = await call(`/v2/customers/${encodeURIComponent(ref)}`);
      if (response.status === 404) return null;
      if (!response.ok) throw new Error(`ionservice answered ${response.status} for a customer`);
      const { customer, provenance } = await response.json() as any;
      const at = customer.service ?? {};
      // ION's first address line is the customer's name and the second the street; with no second, the first is.
      const street = at.line2?.trim() ? [at.line2, at.line3] : [at.line1];
      return {
        ref: customer.customerId, name: customer.name ?? "", office: customer.office?.label ?? null,
        address: [...street, at.city, `${at.state ?? ""} ${at.postal ?? ""}`].map(p => p?.trim()).filter(Boolean).join(", "),
        active: !customer.inactive && !provenance?.deletedAt,
      };
    },

    // Sent under the offer's id: ionservice answers a repeat with the write it already holds, never a second one.
    async order(offer) {
      let response: Response, write: any;
      try {
        response = await call("/v2/work-orders", {
          method: "POST", body: orderBody(offer), headers: { "Idempotency-Key": `followups:${offer.id}` },
        });
        write = await response.json().catch(() => null);
      } catch (failed) {
        return { is: "waiting", why: `ION Service could not be reached: ${(failed as Error).message}` };
      }
      if (response.status >= 500) return { is: "waiting", why: `ION Service answered ${response.status}` };
      // 401, 403, 408, 429: our key or the pace, not the order. It is asked again.
      if ([401, 403, 408, 429].includes(response.status)) return { is: "waiting", why: `ION Service answered ${response.status}` };
      if (!response.ok) return { is: "office", why: `ION Service refused it (${response.status}): ${write?.message ?? write?.detail ?? write?.code ?? "no reason given"}` };
      switch (write?.state) {
        case "Done": if (write.ionId) return { is: "made", workOrder: String(write.ionId), differs: write.error ?? null }; break;
        case "Failed": return { is: "office", why: write.error ?? "ION refused the work order" };
        case "Unknown": return { is: "office", why: "ION may have made the work order without answering. Look in ION before adding one." };
      }
      return { is: "waiting", why: write?.error ?? "ION Service has not made it yet" };
    },
  };
}
