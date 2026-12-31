import { find, issuesOf, sections, subtypesOf, type About, type Book, type Edit, type Line, type Listed, type Section, type Tool } from './catalog';

/** The row being edited, as it is typed: numbers stay text until they are saved. */
export type DraftLine = { key: string; item: string; quantity: string; price: string; taxed: boolean; listed: Listed | null };
/** A subtype in a type, or an issue in a subtype. Added ones aren't saved yet. */
export type Item = { id: string; name: string; added?: boolean };
export type Draft = { id: string; name: string } & (
  | { kind: 'type'; items: Item[] }
  | { kind: 'subtype'; typeId: string; items: Item[] }
  | { kind: 'issue'; subtypeId: string; needsAction: boolean; detailsId: string | null; actionIds: string[] }
  | { kind: 'action'; tool: Tool; templateId: string | null }
  | { kind: 'template'; lines: DraftLine[] }
  | { kind: 'details'; sections: Section[] });
export type Kind = Draft['kind'];
export type Of<K extends Kind> = Extract<Draft, { kind: K }>;

type Added = Exclude<Kind, 'subtype' | 'issue'>; // those two are added inside a type and a subtype

export type Tab = 'issues' | 'actions' | 'templates' | 'details';
export const tabs: Record<Tab, { name: string; adds: Added }> = {
  issues: { name: 'Issues', adds: 'type' },
  actions: { name: 'Actions', adds: 'action' },
  templates: { name: 'Estimate templates', adds: 'template' },
  details: { name: 'Details templates', adds: 'details' },
};

/** What the buttons call each kind. */
export const called = (kind: Kind) => kind === 'details' ? 'template' : kind;

export const newId = () => crypto.randomUUID();
export const newLine = (): DraftLine => ({ key: newId(), item: '', quantity: '1', price: '', taxed: true, listed: null });
export const typed = (lines: Line[]): DraftLine[] =>
  lines.map(l => ({ key: newId(), item: l.item, taxed: l.taxed, listed: l.listed, quantity: String(l.quantity), price: l.price.toFixed(2) }));
export const read = (lines: DraftLine[]): Line[] =>
  lines.map(l => ({ item: l.item, quantity: Number(l.quantity), price: Number(l.price), taxed: l.taxed, listed: l.listed }));
export const total = (lines: { quantity: number | string; price: number | string }[]) =>
  lines.reduce((sum, l) => sum + (Number(l.quantity) * Number(l.price) || 0), 0);

export const emptySections = (): Section[] => (Object.keys(sections) as About[]).map(about => ({ about, text: '' }));

export function blank(kind: Added): Draft {
  const row = { id: newId(), name: '' };
  if (kind === 'type') return { ...row, kind, items: [] };
  if (kind === 'action') return { ...row, kind, tool: 'CreateEstimate', templateId: null };
  if (kind === 'details') return { ...row, kind, sections: emptySections() };
  return { ...row, kind, lines: [newLine()] };
}

/** The row to show on a tab: the one chosen, or the first. */
export function open(book: Book, tab: Tab, id?: string): Draft | null {
  if (tab === 'issues') {
    const issue = find(book.issues, id), subtype = find(book.subtypes, id), type = find(book.types, id) ?? book.types[0];
    const items = (rows: Item[]) => rows.map(({ id, name }) => ({ id, name }));
    if (issue) return { kind: 'issue', ...issue };
    if (subtype) return { kind: 'subtype', ...subtype, items: items(issuesOf(book, subtype.id)) };
    return type ? { kind: 'type', ...type, items: items(subtypesOf(book, type.id)) } : null;
  }
  if (tab === 'actions') {
    const action = find(book.actions, id) ?? book.actions[0];
    return action ? { kind: 'action', ...action } : null;
  }
  if (tab === 'details') {
    const details = find(book.details, id) ?? book.details[0];
    return details ? { kind: 'details', ...details } : null;
  }
  const template = find(book.templates, id) ?? book.templates[0];
  return template ? {
    kind: 'template', id: template.id, name: template.name,
    lines: typed(template.lines),
  } : null;
}

/** What can't be sent as a number. Every other rule is in src/Domain, and a refused save comes back with why. */
export const unreadable = (draft: Draft) => draft.kind === 'template' ? unreadableLine(draft.lines) : null;

export function unreadableLine(lines: DraftLine[]): string | null {
  for (const { item, quantity, price } of lines) {
    const line = item.trim() || 'a line';
    if (!Number.isInteger(Number(quantity)) || !quantity.trim()) return `The quantity of ${line} must be a whole number.`;
    if (!Number.isFinite(Number(price)) || !price.trim()) return `Enter a price for ${line}, such as 21.99.`;
  }
  return null;
}

const added = (items: Item[]) => items.filter(i => i.added && i.name.trim());
const removed = <T extends Item>(were: T[], items: Item[]) => were.filter(w => !items.some(i => i.id === w.id));

/** The changed rows, in an order the rules allow: matches are gone before an issue stops needing one. */
export function edits(book: Book, draft: Draft, retired: boolean): Edit[] {
  const { id, name } = draft;
  switch (draft.kind) {
    case 'type': {
      const type: Edit = { kind: 'type', id, name, retired };
      return retired ? [type] : [
        type,
        ...removed(subtypesOf(book, id), draft.items).map(s => ({ kind: 'subtype', ...s, retired: true }) as const),
        ...added(draft.items).map(s => ({ kind: 'subtype', id: s.id, typeId: id, name: s.name, retired: false }) as const),
      ];
    }
    case 'subtype': {
      const subtype: Edit = { kind: 'subtype', id, typeId: draft.typeId, name, retired };
      return retired ? [subtype] : [
        subtype,
        ...removed(issuesOf(book, id), draft.items)
          .map(i => ({ kind: 'issue', id: i.id, subtypeId: id, name: i.name, needsAction: i.needsAction, detailsId: i.detailsId, retired: true }) as const),
        ...added(draft.items).map(i => ({ kind: 'issue', id: i.id, subtypeId: id, name: i.name, needsAction: true }) as const),
      ];
    }
    case 'issue': {
      const issue: Edit = { kind: 'issue', id, subtypeId: draft.subtypeId, name, needsAction: draft.needsAction, detailsId: draft.detailsId };
      const matches: Edit = { kind: 'matches', issueId: id, actionIds: draft.actionIds };
      return draft.needsAction ? [issue, matches] : [matches, issue];
    }
    case 'action':
      return [{ kind: 'action', id, name, tool: draft.tool, templateId: draft.templateId, retired }];
    case 'details':
      return [{ kind: 'details', id, name, sections: draft.sections, retired }];
    case 'template':
      return [{
        kind: 'template', id, name, retired,
        lines: read(draft.lines),
      }];
  }
}
