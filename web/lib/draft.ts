import { find, issuesOf, type Book, type Edit } from './catalog';

/** The row being edited, as it is typed: numbers stay text until they are saved. */
export type DraftLine = { key: string; item: string; quantity: string; price: string; taxed: boolean };
export type Draft = { id: string; name: string } & (
  | { kind: 'subtype'; type: string; items: { id: string; name: string; added?: boolean }[] }
  | { kind: 'issue'; subtypeId: string; needsAction: boolean; actionIds: string[] }
  | { kind: 'action'; needsEstimate: boolean; templateId: string | null }
  | { kind: 'template'; lines: DraftLine[] });
export type Kind = Draft['kind'];
export type Of<K extends Kind> = Extract<Draft, { kind: K }>;

export type Tab = 'issues' | 'actions' | 'templates';
export const tabs: Record<Tab, { name: string; adds: Exclude<Kind, 'issue'> }> = {
  issues: { name: 'Issues', adds: 'subtype' },
  actions: { name: 'Actions', adds: 'action' },
  templates: { name: 'Estimate templates', adds: 'template' },
};

export const newId = () => crypto.randomUUID();
export const newLine = (): DraftLine => ({ key: newId(), item: '', quantity: '1', price: '', taxed: true });
export const total = (lines: { quantity: number | string; price: number | string }[]) =>
  lines.reduce((sum, l) => sum + (Number(l.quantity) * Number(l.price) || 0), 0);

export function blank(kind: Exclude<Kind, 'issue'>): Draft {
  const row = { id: newId(), name: '' };
  if (kind === 'subtype') return { ...row, kind, type: '', items: [{ id: newId(), name: '', added: true }] };
  if (kind === 'action') return { ...row, kind, needsEstimate: true, templateId: null };
  return { ...row, kind, lines: [newLine()] };
}

/** The row to show on a tab: the one chosen, or the first. */
export function open(book: Book, tab: Tab, id?: string): Draft | null {
  if (tab === 'issues') {
    const subtype = find(book.subtypes, id), issue = find(book.issues, id) ?? book.issues[0];
    const shown = subtype ?? (issue ? undefined : book.subtypes[0]);
    if (shown) return {
      kind: 'subtype', id: shown.id, name: shown.name, type: find(book.types, shown.typeId)?.name ?? '',
      items: issuesOf(book, shown.id).map(({ id, name }) => ({ id, name })),
    };
    return issue ? { kind: 'issue', ...issue } : null;
  }
  if (tab === 'actions') {
    const action = find(book.actions, id) ?? book.actions[0];
    return action ? { kind: 'action', ...action } : null;
  }
  const template = find(book.templates, id) ?? book.templates[0];
  return template ? {
    kind: 'template', id: template.id, name: template.name,
    lines: template.lines.map(l => ({ key: newId(), item: l.item, taxed: l.taxed, quantity: String(l.quantity), price: l.price.toFixed(2) })),
  } : null;
}

/** What can't be sent as a number. Every other rule is in src/Domain, and a refused save comes back with why. */
export function unreadable(draft: Draft): string | null {
  if (draft.kind !== 'template') return null;
  for (const { item, quantity, price } of draft.lines) {
    const line = item.trim() || 'a line';
    if (!Number.isInteger(Number(quantity)) || !quantity.trim()) return `The quantity of ${line} must be a whole number.`;
    if (!Number.isFinite(Number(price)) || !price.trim()) return `Enter a price for ${line}, such as 21.99.`;
  }
  return null;
}

/** The changed rows, in an order the rules allow: a type before its subtype, and matches gone before an issue stops needing one. */
export function edits(book: Book, draft: Draft, retired: boolean): Edit[] {
  const { id, name } = draft;
  switch (draft.kind) {
    case 'subtype': {
      const type = draft.type.trim(), known = book.types.find(t => t.name.toLowerCase() === type.toLowerCase());
      const typeId = known?.id ?? newId(), kept = new Set(draft.items.map(i => i.id));
      const subtype: Edit = { kind: 'subtype', id, typeId, name, retired };
      if (retired) return [subtype];
      return [
        ...(known ? [] : [{ kind: 'type', id: typeId, name: type } as const]),
        subtype,
        ...issuesOf(book, id).filter(i => !kept.has(i.id))
          .map(i => ({ kind: 'issue', id: i.id, subtypeId: id, name: i.name, needsAction: i.needsAction, retired: true }) as const),
        ...draft.items.filter(i => i.added && i.name.trim())
          .map(i => ({ kind: 'issue', id: i.id, subtypeId: id, name: i.name, needsAction: true }) as const),
      ];
    }
    case 'issue': {
      const issue: Edit = { kind: 'issue', id, subtypeId: draft.subtypeId, name, needsAction: draft.needsAction };
      const matches: Edit = { kind: 'matches', issueId: id, actionIds: draft.actionIds };
      return draft.needsAction ? [issue, matches] : [matches, issue];
    }
    case 'action':
      return [{ kind: 'action', id, name, needsEstimate: draft.needsEstimate, templateId: draft.templateId, retired }];
    case 'template':
      return [{
        kind: 'template', id, name, retired,
        lines: draft.lines.map(l => ({ item: l.item, quantity: Number(l.quantity), price: Number(l.price), taxed: l.taxed })),
      }];
  }
}
