'use client';
import { useState } from 'react';
import type { Named } from '@/lib/catalog';
import { officeDay, type FollowUp } from '@/lib/follow-ups';

/** Sends someone to look before the office decides. */
export function QualityVisitForm({ followUp: f, people, busy, send, cancel }: {
  followUp: FollowUp; people: Named[]; busy: boolean; send: (date: string, technicianId: string, check: string) => void; cancel: () => void;
}) {
  const [date, setDate] = useState(officeDay(1)), [who, setWho] = useState('');
  const [check, setCheck] = useState(f.issues.filter(i => i.status !== 'Resolved').map(i => `${i.subtype}: ${i.name}`).join('\n'));
  return (
    <form className="card quality" onSubmit={e => { e.preventDefault(); send(date, who, check); }}>
      <h3>Quality control visit</h3>
      <div className="two">
        <label><span>Day</span><input className="f" type="date" required min={officeDay()} value={date} onChange={e => setDate(e.target.value)} /></label>
        <label><span>Technician</span><select className="f" required value={who} onChange={e => setWho(e.target.value)}><option value="" disabled>Pick one</option>{people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
      </div>
      <label><span>What to check</span><textarea className="f" rows={4} required value={check} onChange={e => setCheck(e.target.value)} /></label>
      <div className="foot"><button className="pill dark" disabled={busy}>{busy ? 'Adding to ION' : 'Add to ION'}</button><button type="button" className="pill gray" onClick={cancel}>Cancel</button></div>
    </form>);
}
