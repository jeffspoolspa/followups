'use client';
import { useEffect, useRef, useState, useTransition } from 'react';
import { Button, Working } from '@/app/button';
import { Pages } from '@/app/pages';
import { signOut } from '@/app/sign-in/actions';
import type { Answer } from '@/lib/api';
import type { Book } from '@/lib/catalog';
import { called, day, missing, stages, type Draft, type FollowUp, type Status } from '@/lib/follow-ups';
import { add, change, message, reload, saw } from './actions';
import { Detail } from './detail';
import { NewFollowUp } from './new-follow-up';

const line = (f: FollowUp) => f.issues.map(called).join(', ');

export function FollowUps({ start, startResolved, startBoard, startStage, book: startBook }: { start: FollowUp[]; startResolved: boolean; startBoard: boolean; startStage: Status; book: Book }) {
  const [list, setList] = useState(start);
  const [book, setBook] = useState(startBook);
  const [resolved, setResolved] = useState(startResolved);
  const [board, setBoard] = useState(startBoard);
  const [stage, setStage] = useState(startStage);   // the list shows one stage at a time
  const [chosen, setChosen] = useState<string | 'new'>();
  const [search, setSearch] = useState('');
  const [said, setSaid] = useState<string>();
  const [typing, setTyping] = useState(false);
  const [notes, setNotes] = useState<Record<string, string>>({});   // being written, by follow-up
  const [drafts, setDrafts] = useState<Record<string, Draft>>({});   // the messages, the same way
  const [busy, startBusy] = useTransition();
  const over = useRef<HTMLDialogElement>(null);

  const onBoard = board && !resolved;   // what is resolved is always a list
  const matching = list.filter(f => f.customer.name.toLowerCase().includes(search.trim().toLowerCase()));
  const shown = onBoard || resolved ? matching : matching.filter(f => f.status === stage);
  // The list always has one open beside it. The board opens one over itself.
  const at = chosen === 'new' ? undefined : shown.find(f => f.id === chosen) ?? (onBoard ? undefined : shown[0]);
  const unsaved = typing || Object.values(notes).some(n => n.trim()) || Object.values(drafts).some(d => d.text.trim());
  const opened = chosen !== undefined, overBoard = onBoard && (chosen === 'new' || !!at);

  useEffect(() => {
    if (overBoard && !over.current?.open) over.current?.showModal();
    if (!overBoard) over.current?.close();
  }, [overBoard]);
  useEffect(() => {
    if (!unsaved) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    addEventListener('beforeunload', warn);
    return () => removeEventListener('beforeunload', warn);
  }, [unsaved]);

  // What is on its way to ION gets there after the page has come back
  const onItsWay = !typing && !busy && list.some(f => f.actions.some(a => a.beingMade));
  useEffect(() => {
    if (!onItsWay) return;
    const again = setInterval(async () => {
      const now = await reload(resolved).catch(() => null);
      if (now && 'got' in now) setList(now.got);
    }, 10_000);
    return () => clearInterval(again);
  }, [onItsWay, resolved]);

  // Someone coming back to the page sees who replied while they were away
  useEffect(() => {
    const back = () => {
      if (document.visibilityState !== 'visible' || busy || typing) return;
      reload(resolved).then(answer => { if ('got' in answer) setList(answer.got); }, () => {});
    };
    document.addEventListener('visibilitychange', back);
    return () => document.removeEventListener('visibilitychange', back);
  }, [resolved, busy, typing]);

  const mayLeave = () => !busy && (!typing || confirm('Leave without saving your changes?'));
  const mayGo = () => !busy && (!unsaved || confirm('Leave without saving your changes?'));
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
  const next = ({ id, list }: { id: string; list: FollowUp[] }) => {
    setList(list);
    setChosen(id);
    const now = list.find(f => f.id === id)?.status;
    if (!now || now === 'Resolved') return;
    setResolved(false);   // reopened, it is back with the open ones
    goTo(now);
  };

  function address(now: { resolved: boolean; board: boolean; stage: Status }) {
    const query = [now.resolved && 'show=resolved', now.board && 'view=board', now.stage !== 'ToReview' && `stage=${now.stage}`].filter(Boolean).join('&');
    history.replaceState(null, '', `/follow-ups${query && `?${query}`}`);
  }
  function goTo(to: Status) {
    setStage(to);
    address({ resolved: false, board, stage: to });
  }

  function look(to: { resolved?: boolean; board?: boolean }) {
    if (!mayLeave()) return;
    const now = { resolved, board, stage, ...to };
    const put = () => {
      setResolved(now.resolved);
      setBoard(now.board);
      setChosen(undefined);
      setTyping(false);
      address(now);
    };
    if (now.resolved === resolved) return put();
    run(() => reload(now.resolved), got => { setList(got); put(); });
  }

  const when = (f: FollowUp) => f.replied ? <span className="when bad">Replied</span> : <span className="when">{day(f.submittedAt)}</span>;
  const flags = (f: FollowUp) => [f.equipmentOff && 'Equipment off', missing(f)].filter(Boolean).map(flag => <span key={String(flag)} className="bad">{flag}</span>);
  const groups = (Object.keys(stages) as Status[]).filter(s => (s === 'Resolved') === resolved).map(s => ({ stage: s, rows: matching.filter(f => f.status === s) }));
  const none = <p className="none">{search ? 'No customer matches.' : resolved ? 'Nothing resolved yet.' : 'Nothing here.'}</p>;

  const panel = chosen === 'new'
    ? <NewFollowUp book={book} said={said} typed={() => setTyping(true)} back={() => show()}
        send={added => run(() => add(added), got => { setResolved(false); next(got); })} />
    : at && <section className="panel" id="edit" aria-label="Follow-up">
        <Detail key={`${at.id} ${at.version}`} followUp={at} book={book} busy={busy} said={said} typing={setTyping} close={() => show()} closeName={onBoard ? 'Close' : 'Back'}
          resolved={resolved} detailsSaved={got => { setBook(got.book); setList(got.list); setTyping(false); }}
          note={notes[at.id] ?? ''} write={text => setNotes(were => ({ ...were, [at.id]: text }))}
          draft={drafts[at.id]} compose={draft => setDrafts(were => ({ ...were, [at.id]: draft }))} opened={chosen === at.id}
          message={draft => run(() => message(at.id, draft, resolved), got => { setDrafts(({ [at.id]: _, ...rest }) => rest); next(got); })}
          saw={upTo => { if (at.replied) saw(at.id, upTo).then(answer => { if ('got' in answer) setList(were => were.map(f => f.id === at.id ? { ...f, replied: answer.got.replied } : f)); }, () => {}); }}
          send={what => run(() => change(at.id, at.version, what, resolved && what.kind !== 'reopen'), got => { if (what.kind === 'note') setNotes(were => ({ ...were, [at.id]: '' })); next(got); })} />
      </section>;

  return <Working value={busy}>
    <header>
      <Pages on="follow-ups" mayLeave={mayGo} />
      <nav aria-label="Follow-ups">
        <Button aria-current={resolved ? undefined : 'page'} onClick={() => look({ resolved: false })}>Open</Button>
        <Button aria-current={resolved ? 'page' : undefined} onClick={() => look({ resolved: true })}>Resolved</Button>
      </nav>
      <div className="end">
        <input id="find" type="search" aria-label="Search customers" placeholder="Search customers" value={search} onChange={e => setSearch(e.target.value)} />
        {!resolved && <div className="views" role="group" aria-label="View">
          <button aria-pressed={!board} onClick={() => look({ board: false })}>List</button>
          <button aria-pressed={board} onClick={() => look({ board: true })}>Board</button>
        </div>}
        <button className="pill white" onClick={() => show('new')}>New follow-up</button>
        <form action={signOut} onSubmit={e => { if (!mayGo()) e.preventDefault(); }}><Button className="pill">Sign out</Button></form>
      </div>
    </header>
    {onBoard ? <>
      <div className="board" aria-busy={busy}>{groups.map(g => <section key={g.stage}><h2>{stages[g.stage]}</h2>{g.rows.map(f => (
        <button key={f.id} className="tile" onClick={() => show(f.id)}><span className="top"><b>{f.customer.name}</b>{when(f)}</span><span>{line(f)}</span>{flags(f)}</button>))}</section>)}</div>
      <dialog ref={over} aria-label="Follow-up" onCancel={e => { e.preventDefault(); show(); }} onClick={e => { if (e.target === over.current) show(); }}>{panel}</dialog>
    </> : <main className={opened ? 'open' : ''} aria-busy={busy}>
      <section className="panel" id="list">
        {resolved ? <div className="gap" /> : <div className="stages" role="group" aria-label="Stage">{groups.map(g =>
          <button key={g.stage} aria-pressed={g.stage === stage} onClick={() => { if (!mayLeave()) return; setChosen(undefined); setSaid(undefined); setTyping(false); goTo(g.stage); }}>{stages[g.stage]}<span className="count">{g.rows.length}</span>{g.rows.some(f => f.replied) && <span className="bad">{g.rows.filter(f => f.replied).length} replied</span>}</button>)}</div>}
        {shown.length ? shown.map(f => <button key={f.id} className="row tall" aria-pressed={f === at} onClick={() => show(f.id)}>
          <span className="top"><b>{f.customer.name}</b>{when(f)}</span><span className="line">{line(f)}</span>{flags(f)}</button>) : none}</section>
      {panel}
    </main>}
  </Working>;
}
