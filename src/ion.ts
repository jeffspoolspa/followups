// The only file that knows ION: our customer and our offer in, ionservice's calls out (its docs/client-guide.md).
import { randomUUID } from "node:crypto";
import type { Kind } from "./catalog.ts";
import { approvedItems, approvedOn, description, techNote, type Customer, type Offer, type OrderAnswer } from "./offer.ts";

// ION's own form ids, from 2026's salt cell clean work orders; proven by test work order 5262632 (2026-12-22).
const ASSIGNMENT_PENDING = "14912";   // -A ASSIGN PEND, (BWK): St. Marys' orders wait on it too
const NET_15 = "13232";
const INVOICED_WHEN_CLOSED = "1";
const work: Record<Kind, { typeId: string; itemId: string; sku: string }> = {
  salt_cell_clean: { typeId: "54844", itemId: "932207", sku: "SALT CELL CLEAN" },
};

/** One call to ionservice, as it is saved before it is sent. Its id is the Idempotency-Key: ionservice answers a repeat
 * with the write it already holds, never a second one. */
export type IonRequest = { id: string; offerId: string; method: "POST"; path: string; body: string };

/** What came back from one send: ionservice's status and answer, or why there was none. */
export type Outcome = { status: number | null; answer: any; error: string | null };

export type Ion = { customer(ref: string): Promise<Customer | null>; send(request: IonRequest): Promise<Outcome> };

/** The approved offer as ionservice takes it. */
export const workOrderRequest = (offer: Offer): IonRequest => ({
  id: randomUUID(), offerId: offer.id, method: "POST", path: "/v2/work-orders",
  body: JSON.stringify({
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
  }),
});

/** What an outcome means for the offer. */
export function meaning({ status, answer, error }: Outcome): OrderAnswer {
  if (status === null) return { is: "waiting", why: `ION Service could not be reached: ${error}` };
  // 401, 403, 408, 429: our key or the pace, not the order. It is sent again, as after a 5xx.
  if (status >= 500 || [401, 403, 408, 429].includes(status)) return { is: "waiting", why: `ION Service answered ${status}` };
  if (status >= 400) return { is: "office", why: `ION Service refused it (${status}): ${answer?.message ?? answer?.detail ?? answer?.code ?? "no reason given"}` };
  if (answer?.state === "Done" && answer.ionId) return { is: "made", workOrder: String(answer.ionId), differs: answer.error ?? null };
  if (answer?.state === "Failed") return { is: "office", why: answer.error ?? "ION refused the work order" };
  if (answer?.state === "Unknown") return { is: "office", why: "ION may have made the work order without answering. Look in ION before adding one." };
  return { is: "waiting", why: answer?.error ?? "ION Service has not made it yet" };
}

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

    async send(request) {
      try {
        const response = await call(request.path, { method: request.method, body: request.body, headers: { "Idempotency-Key": request.id } });
        return { status: response.status, answer: await response.json().catch(() => null), error: null };
      } catch (failed) {
        return { status: null, answer: null, error: (failed as Error).message };
      }
    },
  };
}
