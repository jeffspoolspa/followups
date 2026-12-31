'use client';
import Link from 'next/link';
import { useState, useTransition } from 'react';
import { Button, LinkRing, Working } from '@/app/button';
import { IconButton } from '@/app/icon-button';
import { Lines } from '@/app/lines';
import { find as inBook, money, type Book } from '@/lib/catalog';
import type { Answer } from '@/lib/api';
import { newLine, read, typed, unreadableLine, type DraftLine } from '@/lib/draft';
import { called, date, day, moment, resolutions, stages, unsendable, who, type Action, type Change, type Draft, type FollowUp, type FoundVisit, type Issue, type Preview, type Talk, type Visit, type VisitLog } from '@/lib/follow-ups';
import { book as catalogNow, log, preview, visits, workOrders } from './actions';
import { DetailsEditor } from './details-editor';
import { IssuePicker } from './issue-picker';
import { LinkIssue } from './link-issue';
import { Messages } from './messages';
import { Previewed } from './previewed';
import { LogView } from './log-view';
import { Photos } from './photos';
import { ToolPart } from './tool';
import { WorkOrderPart } from './work-order';

type Doing = { kind: 'menu' | 'correct'; issueId: string } | { kind: 'phone'; actionId: string } | { kind: 'split'; issueIds: string[] } | { kind: 'estimate'; actionId: string; lines: DraftLine[] };

/** One follow-up. Each action is shown once, with the issues it fixes. */
export function Detail({ followUp: f, book, busy, said, note, write, draft, compose, message, opened, saw, send, typing, close, closeName, resolved, detailsSaved }: {
  followUp: FollowUp; book: Book; busy: boolean; said?: string; note: string; write: (note: string) => void;
  draft?: Draft; compose: (draft: Draft) => void; message: (draft: Draft) => void; opened: boolean; saw: (upTo: Talk['upTo']) => void; send: (change: Change) => void; typing: (on: boolean) => void; close: () => void; closeName: string;
  resolved: boolean; detailsSaved: (got: { book: Book; list: FollowUp[] }) => void;
}) {
  const [doing, setDoing] = useState<Doing>();
  const [problem, setProblem] = useState<string | null>(null);
  const [seen, setSeen] = useState<Preview>();
  const [found, setFound] = useState<FoundVisit[]>();
  const [logs, setLogs] = useState<{ title: string; visit?: Visit; logs: VisitLog[] }>();
  const [telling, setTelling] = useState<{ book: Book; issueIds: string[] }>();   // the issues whose details text is being edited
  const [opening, startOpening] = useTransition();
  const waiting = busy || opening || doing?.kind === 'split' || doing?.kind === 'estimate';
  const start = (to?: Doing) => { setDoing(to); setProblem(null); typing(to?.kind === 'estimate'); };
  const splitting = doing?.kind === 'split' ? doing.issueIds : null;

  const changeable = (i: Issue) => i.status === 'ToReview' || i.visited;   // once visited, the office can say what was found
  const issue = (i: Issue) => (
    <li key={i.id} className="issue">
      {splitting && i.status === 'ToReview' && <input type="checkbox" aria-label={`Split off ${i.name}`} checked={splitting.includes(i.id)}
        onChange={e => setDoing({ kind: 'split', issueIds: e.target.checked ? [...splitting, i.id] : splitting.filter(id => id !== i.id) })} />}
      <div>
        <b>{called(i)}</b>
        {i.note && <p>{i.note}</p>}
        {i.photos.length > 0 && <Photos keys={i.photos} />}
        {doing?.kind === 'correct' && doing.issueId === i.id && <div className="correct">
          <IssuePicker book={book} value={i.catalogIssueId ?? ''} pick={id => { if (id && id !== i.catalogIssueId) send({ kind: 'correct', issueId: i.id, catalogIssueId: id }); }} />
          <button type="button" className="text" onClick={() => start()}>Cancel</button>
          {busy && <i className="ring" />}
        </div>}
      </div>
      {!splitting && !i.actionId && i.canReopen && <Button type="button" className="text" onClick={() => send({ kind: 'reopen', issueId: i.id })}>Reopen</Button>}
      {!splitting && changeable(i) && <div className="menu" onKeyDown={e => { if (e.key === 'Escape' && doing?.kind === 'menu') { e.stopPropagation(); e.preventDefault(); start(); } }}
        onBlur={e => { if (doing?.kind === 'menu' && !busy && !e.currentTarget.contains(e.relatedTarget)) start(); }}>
        <IconButton icon="more" label={`Change ${i.name}`} open={doing?.kind === 'menu' && doing.issueId === i.id}
          onClick={() => start(doing?.kind === 'menu' && doing.issueId === i.id ? undefined : { kind: 'menu', issueId: i.id })} disabled={busy || doing?.kind === 'estimate'} />
        {doing?.kind === 'menu' && doing.issueId === i.id && <div className="items">
          {i.catalogIssueId && <button type="button" onClick={() => start({ kind: 'correct', issueId: i.id })}>Change issue</button>}
          {!i.visited && <Button type="button" onClick={() => send({ kind: 'dismiss', issueId: i.id })}>Not an issue</Button>}
          {!i.visited && f.issues.length > 1 && <button type="button" onClick={() => start({ kind: 'split', issueIds: [i.id] })}>Split into its own follow-up</button>}
        </div>}
      </div>}
    </li>);

  /** Leaves these out of what the customer is sent. */
  const instead = (issues: Issue[]) => !splitting && issues[0]!.status === 'ToReview' && <div className="foot instead">
    <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'internal', issueIds: issues.map(i => i.id) })}>Handle internally</Button>
    <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'skip', issueIds: issues.map(i => i.id) })}>Skip</Button>
  </div>;
  const internally = (i: Issue) => i.internal && <div className="part"><h3>Handled</h3><div><b>Internally</b>
    {i.status === 'InProgress' && !splitting && <div className="foot">
      <Button type="button" className="pill gray" disabled={waiting} onClick={() => send({ kind: 'done', issueId: i.id })}>Mark done</Button>
      <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'reopen', issueId: i.id })}>Reopen</Button></div>}</div></div>;

  /** What the customer can open to read about these issues. Each template once. */
  const details = (issues: Issue[]) => {
    const known = issues.flatMap(i => inBook(book.issues, i.catalogIssueId) ?? []), ids = [...new Set(known.map(i => i.detailsId))];
    return known.length > 0 && <div className="part"><h3>Details</h3><div>{ids.map(id => <div key={id ?? 'none'}>{id && <div>{inBook(book.details, id)?.name}</div>}
      <Button type="button" className="text" disabled={waiting} aria-label={id ? `Edit details ${inBook(book.details, id)?.name}` : undefined}
        onClick={() => ask(() => catalogNow(), now => setTelling({ book: now, issueIds: known.filter(i => i.detailsId === id).map(i => i.id) }))}>{id ? 'Edit details' : 'Add details'}</Button></div>)}</div></div>;
  };

  const card = (a: Action) => {
    const issues = f.issues.filter(i => i.actionId === a.id), editing = doing?.kind === 'estimate' && doing.actionId === a.id ? doing : null;
    const stage = issues[0]!;
    const phoning = doing?.kind === 'phone' && doing.actionId === a.id;
    const canAnswer = a.lines && !a.possible && !(a.beingMade && !a.outcome) && !a.needsPrice && !a.needsPicking && !a.outcome && (stage.status === 'ToReview' || stage.status === 'WaitingOnCustomer');
    const editable = stage.status === 'ToReview' && a.lines;
    return (
      <section key={a.id} className="card">
        {stage.status !== f.status && <p className="hint">{stage.resolution ? resolutions[stage.resolution] : stages[stage.status]}</p>}
        <div className="part"><h3>{issues.length > 1 ? 'Issues' : 'Issue'}</h3><ul>{issues.map(issue)}</ul></div>
        <div className="part"><h3>Action</h3><b>{a.name}</b></div>
        {a.lines && !stage.internal && !splitting && (stage.status === 'ToReview' || stage.status === 'WaitingOnCustomer') && details(issues)}
        {a.lines && (!stage.internal || a.lines.length > 0) && <div className="part"><h3>Estimate</h3><div>{editing ? <form onSubmit={e => {
          e.preventDefault();
          const wrong = unreadableLine(editing.lines);
          setProblem(wrong);
          if (!wrong) send({ kind: 'estimate', actionId: a.id, lines: read(editing.lines) });
        }}>
          <Lines lines={editing.lines} change={lines => { setDoing({ ...editing, lines }); setProblem(null); }} />
          <div className="foot"><Button className="pill dark">Save estimate</Button><button type="button" className="pill gray" onClick={() => start()}>Cancel</button><span role="status" className="bad">{problem ?? said}</span></div>
        </form> : <>
          {a.needsPrice && !stage.internal && <strong className="bad">Needs a price</strong>}
          {a.lines.map((l, n) => <div key={n} className="top"><span>{l.item}{l.quantity > 1 && ` × ${l.quantity}`}</span><b>{money(l.quantity * l.price)}{l.taxed && ' plus tax'}</b></div>)}
          {a.lines.length > 1 && a.total !== null && <div className="top"><span>Total before tax</span><b>{money(a.total)}</b></div>}
          {editable && a.needsPicking && <p className="hint">Pick every line from the parts and services list before this is sent.</p>}
          {editable && !splitting && <button type="button" className="text" disabled={busy || doing?.kind === 'estimate'}
            onClick={() => start({ kind: 'estimate', actionId: a.id, lines: a.lines!.length ? typed(a.lines!) : [newLine()] })}>{a.lines.length ? 'Edit estimate' : 'Add parts and services'}</button>}
        </>}</div></div>}
        {!a.lines && !splitting && <ToolPart key={`${stage.status} ${a.beingMade} ${a.notMade}`} action={a} issues={issues} linked={f.visit} waiting={waiting} look={ask} send={send} typing={typing}
          openLog={() => openLog(a.id)} />}
        {a.lines && !editing && !splitting && <WorkOrderPart action={a} status={stage.status} waiting={waiting} look={then => ask(id => workOrders(id, a.id), then)} send={send} />}
        {(a.outcome || (canAnswer && !splitting && !editing)) && <div className="part"><h3>Answer</h3><div>
          {a.outcome && <b>{a.outcome.approved ? 'Approved' : 'Declined'} {!a.outcome.byPhone && 'online '}{day(a.outcome.at)}</b>}
          {a.outcome && stage.canReopen && !splitting && <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'reopen', issueId: stage.id })}>Reopen</Button>}
          {canAnswer && !splitting && (phoning ? <div className="answer">
            <p>If they decline, tell them this: “{f.readOut}”</p>
            <div className="foot">
              <Button type="button" className="pill dark" onClick={() => send({ kind: 'phoned', actionId: a.id, approved: true })}>Approved</Button>
              <Button type="button" className="pill gray" onClick={() => send({ kind: 'phoned', actionId: a.id, approved: false })}>Declined</Button>
              <button type="button" className="text" onClick={() => start()}>Cancel</button>
            </div></div>
            : <button type="button" className="text" disabled={busy || doing?.kind === 'estimate'} onClick={() => start({ kind: 'phone', actionId: a.id })}>Record answer</button>)}
        </div></div>}
        {internally(stage)}
        {!editing && instead(issues)}
      </section>);
  };

  const unlinked = f.issues.filter(i => i.needsLink), unmatched = f.issues.filter(i => i.needsMatch), closed = f.issues.filter(i => !i.actionId && !i.needsMatch && !i.needsLink);
  const canPreview = f.actions.some(a => a.lines && f.issues.some(i => i.actionId === a.id && i.status === 'ToReview'));
  const ask = <T,>(what: (id: string) => Promise<Answer<T>>, then: (got: T) => void) => startOpening(async () => {
    setProblem(null);
    const answer = await what(f.id).catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
    if ('problem' in answer) setProblem(answer.problem); else then(answer.got);
  });
  /** The log of the visit an action made or moved, also once the issue has moved on to another action. */
  const openLog = (actionId: string) => ask(id => log(id, actionId), got => setLogs({ title: 'Visit log', logs: got }));
  const find = () => ask(visits, setFound);
  if (seen) return <Previewed seen={seen} missing={unsendable(f)} busy={busy} said={said} send={(to, phone) => send({ kind: 'send', to, phone })} back={() => setSeen(undefined)} />;
  if (telling) return <DetailsEditor {...telling} resolved={resolved} typing={typing} back={() => setTelling(undefined)} saved={got => { setTelling(undefined); detailsSaved(got); }} />;
  if (logs) return <LogView {...logs} back={() => setLogs(undefined)} />;
  return <Working value={busy || opening}>
    <button type="button" className="back" onClick={close}>{closeName}</button>
    <div className="top title">
      <div><h2>{f.customer.name}</h2>{f.equipmentOff && <strong className="bad">Equipment off</strong>}</div>
      {canPreview && <Button type="button" className="pill gray" disabled={waiting} onClick={() => ask(preview, setSeen)}>Preview</Button>}
    </div>
    {doing?.kind !== 'estimate' && problem && <p role="alert" className="bad">{problem}</p>}
    <dl>
      {f.visit ? <div><dt>Visit</dt><dd>{date(f.visit.date)}, {f.visit.technician}</dd></div> : <div><dt>Submitted</dt><dd>{day(f.submittedAt)}</dd></div>}
      {f.technician && <div><dt>Technician</dt><dd>{f.technician}</dd></div>}
      <div><dt>ION account ID</dt><dd>{f.customer.id}</dd></div>
    </dl>
    {!found && <div className="foot">
      {f.visit && <Button type="button" className="pill gray" disabled={waiting} onClick={() => ask(log, got => setLogs({ title: 'Visit log', visit: f.visit!, logs: got }))}>Open visit log</Button>}
      <Button type="button" className={f.visit ? 'text' : 'pill gray'} disabled={waiting} onClick={find}>{f.visit ? 'Change visit' : 'Find visit'}</Button>
    </div>}
    <span role="status" className="sr">{busy ? 'Saving' : opening ? 'Looking' : ''}</span>
    {found && <section className="card visits">
      <h3>{found.length ? 'Which visit was it?' : 'No visits found'}</h3>
      {!found.length && <p className="hint">ION has none for this account within three days of {day(f.submittedAt)}.</p>}
      <ul>{found.map(v => <li key={v.id}>
        <div><b>{date(v.date)}, {v.technician}</b>{v.work && <p>{v.work}</p>}</div>
        {v.id === f.visit?.id ? <span className="hint-inline">Linked now</span>
          : <Button type="button" className="pill gray" disabled={waiting} aria-label={`Link the visit on ${date(v.date)} by ${v.technician}`} onClick={() => send({ kind: 'visit', visitId: v.id })}>Link</Button>}
      </li>)}</ul>
      <button type="button" className="text" onClick={() => setFound(undefined)}>Cancel</button>
    </section>}
    {f.actions.map(card)}
    {unlinked.map(i => <section key={i.id} className="card">
      <div className="part"><h3>Issue</h3><ul>{issue(i)}</ul></div>
      <div className="part"><h3>Catalog</h3><div><strong className="bad">Not in the catalog</strong>
        <LinkIssue label={i.name} book={book} typeId={i.typeId} subtypeId={i.subtypeId} link={catalogIssueId => send({ kind: 'correct', issueId: i.id, catalogIssueId })} add={made => send({ kind: 'add', issueId: i.id, made })} />
      </div></div>
      {instead([i])}
    </section>)}
    {unmatched.map(i => <section key={i.id} className="card">
      <div className="part"><h3>Issue</h3><ul>{issue(i)}</ul></div>
      <div className="part"><h3>Action</h3><div><strong className="bad">Needs an action</strong><Link className="text" href="/catalog" prefetch={false}>Add it in the catalog<LinkRing /></Link></div></div>
      {instead([i])}
    </section>)}
    {closed.filter(i => i.internal).map(i => <section key={i.id} className="card"><div className="part"><h3>Issue</h3><ul>{issue({ ...i, canReopen: false })}</ul></div>{internally(i)}</section>)}
    {(['NotAnIssue', 'NoActionNeeded', 'Skipped'] as const).map(r => {
      const those = closed.filter(i => i.resolution === r);
      return those.length > 0 && <section key={r} className="card"><h3>{resolutions[r]}</h3><ul>{those.map(issue)}</ul></section>;
    })}
    {splitting && <div className="foot">
      <Button type="button" className="pill dark" disabled={!splitting.length || splitting.length === f.issues.length} onClick={() => send({ kind: 'split', issueIds: splitting })}>Split into a new follow-up</Button>
      <button type="button" className="pill gray" onClick={() => start()}>Cancel</button>
      {splitting.length === f.issues.length && <span className="hint-inline">At least one issue has to stay here.</span>}
    </div>}
    {f.sentTo && <Messages followUp={f} draft={draft} write={compose} send={message} waiting={doing?.kind === 'estimate'} opened={opened} seen={saw} />}
    {doing?.kind !== 'estimate' && said && <p role="alert" className="bad">{said}</p>}
    <section><h3>Office notes</h3>
      <form className="write" onSubmit={e => { e.preventDefault(); send({ kind: 'note', text: note }); }}>
        <textarea className="f" rows={2} aria-label="New note" placeholder="Write a note" value={note} onChange={e => write(e.target.value)} />
        <Button className="pill gray" disabled={!note.trim() || doing?.kind === 'estimate'}>Add note</Button>
      </form>
      {f.notes.length > 0 && <ol className="history notes">{f.notes.map(n => <li key={n.id}><time dateTime={n.at}>{day(n.at)}</time><span>{n.text}</span><span className="by">{who(n.by)}</span></li>)}</ol>}</section>
    <details><summary>History</summary><ol className="history">{f.timeline.map(e => <li key={e.id}><time dateTime={e.at}>{moment(e.at)}</time><span>{e.said}{e.logOf && <> <Button type="button" className="text" disabled={waiting} onClick={() => openLog(e.logOf!)}>Open log</Button></>}</span><span className="by">{who(e.by)}</span></li>)}</ol></details>
  </Working>;
}
