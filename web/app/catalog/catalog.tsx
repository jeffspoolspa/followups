'use client';
import { useEffect, useState, useTransition } from 'react';
import { signOut } from '@/app/sign-in/actions';
import { Button, Working } from '@/app/button';
import { Pages } from '@/app/pages';
import type { Book } from '@/lib/catalog';
import { blank, called, edits, open, tabs, unreadable, type Draft, type Tab } from '@/lib/draft';
import { save } from './actions';
import { Fields } from './fields';
import { List } from './list';

/** Shows the catalogs, and sends what one press of Save changed. */
export function Catalog({ start, startTab }: { start: Book; startTab: Tab }) {
  const [book, setBook] = useState(start);
  const [tab, setTab] = useState(startTab);
  const [chosen, setChosen] = useState<Partial<Record<Tab, string>>>({});
  const [draft, setDraft] = useState(() => open(start, startTab));
  const [state, setState] = useState<'saved' | 'changed' | 'new'>('saved');
  const [said, setSaid] = useState<{ text: string; bad?: boolean }>();
  const [search, setSearch] = useState('');
  const [editing, setEditing] = useState(false); // on a phone, the list and the editor take turns
  const [saving, startSaving] = useTransition();
  const dirty = state === 'changed';

  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    addEventListener('beforeunload', warn);
    return () => removeEventListener('beforeunload', warn);
  }, [dirty]);

  const mayLeave = () => !saving && (!dirty || confirm('Leave without saving your changes?'));

  function show(to: Tab, id = chosen[to], from = book) {
    const next = open(from, to, id);
    setDraft(next);
    setChosen({ ...chosen, [to]: next?.id });
    setState('saved');
    setSaid(undefined);
    if (to === tab) return;
    setTab(to);
    setSearch('');
    history.replaceState(null, '', `/catalog?tab=${to}`);
  }

  function add() {
    if (!mayLeave()) return;
    setDraft(blank(tabs[tab].adds));
    setState('new');
    setSaid(undefined);
    setEditing(true);
  }

  function change(to: Draft) {
    if (saving) return;
    setDraft(to);
    if (state === 'saved') setState('changed');
    setSaid(undefined);
  }

  function send(row: Draft, retired: boolean) {
    const problem = retired ? null : unreadable(row);
    if (problem) return setSaid({ text: problem, bad: true });
    startSaving(async () => {
      const answer = await save(book.version, edits(book, row, retired))
        .catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
      if ('problem' in answer) return setSaid({ text: answer.problem, bad: true });
      setBook(answer.got);
      show(tab, retired ? undefined : row.id, answer.got);
      setSaid({ text: retired ? 'Retired' : 'Saved' });
      if (retired) setEditing(false);
    });
  }

  function retire() {
    // Sends the row as it was saved, not what was typed since
    const saved = draft && open(book, tab, draft.id);
    if (!saved || !mayLeave()) return;
    setDraft(saved);
    setState('saved');
    send(saved, true);
  }

  const inUse = draft?.kind === 'template' && book.actions.some(a => a.templateId === draft.id) || draft?.kind === 'details' && book.issues.some(i => i.detailsId === draft.id);
  return <Working value={saving}>
    <header>
      <Pages on="catalog" mayLeave={mayLeave} />
      <nav aria-label="Catalog">{(Object.keys(tabs) as Tab[]).map(t =>
        <button key={t} aria-current={t === tab ? 'page' : undefined} onClick={() => { if (mayLeave()) { show(t); setEditing(false); } }}>{tabs[t].name}</button>)}</nav>
      <div className="end">
        <input id="find" type="search" aria-label="Search" placeholder="Search" value={search} onChange={e => setSearch(e.target.value)} />
        <button className="pill white" onClick={add}>New {called(tabs[tab].adds)}</button>
        <form action={signOut} onSubmit={e => { if (!mayLeave()) e.preventDefault(); }}><Button className="pill">Sign out</Button></form>
      </div>
    </header>
    <main className={editing ? 'open' : ''} aria-busy={saving}>
      <List book={book} tab={tab} chosen={state === 'new' ? undefined : draft?.id} search={search} choose={id => { if (mayLeave()) { show(tab, id); setEditing(true); } }} />
      {draft ? <section className="panel" id="edit">
        <button className="back" onClick={() => setEditing(false)}>Back</button>
        <input key={draft.id} className="name" aria-label="Name" placeholder="Name" autoFocus={state === 'new'} value={draft.name} onChange={e => change({ ...draft, name: e.target.value })} />
        <Fields key={`fields ${draft.id}`} isNew={state === 'new'} book={book} draft={draft} change={change} go={(to, id) => { if (mayLeave()) show(to, id); }} />
        <div className="foot">
          <Button className="pill dark" disabled={state === 'saved'} onClick={() => send(draft, false)}>Save {called(draft.kind)}</Button>
          <span id="said" role="status" className={said?.bad ? 'bad' : ''}>{said?.text}</span>
          {state !== 'new' && draft.kind !== 'issue' && !inUse && <Button className="pill quiet" onClick={retire}>Retire</Button>}
        </div>
      </section> : <span id="said" role="status">{said?.text}</span>}
    </main>
  </Working>;
}
