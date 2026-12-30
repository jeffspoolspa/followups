import { find, fixedBy, issuesOf, subtypesOf, money, type Book, type Named } from '@/lib/catalog';
import { total, type Tab } from '@/lib/draft';

export function List({ book, tab, chosen, search, choose }: { book: Book; tab: Tab; chosen?: string; search: string; choose: (id: string) => void }) {
  const q = search.trim().toLowerCase(), hit = (text: string) => text.toLowerCase().includes(q);
  const row = (r: Named, side = '', look = '', bad = false) => (
    <button key={r.id} className={`row ${look}`} aria-pressed={r.id === chosen} onClick={() => choose(r.id)}><b>{r.name}</b><span className={bad ? 'bad' : ''}>{side}</span></button>);
  /** An action, with the issues it fixes. */
  const action = (a: Book['actions'][number], fixes: string[]) => (
    <button key={a.id} className="row tall" aria-pressed={a.id === chosen} onClick={() => choose(a.id)}>
      <span className="top"><b>{a.name}</b><span>{find(book.templates, a.templateId)?.name}</span></span>
      {fixes.length > 0 && <span className="fixes">{fixes.map(f => <span key={f}>{f}</span>)}</span>}
    </button>);

  const rows = tab === 'issues'
    ? book.types.flatMap(t => {
        const inside = subtypesOf(book, t.id).flatMap(s => {
          const issues = issuesOf(book, s.id).filter(i => hit(`${t.name} ${s.name} ${i.name}`));
          if (!issues.length && !hit(`${t.name} ${s.name}`)) return [];
          return [row(s, 'Edit', 'group'), ...issues.map(i => {
            const action = find(book.actions, i.actionIds[0]);
            return row(i, !i.needsAction ? 'No action needed' : action?.name ?? 'Needs an action', '', i.needsAction && !action);
          })];
        });
        return inside.length || hit(t.name) ? [row(t, 'Edit', 'type'), ...inside] : [];
      })
    : tab === 'actions' ? book.actions.map(a => ({ a, fixes: fixedBy(book, a.id).map(i => i.label) })).filter(({ a, fixes }) => hit([a.name, ...fixes].join(' '))).map(({ a, fixes }) => action(a, fixes))
    : book.templates.filter(t => hit(t.name)).map(t => row(t, money(total(t.lines))));

  return <section className="panel" id="list">
    <div className="gap" />
    {rows.length ? rows : <p className="none">{q ? 'Nothing matches.' : 'Nothing here yet.'}</p>}
  </section>;
}
