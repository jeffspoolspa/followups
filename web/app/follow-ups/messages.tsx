'use client';
import { useEffect, useState } from 'react';
import { Button } from '@/app/button';
import { firstWay, isEmail, moment, spoken, type Draft, type FollowUp, type Said, type Talk } from '@/lib/follow-ups';
import { talk as read } from './actions';
import { OurEmail } from './our-email';

const LONG = 500;

/** What passed between us and the customer since this was sent, read live, and a box to write to them. Emails and texts each show by themselves. */
export function Messages({ followUp: f, draft, write, send, waiting, opened, seen }: {
  followUp: FollowUp; draft?: Draft; write: (draft: Draft) => void; send: (draft: Draft) => void; waiting: boolean; opened: boolean; seen: (upTo: Talk['upTo']) => void;
}) {
  const [talk, setTalk] = useState<Talk>();
  const [problem, setProblem] = useState<string>();
  useEffect(() => {
    let gone = false;
    read(f.id).catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }))
      .then(answer => { if (gone) return; if ('problem' in answer) setProblem(answer.problem); else setTalk(answer.got); });
    return () => { gone = true; };
  }, [f.id]);
  const { email, phone } = f.sentTo!;
  const byEmail = draft?.byEmail ?? firstWay(f, talk);
  const [looked, setLooked] = useState<boolean[]>([]);   // which side was already shown: true is email
  // Only what someone opened counts as seen, not what the list shows by itself or what is on the other side
  useEffect(() => {
    if (!opened || !talk) return;
    setLooked(were => were.includes(byEmail) ? were : [...were, byEmail]);
    const upTo = Object.fromEntries(Object.entries(talk.upTo).filter(([way]) => isEmail(way as Said['way']) === byEmail));
    if (Object.keys(upTo).length) seen(upTo);
  }, [opened, talk, byEmail]);   // eslint-disable-line react-hooks/exhaustive-deps
  const shown = talk?.messages.filter(m => isEmail(m.way) === byEmail) ?? [];
  const waits = (email: boolean) => email !== byEmail && !looked.includes(email) && !!talk?.new.some(way => isEmail(way) === email);
  const text = draft?.text ?? '';
  // A new id for every change, so only the very same message is ever taken for a second try
  const now = (change: Partial<Draft>) => write({ text, byEmail, ...change, id: crypto.randomUUID() });
  return <section>
    <div className="to"><h3>Messages</h3>
      {email && phone && <div className="views" role="group" aria-label="Show and write by">
        <button type="button" aria-pressed={!byEmail} onClick={() => now({ byEmail: false })}>Text{waits(false) && <span className="bad"> Replied</span>}</button>
        <button type="button" aria-pressed={byEmail} onClick={() => now({ byEmail: true })}>Email{waits(true) && <span className="bad"> Replied</span>}</button>
      </div>}</div>
    {problem ? <p role="alert" className="bad">{problem}</p> : !talk ? <p role="status" className="hint-inline">Loading messages</p> : <>
      {talk.unread.length > 0 && <p role="alert" className="bad">{unread(talk.unread)} can’t be loaded right now. Try again in a minute.</p>}
      {talk.cut && <p className="hint-inline">Only the latest are shown.</p>}
      {shown.length > 0 && <ol className="talk">{shown.map(m => <One key={m.id} said={m} />)}</ol>}
    </>}
    <form className="write" onSubmit={e => { e.preventDefault(); if (draft) send(draft); }}>
      <textarea className="f" rows={2} aria-label="New message" placeholder={byEmail ? `Email ${email}` : `Text ${phone}`} value={text} onChange={e => now({ text: e.target.value })} />
      <Button className="pill dark" disabled={waiting || !text.trim()}>{byEmail ? 'Send email' : 'Send text'}</Button>
    </form>
  </section>;
}

const unread = (ways: Said['way'][]) => {
  const names = ways.map(w => `${w.toLowerCase()}s`).join(' and ');
  return names[0]!.toUpperCase() + names.slice(1);
};

function One({ said: m }: { said: Said }) {
  const [all, setAll] = useState(false);
  const long = !!m.text && m.text.length > LONG;
  return <li className={m.html ? 'us whole' : m.fromCustomer ? '' : 'us'}>
    {m.html ? <OurEmail subject={m.subject ?? ''} html={m.html} /> : <div className="bubble">
      {m.call && <b>{spoken(m)}</b>}
      {m.text ? <p>{long && !all ? `${m.text.slice(0, LONG).trimEnd()}…` : m.text}</p> : !m.call && <p>{m.way === 'Text' ? 'A picture or an empty text' : m.subject ?? 'An empty email'}</p>}
      {long && <button type="button" className="text" onClick={() => setAll(!all)}>{all ? 'Show less' : 'Show all'}</button>}
    </div>}
    <small><time dateTime={m.at}>{moment(m.at)}</time>{m.went === 'Refused' && <strong className="bad"> Didn’t go</strong>}{m.went === 'Unsure' && <strong className="bad"> May not have gone</strong>}</small>
  </li>;
}
