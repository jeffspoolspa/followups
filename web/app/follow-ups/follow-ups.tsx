'use client';
import { useEffect, useRef, useState, useTransition } from 'react';
import { Pages } from '@/app/pages';
import { signOut } from '@/app/sign-in/actions';
import type { Answer } from '@/lib/api';
import type { Book } from '@/lib/catalog';
import { day, missing, stages, type FollowUp, type Status } from '@/lib/follow-ups';
import { add, change, reload } from './actions';
import { Detail } from './detail';
import { NewFollowUp } from './new-follow-up';

const line = (f: FollowUp) => f.issues.map(i => `${i.subtype}: ${i.name}`).join(', ');

export function FollowUps({ start, startResolved, startBoard, book }: { start: FollowUp[]; startResolved: boolean; startBoard: boolean; book: Book }) {
  const [list, setList] = useState(start);
  const [resolved, setResolved] = useState(startResolved);
  const [board, setBoard] = useState(startBoard);
  const [chosen, setChosen] = useState<string | 'new'>();
  const [search, setSearch] = useState('');
  const [said, setSaid] = useState<string>();
  const [typing, setTyping] = useState(false);
  const [busy, startBusy] = useTransition();
  const over = useRef<HTMLDialogElement>(null);

  const onBoard = board && !resolved;   // what is resolved is always a list
  const shown = list.filter(f => f.customer.name.toLowerCase().includes(search.trim().toLowerCase()));
  // The list always has one open beside it. The board opens one over itself.
  const at = chosen === 'new' ? undefined : shown.find(f => f.id === chosen) ?? (onBoard ? undefined : shown[0]);
  const opened = chosen !== undefined, overBoard = onBoard && (chosen === 'new' || !!at);

  useEffect(() => {
    if (overBoard && !over.current?.open) over.current?.showModal();
    if (!overBoard) over.current?.close();
  }, [overBoard]);
  useEffect(() => {
    if (!typing) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    addEventListener('beforeunload', warn);
    return () => removeEventListener('beforeunload', warn);
  }, [typing]);

  const mayLeave = () => !busy && (!typing || confirm('Leave without saving your changes?'));
  function show(id?: string) {
    if (!mayLeave()) return;
    setChosen(id);
    setSaid(undefined);
    setTyping(false);
  }

  function run<T>(ask: () => Promise<Answer<T>>, then: (got: T) => void) {
    startBusy(async () => {
      const answer = await ask().catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
      if ('problem' in answer) return setSaid(answer.problem);
      setSaid(undefined);
      setTyping(false);
      then(answer.got);
    });
  }
  const next = ({ id, list }: { id: string; list: FollowUp[] }) => { setList(list); setChosen(id); };

  function look(to: { resolved?: boolean; board?: boolean }) {
    if (!mayLeave()) return;
    const now = { resolved, board, ...to };
    const put = () => {
      setResolved(now.resolved);
      setBoard(now.board);
      setChosen(undefined);
      setTyping(false);
      const query = [now.resolved && 'show=resolved', now.board && 'view=board'].filter(Boolean).join('&');
      history.replaceState(null, '', `/follow-ups${query && `?${query}`}`);
    };
    if (now.resolved === resolved) return put();
    run(() => reload(now.resolved), got => { setList(got); put(); });
  }

  const flags = (f: FollowUp) => [f.equipmentOff && 'Equipment off', missing(f)].filter(Boolean).map(flag => <span key={String(flag)} className="bad">{flag}</span>);
  const groups = (Object.keys(stages) as Status[]).filter(s => (s === 'Resolved') === resolved).map(s => ({ stage: s, rows: shown.filter(f => f.status === s) }));
  const none = <p className="none">{search ? 'No customer matches.' : resolved ? 'Nothing resolved yet.' : 'No open follow-ups.'}</p>;

  const panel = chosen === 'new'
    ? <NewFollowUp book={book} busy={busy} said={said} typed={() => setTyping(true)} back={() => show()}
        send={added => run(() => add(added), got => { setResolved(false); next(got); })} />
    : at && <section className="panel" id="edit" aria-label="Follow-up">
        <Detail key={`${at.id} ${at.version}`} followUp={at} book={book} busy={busy} said={said} typing={setTyping} close={() => show()} closeName={onBoard ? 'Close' : 'Back'}
          send={what => run(() => change(at.id, at.version, what, resolved), next)} />
      </section>;

  return <>
    <header>
      <Pages on="follow-ups" mayLeave={mayLeave} />
      <nav aria-label="Follow-ups">
        <button aria-current={resolved ? undefined : 'page'} onClick={() => look({ resolved: false })}>Open</button>
        <button aria-current={resolved ? 'page' : undefined} onClick={() => look({ resolved: true })}>Resolved</button>
      </nav>
      <div className="end">
        <input id="find" type="search" aria-label="Search customers" placeholder="Search customers" value={search} onChange={e => setSearch(e.target.value)} />
        {!resolved && <div className="views" role="group" aria-label="View">
          <button aria-pressed={!board} onClick={() => look({ board: false })}>List</button>
          <button aria-pressed={board} onClick={() => look({ board: true })}>Board</button>
        </div>}
        <button className="pill white" onClick={() => show('new')}>New follow-up</button>
        <form action={signOut} onSubmit={e => { if (!mayLeave()) e.preventDefault(); }}><button className="pill">Sign out</button></form>
      </div>
    </header>
    {onBoard ? <>
      <div className="board">{groups.map(g => <section key={g.stage}><h2>{stages[g.stage]}</h2>{g.rows.map(f => (
        <button key={f.id} className="tile" onClick={() => show(f.id)}><span className="top"><b>{f.customer.name}</b><span className="when">{day(f.submittedAt)}</span></span><span>{line(f)}</span>{flags(f)}</button>))}</section>)}</div>
      <dialog ref={over} aria-label="Follow-up" onCancel={e => { e.preventDefault(); show(); }} onClick={e => { if (e.target === over.current) show(); }}>{panel}</dialog>
    </> : <main className={opened ? 'open' : ''}>
      <section className="panel" id="list">{shown.length ? groups.filter(g => g.rows.length).map(g => <div key={g.stage}>
        {resolved ? <div className="gap" /> : <h2>{stages[g.stage]}</h2>}
        {g.rows.map(f => <button key={f.id} className="row tall" aria-pressed={f === at} onClick={() => show(f.id)}>
          <span className="top"><b>{f.customer.name}</b><span className="when">{day(f.submittedAt)}</span></span><span className="line">{line(f)}</span>{flags(f)}</button>)}
      </div>) : <><div className="gap" />{none}</>}</section>
      {panel}
    </main>}
  </>;
}
