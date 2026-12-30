/** The catalogs as the API gives them (src/Presentation/Office/CatalogApi.cs). Only what is in use. */
export type Named = { id: string; name: string };
export type Subtype = Named & { typeId: string };
export type Issue = Named & { subtypeId: string; needsAction: boolean; actionIds: string[] };
export type Action = Named & { needsEstimate: boolean; templateId: string | null };
export type Line = { item: string; quantity: number; price: number; taxed: boolean; listed: Listed | null };
/** Which item a line was picked as, in the system that makes the work order. Only passed along. */
export type Listed = { system: string; kind: string; id: string };
export type ListedItem = { link: Listed; name: string; code: string; price: number | null; taxed: boolean };
export type Template = Named & { lines: Line[] };
export type Book = { version: number; types: Named[]; subtypes: Subtype[]; issues: Issue[]; actions: Action[]; templates: Template[] };

/** One changed row. */
export type Edit =
  | { kind: 'type'; retired: boolean } & Named
  | { kind: 'subtype'; retired: boolean } & Subtype
  | { kind: 'issue'; subtypeId: string; needsAction: boolean; retired?: boolean } & Named
  | { kind: 'action'; retired: boolean } & Action
  | { kind: 'template'; retired: boolean } & Template
  | { kind: 'matches'; issueId: string; actionIds: string[] };

export const find = <T extends Named>(rows: T[], id: string | null | undefined) => rows.find(r => r.id === id);
export const subtypesOf = (book: Book, typeId: string) => book.subtypes.filter(s => s.typeId === typeId);
export const issuesOf = (book: Book, subtypeId: string) => book.issues.filter(i => i.subtypeId === subtypeId);
/** The issues an action is matched to, each with its subtype. */
export const fixedBy = (book: Book, actionId: string) => book.issues.filter(i => i.actionIds.includes(actionId))
  .map(i => ({ id: i.id, label: `${find(book.subtypes, i.subtypeId)?.name}: ${i.name}` }));
export const money = (n: number) => n.toLocaleString('en-US', { style: 'currency', currency: 'USD' });
