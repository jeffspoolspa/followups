import type { Line, Named, Section, Tool } from './catalog';

/** Follow-ups as the API gives them (src/Presentation/Office/FollowUpApi.cs). */
export type Status = 'ToReview' | 'WaitingOnCustomer' | 'InProgress' | 'Resolved';
export type Issue = Named & {
  catalogIssueId: string | null; within: string | null; typeId: string | null; subtypeId: string | null; note: string; photos: string[]; status: Status; resolution: keyof typeof resolutions | null; actionId: string | null;
  needsLink: boolean; needsMatch: boolean; canReopen: boolean; internal: boolean; visited: boolean;
};
export type Action = Named & { tool: Tool; lines: Line[] | null; total: number | null; needsPrice: boolean; needsPicking: boolean; outcome: { approved: boolean; at: string; by: string; byPhone: boolean } | null;
  order: string | null; sentThere: string | null; possible: number; canUnlink: boolean; beingMade: boolean; notMade: string | null;
  /** What it was started with, by its tool. */
  started: { date: string; technician: string; check: string } | { date: string; technician: string; from: { date: string; technician: string } } | { was: string; note: string } | null };
/** An estimate or work order in ION, read live. `possible` ones were found by the check and wait for an answer. */
export type WorkOrder = { id: string; date: string; stage: 'Estimate' | 'Scheduled' | 'Done'; work: string; about: string; total: number; sent: string | null; lines: string[]; possible: boolean };
export type FollowUp = {
  id: string; version: number; customer: Named; visit: Visit | null; technician: string | null; equipmentOff: boolean; status: Status; submittedAt: string;
  /** Where it went. Null until it is sent. */
  sentTo: { email: string | null; phone: string | null } | null; replied: boolean;
  issues: Issue[]; actions: Action[]; readOut: string; notes: { id: string; at: string; by: string; text: string }[];
  timeline: { id: string; at: string; by: string; said: string; logOf: string | null }[];
};

export type New = { customerId: string; customerName: string; equipmentOff: boolean; issues: { catalogIssueId: string; note: string }[] };

/** A new issue for the catalog. A type or subtype with no id is new too. */
export type NewIssue = { type: { id: string | null; name: string }; subtype: { id: string | null; name: string }; issue: string };

/** One thing the office does to a follow-up. */
export type Change =
  | { kind: 'correct'; issueId: string; catalogIssueId: string }
  | { kind: 'add'; issueId: string; made: NewIssue }
  | { kind: 'dismiss' | 'reopen' | 'done'; issueId: string }
  | { kind: 'skip' | 'internal'; issueIds: string[] }
  | { kind: 'start'; actionId: string; date: string; technicianId: string; check: string }
  | { kind: 'tasknote'; actionId: string; taskId: string; was: string; note: string }
  | { kind: 'move'; actionId: string; visitId: string; date: string; technicianId: string }
  | { kind: 'estimate'; actionId: string; lines: Line[] }
  | { kind: 'split'; issueIds: string[] }
  | { kind: 'note'; text: string }
  | { kind: 'visit'; visitId: string }
  | { kind: 'send'; to: string | null; phone: string | null }
  | { kind: 'order'; actionId: string; orderId: string }
  | { kind: 'nomatch' | 'unlink' | 'addorder'; actionId: string }
  | { kind: 'phoned'; actionId: string; approved: boolean };

/** One text, email or call since the follow-up was sent, read live. A call's text is its summary, if it has one.
 * Only the email the follow-up went out as has html, to show it as the customer got it. */
export type Said = {
  id: string; way: 'Text' | 'Email' | 'Call'; at: string; fromCustomer: boolean; text: string | null; subject: string | null; html: string | null; went: 'Taken' | 'Refused' | 'Unsure' | null;
  call: { how: 'Answered' | 'Missed' | 'Voicemail'; seconds: number | null } | null;
};
/** `upTo` goes back, for the ways that were shown, to say they were seen. `new` are the ways with a reply nobody has seen. */
export type Talk = { messages: Said[]; unread: Said['way'][]; cut: boolean; upTo: Partial<Record<Said['way'], string>>; new: Said['way'][] };
/** A message being written. The id stays the same when the very same message is sent again. */
export type Draft = { id: string; byEmail: boolean; text: string };

/** Emails show by themselves, and calls show with the texts. */
export const isEmail = (way: Said['way']) => way === 'Email';

/** The way the customer last wrote, or by text if the follow-up went to a phone. */
export const firstWay = (f: FollowUp, talk?: Talk) => {
  const { email, phone } = f.sentTo!, last = talk?.messages.findLast(m => m.fromCustomer && m.way !== 'Call')?.way;
  return !phone || (!!email && last === 'Email');
};

const lasted = (seconds: number | null) => !seconds ? '' : seconds < 60 ? `, ${seconds} sec` : `, ${Math.round(seconds / 60)} min`;
/** A call in the office's words. */
export const spoken = ({ call, fromCustomer }: Said) => {
  const { how, seconds } = call!;
  if (how === 'Missed') return fromCustomer ? 'Missed call' : 'We called, no answer';
  if (how === 'Voicemail') return (fromCustomer ? 'Voicemail' : 'We called, voicemail') + lasted(seconds);
  return (fromCustomer ? 'They called' : 'We called') + lasted(seconds);
};

export type Visit = { id: string; date: string; technician: string };
export type FoundVisit = Visit & { work: string };
/** One of the customer’s current tasks in ION, with its whole note. */
export type Task = { id: string; work: string; repeats: string; technician: string; note: string };

/** What the technician recorded on one pool or spa, read live from ION (src/Application/Ports/IVisits.cs). */
export type VisitLog = {
  body: string; technician: string; in: string | null; out: string | null; notDone: string | null; note: string | null;
  readings: { label: string; value: string }[]; chemicals: { name: string; quantity: number }[]; photos: { url: string; thumbnail: string }[];
};

/** What the customer reads (src/Presentation/Customers/CustomerApi.cs). An item has an answer once they have given it. */
export type Item = { actionId: string; name: string; reported: string; nextStep: string; price: number | null; taxed: boolean; answer: 'Approved' | 'Denied' | null; details: { issues: string; says: Section[] }[] };
export type Notice = { accountId: string; visitDate: string; technician: string | null; handlingOne: string; handlingMany: string; groups: { type: string; items: Item[] }[] };
/** `to` and `phone` are the email address and phone number on file, if they could be looked up. */
export type Preview = { email: { subject: string; html: string }; text: string; page: Notice; to: string | null; phone: string | null };

export const stages: Record<Status, string> = { ToReview: 'To review', WaitingOnCustomer: 'Waiting on customer', InProgress: 'In progress', Resolved: 'Resolved' };
export const resolutions = {
  Fixed: 'Fixed', CustomerHandling: 'Customer is handling it', NoActionNeeded: 'No action needed', NotAnIssue: 'Not an issue', Skipped: 'Skipped',
};

/** An issue in its subtype. One the catalog lacks is in as much of it as the technician picked. */
export const called = (i: Issue) => i.within ? `${i.within}: ${i.name}` : i.name;

/** What would go to the customer: not what the office skipped or handles itself. */
const toSend = (f: FollowUp) => f.actions.filter(a => f.issues.some(i => i.actionId === a.id && i.status === 'ToReview'));

/** What the list says the office still has to do. */
export const missing = (f: FollowUp) => f.issues.some(i => i.needsLink) ? 'Not in the catalog' : f.issues.some(i => i.needsMatch) ? 'Needs an action' : toSend(f).some(a => a.needsPrice) ? 'Needs a price'
  : toSend(f).some(a => !a.lines) ? 'Needs starting' : toSend(f).some(a => a.possible > 0) ? 'Possible match in ION' : null;

/** Why it can’t go to the customer yet. */
export const unsendable = (f: FollowUp) => missing(f) ?? (toSend(f).some(a => a.needsPicking) ? 'Every estimate line needs picking from the list'
  : toSend(f).some(a => a.beingMade) ? 'An estimate is being added to ION' : null);

/** An office account's email reads as a name, as the notes from Airtable do. */
export const who = (by: string) => by.includes('@') ? by[0]!.toUpperCase() + by.slice(1, by.indexOf('@')) : by;

// The office's own time, so the server and the browser write the same day
const zone = { timeZone: 'America/New_York' };
export const day = (at: string) => new Date(at).toLocaleDateString('en-US', { ...zone, month: 'short', day: 'numeric' });
/** A date with no time, such as a visit's. */
export const date = (on: string) => day(`${on}T12:00:00Z`);
/** 14:06:00 as 2:06 PM. */
export const clock = (at: string) => new Date(`2000-01-01T${at}Z`).toLocaleTimeString('en-US', { timeZone: 'UTC', hour: 'numeric', minute: '2-digit' });
/** Today where the office is, or some days after, as 2026-12-30. */
export const officeDay = (after = 0) => new Date(Date.now() + after * 86_400_000).toLocaleDateString('en-CA', zone);
export const moment = (at: string) => new Date(at).toLocaleString('en-US', { ...zone, month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });
