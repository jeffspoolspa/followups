import { find, issuesOf, money, type Book, type Named } from '@/lib/catalog';
import { total, type Tab } from '@/lib/draft';

export function List({ book, tab, chosen, search, choose }: { book: Book; tab: Tab; chosen?: string; search: string; choose: (id: string) => void }) {
  const q = search.trim().toLowerCase(), hit = (text: string) => text.toLowerCase().includes(q);
  const row = (r: Named, side = '', look = '', bad = false) => (
    <button key={r.id} className={`row ${look}`} aria-pressed={r.id === chosen} onClick={() => choose(r.id)}><b>{r.name}</b><span className={bad ? 'bad' : ''}>{side}</span></button>);

  const rows = tab === 'issues'
    ? book.subtypes.flatMap(s => {
        const issues = issuesOf(book, s.id).filter(i => hit(`${s.name} ${i.name}`));
        if (!issues.length && !hit(s.name)) return [];
        return [row(s, 'Edit', 'group'), ...issues.map(i => {
          const action = find(book.actions, i.actionIds[0]);
          return row(i, !i.needsAction ? 'No action needed' : action?.name ?? 'Needs an action', '', i.needsAction && !action);
        })];
      })
    : tab === 'actions' ? book.actions.filter(a => hit(a.name)).map(a => row(a, find(book.templates, a.templateId)?.name))
    : book.templates.filter(t => hit(t.name)).map(t => row(t, money(total(t.lines))));

  return <section className="panel" id="list">
    {tab !== 'issues' && <div className="gap" />}
    {rows.length ? rows : <p className="none">{q ? 'Nothing matches.' : 'Nothing here yet.'}</p>}
  </section>;
}
