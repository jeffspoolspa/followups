/** What carries an action out. Only the first has an estimate. */
export const tools = { CreateEstimate: 'Create Estimate', CreateQualityControl: 'Create Quality Control', UpdateTaskNotes: 'Update Task Notes', RescheduleVisit: 'Reschedule Visit' };
export type Tool = keyof typeof tools;

/** The catalogs as the API gives them (src/Presentation/Office/CatalogApi.cs). Only what is in use. */
export type Named = { id: string; name: string };
export type Subtype = Named & { typeId: string };
export type Issue = Named & { subtypeId: string; needsAction: boolean; detailsId: string | null; actionIds: string[] };
/** What the customer can open on their page, in the order they read it. */
export type Details = Named & { sections: Section[] };
/** The text has formatting, read and written by rich-text.ts. */
export type Section = { about: About; text: string };
export type About = keyof typeof sections;
export type Action = Named & { tool: Tool; templateId: string | null };
export type Line = { item: string; quantity: number; price: number; taxed: boolean; listed: Listed | null };
/** Which item a line was picked as, in the system that makes the work order. Only passed along. */
export type Listed = { system: string; kind: string; id: string };
export type ListedItem = { link: Listed; name: string; code: string; price: number | null; taxed: boolean };
export type Template = Named & { lines: Line[] };
export type Book = { version: number; types: Named[]; subtypes: Subtype[]; issues: Issue[]; actions: Action[]; templates: Template[]; details: Details[] };

/** One changed row. */
export type Edit =
  | { kind: 'type'; retired: boolean } & Named
  | { kind: 'subtype'; retired: boolean } & Subtype
  | { kind: 'issue'; subtypeId: string; needsAction: boolean; detailsId?: string | null; retired?: boolean } & Named
  | { kind: 'action'; retired: boolean } & Action
  | { kind: 'template'; retired: boolean } & Template
  | { kind: 'details'; retired: boolean } & Details
  | { kind: 'matches'; issueId: string; actionIds: string[] };

/** The sections a details template can have, by their titles on the customer’s page. */
export const sections = { WhyItMatters: 'Why it matters', WhatsIncluded: 'What’s included', WhySeparate: 'Why it’s a separate service', HowOften: 'How often' };

export const find = <T extends Named>(rows: T[], id: string | null | undefined) => rows.find(r => r.id === id);
export const subtypesOf = (book: Book, typeId: string) => book.subtypes.filter(s => s.typeId === typeId);
export const issuesOf = (book: Book, subtypeId: string) => book.issues.filter(i => i.subtypeId === subtypeId);
export const within = (book: Book, issue: Issue) => `${find(book.subtypes, issue.subtypeId)?.name}: ${issue.name}`;
/** The issues that show this details template. */
export const usersOf = (book: Book, detailsId: string) => book.issues.filter(i => i.detailsId === detailsId);
export const money = (n: number) => n.toLocaleString('en-US', { style: 'currency', currency: 'USD' });
