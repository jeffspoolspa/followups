import type { Line, Named } from './catalog';

/** Follow-ups as the API gives them (src/Presentation/Office/FollowUpApi.cs). */
export type Status = 'ToReview' | 'WaitingOnCustomer' | 'InProgress' | 'Resolved';
export type Issue = Named & {
  catalogIssueId: string; subtype: string; note: string; photos: string[]; status: Status; resolution: keyof typeof resolutions | null; actionId: string | null;
  needsMatch: boolean; canReopen: boolean;
};
export type Action = Named & { lines: Line[] | null; total: number | null; needsPrice: boolean; needsPicking: boolean };
export type FollowUp = {
  id: string; version: number; customer: Named; visit: Visit | null; technician: string | null; equipmentOff: boolean; status: Status; submittedAt: string;
  issues: Issue[]; actions: Action[]; notes: { id: string; at: string; by: string; text: string }[];
  timeline: { id: string; at: string; by: string; said: string }[];
};

export type New = { customerId: string; customerName: string; equipmentOff: boolean; issues: { catalogIssueId: string; note: string }[] };

/** One thing the office does to a follow-up. */
export type Change =
  | { kind: 'correct'; issueId: string; catalogIssueId: string }
  | { kind: 'dismiss' | 'reopen'; issueId: string }
  | { kind: 'estimate'; actionId: string; lines: Line[] }
  | { kind: 'split'; issueIds: string[] }
  | { kind: 'note'; text: string }
  | { kind: 'visit'; visitId: string };

export type Visit = { id: string; date: string; technician: string };
export type FoundVisit = Visit & { work: string };

/** What the technician recorded on one pool or spa, read live from ION (src/Application/Ports/IVisits.cs). */
export type VisitLog = {
  body: string; technician: string; in: string | null; out: string | null; notDone: string | null; note: string | null;
  readings: { label: string; value: string }[]; chemicals: { name: string; quantity: number }[]; photos: { url: string; thumbnail: string }[];
};

/** What the customer would be sent (src/Application/FollowUps/PreviewFollowUp.cs). */
export type Item = { actionId: string; name: string; reported: string; nextStep: string; price: number | null; taxed: boolean };
export type Notice = { accountId: string; visitDate: string; technician: string | null; groups: { type: string; items: Item[] }[] };
export type Preview = { email: { subject: string; html: string }; page: Notice };

export const stages: Record<Status, string> = { ToReview: 'To review', WaitingOnCustomer: 'Waiting on customer', InProgress: 'In progress', Resolved: 'Resolved' };
export const resolutions = {
  Fixed: 'Fixed', CustomerHandling: 'Customer is handling it', NoActionNeeded: 'No action needed', NotAnIssue: 'Not an issue', ClosedByOffice: 'Closed by the office',
};

/** What the office has to do before it can go to the customer. */
export const missing = (f: FollowUp) => f.issues.some(i => i.needsMatch) ? 'Needs an action' : f.status === 'ToReview' && f.actions.some(a => a.needsPrice) ? 'Needs a price' : null;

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
