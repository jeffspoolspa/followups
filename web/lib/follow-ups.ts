import type { Line, Named } from './catalog';

/** Follow-ups as the API gives them (src/Presentation/Office/FollowUpApi.cs). */
export type Status = 'ToReview' | 'WaitingOnCustomer' | 'InProgress' | 'Resolved';
export type Issue = Named & {
  catalogIssueId: string | null; within: string | null; typeId: string | null; subtypeId: string | null; note: string; photos: string[]; status: Status; resolution: keyof typeof resolutions | null; actionId: string | null;
  needsLink: boolean; needsMatch: boolean; canReopen: boolean;
};
export type Action = Named & { lines: Line[] | null; total: number | null; needsPrice: boolean; needsPicking: boolean; outcome: { approved: boolean; at: string; by: string; byPhone: boolean } | null };
export type FollowUp = {
  id: string; version: number; customer: Named; visit: Visit | null; technician: string | null; equipmentOff: boolean; status: Status; submittedAt: string;
  issues: Issue[]; actions: Action[]; readOut: string; notes: { id: string; at: string; by: string; text: string }[];
  timeline: { id: string; at: string; by: string; said: string }[];
};

export type New = { customerId: string; customerName: string; equipmentOff: boolean; issues: { catalogIssueId: string; note: string }[] };

/** A new issue for the catalog. A type or subtype with no id is new too. */
export type NewIssue = { type: { id: string | null; name: string }; subtype: { id: string | null; name: string }; issue: string };

/** One thing the office does to a follow-up. */
export type Change =
  | { kind: 'correct'; issueId: string; catalogIssueId: string }
  | { kind: 'add'; issueId: string; made: NewIssue }
  | { kind: 'dismiss' | 'reopen'; issueId: string }
  | { kind: 'estimate'; actionId: string; lines: Line[] }
  | { kind: 'split'; issueIds: string[] }
  | { kind: 'note'; text: string }
  | { kind: 'visit'; visitId: string }
  | { kind: 'send'; to: string }
  | { kind: 'phoned'; actionId: string; approved: boolean };

export type Visit = { id: string; date: string; technician: string };
export type FoundVisit = Visit & { work: string };

/** What the technician recorded on one pool or spa, read live from ION (src/Application/Ports/IVisits.cs). */
export type VisitLog = {
  body: string; technician: string; in: string | null; out: string | null; notDone: string | null; note: string | null;
  readings: { label: string; value: string }[]; chemicals: { name: string; quantity: number }[]; photos: { url: string; thumbnail: string }[];
};

/** What the customer reads (src/Presentation/Customers/CustomerApi.cs). An item has an answer once they have given it. */
export type Item = { actionId: string; name: string; reported: string; nextStep: string; price: number | null; taxed: boolean; answer: 'Approved' | 'Denied' | null };
export type Notice = { accountId: string; visitDate: string; technician: string | null; handlingOne: string; handlingMany: string; groups: { type: string; items: Item[] }[] };
/** `to` is the address on file, if it could be looked up. */
export type Preview = { email: { subject: string; html: string }; page: Notice; to: string | null };

export const stages: Record<Status, string> = { ToReview: 'To review', WaitingOnCustomer: 'Waiting on customer', InProgress: 'In progress', Resolved: 'Resolved' };
export const resolutions = {
  Fixed: 'Fixed', CustomerHandling: 'Customer is handling it', NoActionNeeded: 'No action needed', NotAnIssue: 'Not an issue', ClosedByOffice: 'Closed by the office',
};

/** An issue in its subtype. One the catalog lacks is in as much of it as the technician picked. */
export const called = (i: Issue) => i.within ? `${i.within}: ${i.name}` : i.name;

/** What the list says the office still has to do. */
export const missing = (f: FollowUp) => f.issues.some(i => i.needsLink) ? 'Not in the catalog' : f.issues.some(i => i.needsMatch) ? 'Needs an action' : f.status === 'ToReview' && f.actions.some(a => a.needsPrice) ? 'Needs a price' : null;

/** Why it can’t go to the customer yet. */
export const unsendable = (f: FollowUp) => missing(f) ?? (f.actions.some(a => a.needsPicking) ? 'Every estimate line needs picking from the list' : null);

/** An office account's email reads as a name, as the notes from Airtable do. */
export const who = (by: string) => by.includes('@') ? by[0]!.toUpperCase() + by.slice(1, by.indexOf('@')) : by;

// The office's own time, so the server and the browser write the same day
const zone = { timeZone: 'America/New_York' };
export const day = (at: string) => new Date(at).toLocaleDateString('en-US', { ...zone, month: 'short', day: 'numeric' });
/** A date with no time, such as a visit's. */
export const date = (on: string) => day(`${on}T12:00:00Z`);
/** 14:06:00 as 2:06 PM. */
export const clock = (at: string) => new Date(`2000-01-01T${at}Z`).toLocaleTimeString('en-US', { timeZone: 'UTC', hour: 'numeric', minute: '2-digit' });
export const moment = (at: string) => new Date(at).toLocaleString('en-US', { ...zone, month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });
