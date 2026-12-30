'use client';
import { useState, type ReactNode } from 'react';
import { Button } from '@/app/button';
import type { Answer } from '@/lib/api';
import type { Named } from '@/lib/catalog';
import { called, date, officeDay, type Action, type Change, type FoundVisit, type Issue, type Task, type Visit } from '@/lib/follow-ups';
import { people, tasks, visitsToMove } from './actions';

type Look = <T>(what: (id: string) => Promise<Answer<T>>, then: (got: T) => void) => void;
type Send = (change: Change) => void;
type Doing = { kind: 'check' | 'move'; people: Named[]; visits: FoundVisit[] } | { kind: 'tasks'; tasks: Task[] } | { kind: 'note'; task: Task };

const words = {
  CreateQualityControl: { title: 'Visit', start: 'Start visit', going: 'Being added to ION', not: 'Not added' },
  RescheduleVisit: { title: 'Visit', start: 'Move visit', going: 'Being moved in ION', not: 'Not moved' },
  UpdateTaskNotes: { title: 'Task note', start: 'Edit task note', going: 'Being changed in ION', not: 'Not changed' },
};

/** An action that has no estimate: start it with what its tool needs, then see what came of it. */
export function ToolPart({ action: a, issues, linked, waiting, look, openLog, send, typing }: {
  action: Action; issues: Issue[]; linked: Visit | null; waiting: boolean; look: Look; openLog: () => void; send: Send; typing: (on: boolean) => void;
}) {
  const [doing, setDoing] = useState<Doing>();
  if (a.tool === 'CreateEstimate') return null;
  const say = words[a.tool], first = issues[0]!, s = a.started, visit = a.tool !== 'UpdateTaskNotes';
  const toStart = first.status === 'ToReview' || (first.status === 'InProgress' && a.notMade !== null);
  if (!s && !toStart) return null;

  const fill = (form: Doing) => { setDoing(form); typing(true); };
  const close = () => { setDoing(undefined); typing(false); };
  const start = () => {
    if (a.tool === 'UpdateTaskNotes') look(tasks, got => setDoing({ kind: 'tasks', tasks: got }));
    else if (a.tool === 'RescheduleVisit') look(visitsToMove, visits => look(() => people(), got => fill({ kind: 'move', people: got, visits })));
    else look(() => people(), got => fill({ kind: 'check', people: got, visits: [] }));
  };
  const form = doing?.kind === 'tasks' ? <Tasks tasks={doing.tasks} busy={waiting} pick={task => fill({ kind: 'note', task })} cancel={close} />
    : doing?.kind === 'note' ? <NoteForm task={doing.task} busy={waiting} cancel={close} send={note => send({ kind: 'tasknote', actionId: a.id, taskId: doing.task.id, was: doing.task.note, note })} />
    : doing?.kind === 'move' ? <MoveForm linked={linked} visits={doing.visits} people={doing.people} busy={waiting} cancel={close}
      send={(visitId, on, technicianId) => send({ kind: 'move', actionId: a.id, visitId, date: on, technicianId })} />
    : doing && <CheckForm issues={issues} people={doing.people} busy={waiting} cancel={close} send={(on, technicianId, check) => send({ kind: 'start', actionId: a.id, date: on, technicianId, check })} />;

  return <div className="part"><h3>{say.title}</h3><div>
    {s && 'note' in s && <p className="note">{s.note || 'No note'}</p>}
    {s && 'date' in s && <><b>{date(s.date)}, {s.technician}</b>{'from' in s ? <p>Was {date(s.from.date)}, {s.from.technician}</p> : <p className="note">{s.check}</p>}</>}
    {a.beingMade && <span role="status" className="hint-inline">{say.going}</span>}
    {a.notMade && <p className="bad">{say.not}: {a.notMade}</p>}
    {a.order && a.tool !== 'RescheduleVisit' && <p className="hint">ION task {a.order}</p>}
    {form ?? <div className="foot">
      {visit && a.order && <Button type="button" className="pill gray" disabled={waiting} onClick={openLog}>Open log</Button>}
      {toStart && <Button type="button" className="pill gray" disabled={waiting} onClick={start}>{a.notMade ? 'Try again' : say.start}</Button>}
      {first.visited && a.order && <Button type="button" className="pill gray" disabled={waiting} onClick={() => send({ kind: 'done', issueId: first.id })}>Mark done</Button>}
      {first.visited && <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'reopen', issueId: first.id })}>Back to review</Button>}
    </div>}
  </div></div>;
}

function Tasks({ tasks, busy, pick, cancel }: { tasks: Task[]; busy: boolean; pick: (task: Task) => void; cancel: () => void }) {
  return <div className="orders">
    {!tasks.length && <p>ION has no current tasks for this account.</p>}
    <ul>{tasks.map(t => <li key={t.id}>
      <div><b>{t.work}</b><p>{[t.repeats, t.technician].filter(Boolean).join(', ')}</p><p className="note">{t.note || 'No note'}</p></div>
      <button type="button" className="pill gray" disabled={busy} aria-label={`Edit the note on ${t.work}`} onClick={() => pick(t)}>Edit note</button>
    </li>)}</ul>
    <button type="button" className="text" onClick={cancel}>Cancel</button>
  </div>;
}

function NoteForm({ task, busy, send, cancel }: { task: Task; busy: boolean; send: (note: string) => void; cancel: () => void }) {
  const [note, setNote] = useState(task.note);
  return <Form busy={busy || note.trim() === task.note.trim()} save="Replace note in ION" submit={() => send(note)} cancel={cancel}>
    <label><span>Note on {task.work}</span><textarea className="f" rows={8} autoFocus value={note} onChange={e => setNote(e.target.value)} /></label>
  </Form>;
}

function MoveForm({ linked, visits, people, busy, send, cancel }: {
  linked: Visit | null; visits: FoundVisit[]; people: Named[]; busy: boolean; send: (visitId: string, date: string, technicianId: string) => void; cancel: () => void;
}) {
  const own = visits.some(v => v.id === linked?.id);
  const [visit, setVisit] = useState(own ? linked!.id : ''), [on, setOn] = useState(officeDay(1)), [who, setWho] = useState('');
  if (!visits.length) return <><p>ION has no visits to move for this account in the next 60 days.</p><button type="button" className="text" onClick={cancel}>Cancel</button></>;
  return <Form busy={busy} save="Move in ION" submit={() => send(visit, on, who)} cancel={cancel}>
    {linked && !own && <p className="hint">The linked visit can’t be moved because it is already logged or no longer in ION.</p>}
    <label><span>Visit to move</span><select className="f" required value={visit} onChange={e => setVisit(e.target.value)}><option value="" disabled>Pick one</option>
      {visits.map(v => <option key={v.id} value={v.id}>{[date(v.date), v.technician, v.work].filter(Boolean).join(', ')}</option>)}</select></label>
    <DayAndWho day="New day" technician="New technician" on={on} setOn={setOn} who={who} setWho={setWho} people={people} />
  </Form>;
}

function CheckForm({ issues, people, busy, send, cancel }: {
  issues: Issue[]; people: Named[]; busy: boolean; send: (date: string, technicianId: string, check: string) => void; cancel: () => void;
}) {
  const [on, setOn] = useState(officeDay(1)), [who, setWho] = useState('');
  const [check, setCheck] = useState(issues.map(called).join('\n'));
  return <Form busy={busy} save="Add to ION" submit={() => send(on, who, check)} cancel={cancel}>
    <DayAndWho day="Day" technician="Technician" on={on} setOn={setOn} who={who} setWho={setWho} people={people} />
    <label><span>What to check</span><textarea className="f" rows={4} required value={check} onChange={e => setCheck(e.target.value)} /></label>
  </Form>;
}

function DayAndWho({ day, technician, on, setOn, who, setWho, people }: {
  day: string; technician: string; on: string; setOn: (on: string) => void; who: string; setWho: (who: string) => void; people: Named[];
}) {
  return <div className="two">
    <label><span>{day}</span><input className="f" type="date" required min={officeDay()} value={on} onChange={e => setOn(e.target.value)} /></label>
    <label><span>{technician}</span><select className="f" required value={who} onChange={e => setWho(e.target.value)}><option value="" disabled>Pick one</option>{people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
  </div>;
}

const Form = ({ busy, save, submit, cancel, children }: { busy: boolean; save: string; submit: () => void; cancel: () => void; children: ReactNode }) => (
  <form className="quality" onSubmit={e => { e.preventDefault(); submit(); }}>
    {children}
    <div className="foot"><Button className="pill dark" disabled={busy}>{save}</Button><button type="button" className="pill gray" onClick={cancel}>Cancel</button></div>
  </form>);
