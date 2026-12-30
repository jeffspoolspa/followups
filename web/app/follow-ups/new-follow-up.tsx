'use client';
import { useState } from 'react';
import { Button } from '@/app/button';
import { IconButton } from '@/app/icon-button';
import type { Book } from '@/lib/catalog';
import { newId } from '@/lib/draft';
import type { New } from '@/lib/follow-ups';
import { IssuePicker } from './issue-picker';

const blank = () => ({ key: newId(), catalogIssueId: '', note: '' });

export function NewFollowUp({ book, said, send, typed, back }: { book: Book; said?: string; send: (added: New) => void; typed: () => void; back: () => void }) {
  const [name, setName] = useState(''), [account, setAccount] = useState(''), [off, setOff] = useState(false), [issues, setIssues] = useState(() => [blank()]);
  const set = (key: string, to: object) => setIssues(issues.map(i => i.key === key ? { ...i, ...to } : i));
  const ready = name.trim() && account.trim() && issues.every(i => i.catalogIssueId);
  return (
    <form className="panel" id="edit" onChange={typed} onSubmit={e => {
      e.preventDefault();
      send({ customerId: account, customerName: name, equipmentOff: off, issues: issues.map(({ catalogIssueId, note }) => ({ catalogIssueId, note })) });
    }}>
      <button type="button" className="back" onClick={back}>Back</button>
      <h2>New follow-up</h2>
      <div className="two">
        <label><span>Customer</span><input className="f" autoFocus value={name} onChange={e => setName(e.target.value)} /></label>
        <label><span>ION account ID</span><input className="f" inputMode="numeric" value={account} onChange={e => setAccount(e.target.value)} /></label>
      </div>
      <div>
        <h3>Issues</h3>
        <ul className="found">{issues.map((i, n) => (
          <li key={i.key}>
            <div className="pick">
              <IssuePicker book={book} value={i.catalogIssueId} pick={catalogIssueId => set(i.key, { catalogIssueId })} />
              {issues.length > 1 && <IconButton icon="remove" label={`Remove issue ${n + 1}`} onClick={() => setIssues(issues.filter(o => o !== i))} />}
            </div>
            <textarea className="f" rows={2} aria-label="Note" placeholder="Note (optional)" value={i.note} onChange={e => set(i.key, { note: e.target.value })} />
          </li>))}</ul>
        <button className="pill gray more" type="button" onClick={() => setIssues([...issues, blank()])}>Add issue</button>
      </div>
      <label className="check"><input type="checkbox" checked={off} onChange={e => setOff(e.target.checked)} />Equipment was left off</label>
      <div className="foot"><Button className="pill dark" disabled={!ready}>Submit follow-up</Button><span id="said" role="status" className="bad">{said}</span></div>
    </form>);
}
