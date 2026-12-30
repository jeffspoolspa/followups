'use client';
import { useState } from 'react';
import type { Named } from '@/lib/catalog';
import { date, officeDay, type Action, type Change, type Issue } from '@/lib/follow-ups';

/** The visit of an action that needs no estimate: start it, then read its log and decide. */
export function VisitPart({ action: a, issues, waiting, technicians, openLog, send }: {
  action: Action; issues: Issue[]; waiting: boolean; technicians: (then: (found: Named[]) => void) => void; openLog: () => void; send: (change: Change) => void;
}) {
  const [people, setPeople] = useState<Named[]>();
  const first = issues[0]!, toStart = first.status === 'ToReview' || (first.status === 'InProgress' && a.notMade !== null);
  if (!a.visit && !toStart) return null;
  return <div className="part"><h3>Visit</h3><div>
    {a.visit && <><b>{date(a.visit.date)}, {a.visit.technician}</b><p className="check">{a.visit.check}</p></>}
    {a.beingMade && <span className="hint-inline">Being added to ION</span>}
    {a.notMade && <p className="bad">Not added: {a.notMade}</p>}
    {a.order && <p className="hint">ION task {a.order}</p>}
    {people ? <VisitForm issues={issues} people={people} busy={waiting} cancel={() => setPeople(undefined)}
      send={(on, technicianId, check) => send({ kind: 'start', actionId: a.id, date: on, technicianId, check })} />
      : <div className="foot">
        {a.order && <button type="button" className="pill gray" disabled={waiting} onClick={openLog}>Open log</button>}
        {toStart && <button type="button" className="pill gray" disabled={waiting} onClick={() => technicians(setPeople)}>{a.notMade ? 'Try again' : 'Start visit'}</button>}
        {first.visited && a.order && <button type="button" className="pill gray" disabled={waiting} onClick={() => send({ kind: 'done', issueId: first.id })}>Mark done</button>}
        {first.visited && <button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'reopen', issueId: first.id })}>Back to review</button>}
      </div>}
  </div></div>;
}

function VisitForm({ issues, people, busy, send, cancel }: {
  issues: Issue[]; people: Named[]; busy: boolean; send: (date: string, technicianId: string, check: string) => void; cancel: () => void;
}) {
  const [on, setOn] = useState(officeDay(1)), [who, setWho] = useState('');
  const [check, setCheck] = useState(issues.map(i => `${i.subtype}: ${i.name}`).join('\n'));
  return (
    <form className="quality" onSubmit={e => { e.preventDefault(); send(on, who, check); }}>
      <div className="two">
        <label><span>Day</span><input className="f" type="date" required min={officeDay()} value={on} onChange={e => setOn(e.target.value)} /></label>
        <label><span>Technician</span><select className="f" required value={who} onChange={e => setWho(e.target.value)}><option value="" disabled>Pick one</option>{people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
      </div>
      <label><span>What to check</span><textarea className="f" rows={4} required value={check} onChange={e => setCheck(e.target.value)} /></label>
      <div className="foot"><button className="pill dark" disabled={busy}>{busy ? 'Adding to ION' : 'Add to ION'}</button><button type="button" className="pill gray" onClick={cancel}>Cancel</button></div>
    </form>);
}
