'use client';
import Link from 'next/link';
import { useState } from 'react';
import { IconButton } from '@/app/icon-button';
import { Lines } from '@/app/lines';
import { money, type Book } from '@/lib/catalog';
import { newLine, read, typed, unreadableLine, type DraftLine } from '@/lib/draft';
import { day, moment, resolutions, stages, type Action, type Change, type FollowUp, type Issue } from '@/lib/follow-ups';
import { IssuePicker } from './issue-picker';

type Doing = { kind: 'menu' | 'correct'; issueId: string } | { kind: 'split'; issueIds: string[] } | { kind: 'estimate'; actionId: string; lines: DraftLine[] };

/** One follow-up. Each action is shown once, with the issues it fixes. */
export function Detail({ followUp: f, book, busy, said, send, typing, close, closeName }: {
  followUp: FollowUp; book: Book; busy: boolean; said?: string; send: (change: Change) => void; typing: (on: boolean) => void; close: () => void; closeName: string;
}) {
  const [doing, setDoing] = useState<Doing>();
  const [problem, setProblem] = useState<string | null>(null);
  const start = (to?: Doing) => { setDoing(to); setProblem(null); typing(to?.kind === 'estimate'); };
  const splitting = doing?.kind === 'split' ? doing.issueIds : null;

  const issue = (i: Issue) => (
    <li key={i.id} className="issue">
      {splitting && i.status === 'ToReview' && <input type="checkbox" aria-label={`Split off ${i.name}`} checked={splitting.includes(i.id)}
        onChange={e => setDoing({ kind: 'split', issueIds: e.target.checked ? [...splitting, i.id] : splitting.filter(id => id !== i.id) })} />}
      <div>
        <b>{i.subtype}: {i.name}</b>
        {i.note && <p>{i.note}</p>}
        {doing?.kind === 'correct' && doing.issueId === i.id && <div className="correct">
          <IssuePicker book={book} value={i.catalogIssueId} pick={id => { if (id && id !== i.catalogIssueId) send({ kind: 'correct', issueId: i.id, catalogIssueId: id }); }} />
          <button type="button" className="text" onClick={() => start()}>Cancel</button>
        </div>}
      </div>
      {!splitting && i.canReopen && <button type="button" className="text" disabled={busy} onClick={() => send({ kind: 'reopen', issueId: i.id })}>Reopen</button>}
      {!splitting && i.status === 'ToReview' && <div className="menu" onKeyDown={e => { if (e.key === 'Escape' && doing?.kind === 'menu') { e.stopPropagation(); e.preventDefault(); start(); } }}
        onBlur={e => { if (doing?.kind === 'menu' && !e.currentTarget.contains(e.relatedTarget)) start(); }}>
        <IconButton icon="more" label={`Change ${i.name}`} open={doing?.kind === 'menu' && doing.issueId === i.id}
          onClick={() => start(doing?.kind === 'menu' && doing.issueId === i.id ? undefined : { kind: 'menu', issueId: i.id })} disabled={busy || doing?.kind === 'estimate'} />
        {doing?.kind === 'menu' && doing.issueId === i.id && <div className="items">
          <button type="button" onClick={() => start({ kind: 'correct', issueId: i.id })}>Change issue</button>
          <button type="button" onClick={() => { start(); send({ kind: 'dismiss', issueId: i.id }); }}>Not an issue</button>
          {f.issues.length > 1 && <button type="button" onClick={() => start({ kind: 'split', issueIds: [i.id] })}>Split into its own follow-up</button>}
        </div>}
      </div>}
    </li>);

  const card = (a: Action) => {
    const issues = f.issues.filter(i => i.actionId === a.id), editing = doing?.kind === 'estimate' && doing.actionId === a.id ? doing : null;
    const stage = issues[0]!;
    const editable = stage.status === 'ToReview' && a.lines;
    return (
      <section key={a.id} className="card">
        <div className="top"><h3>{a.name}</h3>
          {a.needsPrice ? <strong className="bad">Needs a price</strong> : a.total !== null && <strong>{money(a.total)}</strong>}</div>
        {stage.status !== f.status && <p className="hint">{stage.resolution ? resolutions[stage.resolution] : stages[stage.status]}</p>}
        <ul>{issues.map(issue)}</ul>
        {editing ? <form onSubmit={e => {
          e.preventDefault();
          const wrong = unreadableLine(editing.lines);
          setProblem(wrong);
          if (!wrong) send({ kind: 'estimate', actionId: a.id, lines: read(editing.lines) });
        }}>
          <Lines lines={editing.lines} change={lines => { setDoing({ ...editing, lines }); setProblem(null); }} />
          <div className="foot"><button className="pill dark" disabled={busy}>Save estimate</button><button type="button" className="pill gray" onClick={() => start()}>Cancel</button><span role="status" className="bad">{problem ?? said}</span></div>
        </form> : editable && !splitting && <button type="button" className="text" disabled={busy || doing?.kind === 'estimate'}
          onClick={() => start({ kind: 'estimate', actionId: a.id, lines: a.lines!.length ? typed(a.lines!) : [newLine()] })}>{a.lines!.length ? 'Edit estimate' : 'Add parts and services'}</button>}
      </section>);
  };

  const unmatched = f.issues.filter(i => i.needsMatch), closed = f.issues.filter(i => !i.actionId && !i.needsMatch);
  return <>
    <button type="button" className="back" onClick={close}>{closeName}</button>
    <div className="top"><h2>{f.customer.name}</h2>{f.equipmentOff && <strong className="bad">Equipment off</strong>}</div>
    <dl>
      {f.visitDate ? <div><dt>Visit</dt><dd>{day(`${f.visitDate}T12:00:00Z`)}</dd></div> : <div><dt>Submitted</dt><dd>{day(f.submittedAt)}</dd></div>}
      {f.technician && <div><dt>Technician</dt><dd>{f.technician}</dd></div>}
      <div><dt>ION account ID</dt><dd>{f.customer.id}</dd></div>
    </dl>
    {f.actions.map(card)}
    {unmatched.length > 0 && <section className="card">
      <div className="top"><h3>Needs an action</h3><Link className="text" href="/catalog" prefetch={false}>Add it in the catalog</Link></div>
      <ul>{unmatched.map(issue)}</ul>
    </section>}
    {(['NotAnIssue', 'NoActionNeeded', 'ClosedByOffice'] as const).map(r => {
      const those = closed.filter(i => i.resolution === r);
      return those.length > 0 && <section key={r} className="card"><h3>{resolutions[r]}</h3><ul>{those.map(issue)}</ul></section>;
    })}
    {splitting && <div className="foot">
      <button type="button" className="pill dark" disabled={busy || !splitting.length || splitting.length === f.issues.length} onClick={() => send({ kind: 'split', issueIds: splitting })}>Split into a new follow-up</button>
      <button type="button" className="pill gray" onClick={() => start()}>Cancel</button>
      {splitting.length === f.issues.length && <span className="hint-inline">At least one issue has to stay here.</span>}
    </div>}
    {doing?.kind !== 'estimate' && said && <p role="alert" className="bad">{said}</p>}
    {f.notes.length > 0 && <section><h3>Office notes</h3>
      <ol className="history notes">{f.notes.map(n => <li key={n.id}><time dateTime={n.at}>{day(n.at)}</time><span>{n.text}</span><span className="by">{n.by}</span></li>)}</ol></section>}
    <details><summary>History</summary><ol className="history">{f.timeline.map(e => <li key={e.id}><time dateTime={e.at}>{moment(e.at)}</time><span>{e.said}</span><span className="by">{e.by}</span></li>)}</ol></details>
  </>;
}
