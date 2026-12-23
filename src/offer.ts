// The rules of an offer. No database, no ION, no web: see MODEL.md.
import { randomBytes, randomUUID } from "node:crypto";
import { catalog, offices, type Kind } from "./catalog.ts";

/** What the technician reported: findings from the kind's list, and anything to add in our words. */
export type Issue = { findings: string[]; details: string | null };
export type Item = { kind: Kind; issue: Issue; priceCents: number; approved: boolean };
export type Customer = { ref: string; name: string; address: string; office: string | null; active: boolean };

/** none: not approved. waiting: approved, no work order yet. made: it stands. office: a person must enter it. */
export type OrderStatus = "none" | "waiting" | "made" | "office";

export type Offer = {
  id: string;
  token: string;
  customerRef: string;
  customerName: string;
  address: string;
  /** The visit the notice follows, YYYY-MM-DD. */
  visitDate: string;
  /** The technician's first name. */
  technician: string;
  /** The customer as the notice writes them, not as ION does. */
  nameOnPage: string;
  items: Item[];
  by: string;
  createdAt: Date;
  expiresAt: Date;
  openedAt: Date | null;
  withdrawnAt: Date | null;
  approvedAt: Date | null;
  order: OrderStatus;
  workOrder: string | null;
  /** For the office: why no work order is confirmed, or what it shows otherwise than asked. */
  problem: string | null;
  officeToTell: boolean;
  officeToldAt: Date | null;
};

export type Refusal =
  | "no_such_customer" | "customer_inactive" | "office_not_served" | "price_not_positive" | "items_not_distinct" | "finding_not_listed";

const HOUR = 3_600_000;
export const LIFE = 14 * 24 * HOUR;
/** With no answer this long after the approval the office is told, while it is still tried. */
export const TELL_AFTER = HOUR;
/** And after this long it is the office's: ionservice never runs a request more than a day old. */
export const GIVE_UP_AFTER = 20 * HOUR;

export function makeOffer(
  customer: Customer | null, visit: Pick<Offer, "visitDate" | "technician" | "nameOnPage">, work: { kind: Kind; issue: Issue; priceCents?: number }[], by: string, now: Date,
): Offer | Refusal {
  if (work.length === 0 || new Set(work.map(w => w.kind)).size !== work.length) return "items_not_distinct";
  if (work.some(({ kind, issue }) => !issue.findings.length || issue.findings.some(one => !catalog[kind].findings.includes(one))))
    return "finding_not_listed";
  if (!customer) return "no_such_customer";
  if (!customer.active) return "customer_inactive";
  if (!customer.office || !offices.includes(customer.office)) return "office_not_served";
  const items = work.map(w => ({ kind: w.kind, issue: w.issue, priceCents: w.priceCents ?? catalog[w.kind].priceCents, approved: false }));
  if (items.some(item => !Number.isSafeInteger(item.priceCents) || item.priceCents <= 0)) return "price_not_positive";
  return {
    id: randomUUID(), token: randomBytes(24).toString("base64url"),
    customerRef: customer.ref, customerName: customer.name, address: customer.address, ...visit, items, by,
    createdAt: now, expiresAt: new Date(now.getTime() + LIFE), openedAt: null, withdrawnAt: null, approvedAt: null,
    order: "none", workOrder: null, problem: null, officeToTell: false, officeToldAt: null,
  };
}

export const isOpen = (offer: Offer, now: Date) => !offer.approvedAt && !offer.withdrawnAt && now < offer.expiresAt;
export const approvedItems = (offer: Offer) => offer.items.filter(item => item.approved);
export const total = (items: Item[]) => items.reduce((sum, item) => sum + item.priceCents, 0);
export const sharesWork = (a: Offer, b: Offer) => a.items.some(x => b.items.some(y => y.kind === x.kind));
export const sameOffer = (a: Offer, b: Offer) => {
  const key = (offer: Offer) => JSON.stringify([offer.address, offer.visitDate, offer.technician, offer.nameOnPage,
    offer.items.map(i => JSON.stringify([i.kind, i.priceCents, i.issue.findings, i.issue.details])).sort()]);
  return key(a) === key(b);
};

/** The customer approved these kinds and left the rest. Null when it changes nothing: the link is closed, was already
 * approved (the first choice stands), or none of its items was chosen. */
export function approve(offer: Offer, chosen: Kind[], now: Date): Offer | null {
  if (!isOpen(offer, now) || !offer.items.some(item => chosen.includes(item.kind))) return null;
  return {
    ...offer, approvedAt: now, order: "waiting",
    items: offer.items.map(item => ({ ...item, approved: chosen.includes(item.kind) })),
  };
}

export type OrderAnswer =
  | { is: "made"; workOrder: string; differs: string | null }
  | { is: "waiting"; why: string }    // no answer yet: ask again
  | { is: "office"; why: string };    // refused, or it may stand unconfirmed: never sent again

export function answered(offer: Offer, answer: OrderAnswer, now: Date): Offer {
  if (answer.is === "made")
    return { ...offer, order: "made", workOrder: answer.workOrder, problem: answer.differs, officeToTell: answer.differs !== null };
  const waited = now.getTime() - offer.approvedAt!.getTime();
  if (answer.is === "office" || waited >= GIVE_UP_AFTER)
    return { ...offer, order: "office", problem: answer.why, officeToTell: true };
  return { ...offer, problem: answer.why, officeToTell: offer.officeToTell || (waited >= TELL_AFTER && !offer.officeToldAt) };
}

/** The day the customer approved, on our clock. */
export const approvedOn = (offer: Offer) =>
  new Intl.DateTimeFormat("en-CA", { timeZone: "America/New_York", dateStyle: "short" }).format(offer.approvedAt!);

export function description(offer: Offer) {
  const [year, month, day] = approvedOn(offer).split("-").map(Number);
  return `Approved online by customer on ${month}/${day}/${year}. `
    + approvedItems(offer).map(item => `${catalog[item.kind].title}.`).join(" ");
}

export const techNote = (offer: Offer) => approvedItems(offer).map(item => catalog[item.kind].techNote).join("\n\n");

export const money = (cents: number) =>
  `$${(cents / 100).toLocaleString("en-US", { minimumFractionDigits: 2 })}`;
