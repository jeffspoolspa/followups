'use client';
import { useState } from 'react';
import { CustomerPage } from '@/app/customer/customer-page';
import type { Preview } from '@/lib/follow-ups';

const views = ['Email', 'Text', 'Page'] as const;

/** The email, the text and the page the customer would get, in place of the follow-up, and where it is sent from. */
export function Previewed({ seen, missing, busy, said, send, back }: { seen: Preview; missing: string | null; busy: boolean; said?: string; send: (to: string | null, phone: string | null) => void; back: () => void }) {
  const [to, setTo] = useState(seen.to ?? ''), [phone, setPhone] = useState(seen.phone ?? ''), [sure, setSure] = useState(false);
  const [view, setView] = useState<(typeof views)[number]>('Email'), [height, setHeight] = useState(700);
  const email = to.trim() || null, mobile = phone.trim() || null, missed = [!seen.to && 'email address', !seen.phone && 'phone number'].filter(Boolean).join(' or ');
  return <>
    <div className="top previewing">
      <button type="button" className="pill gray" onClick={back}>Back to follow-up</button>
      <div className="views" role="group" aria-label="Preview">{views.map(v => <button key={v} type="button" aria-pressed={view === v} onClick={() => setView(v)}>{v}</button>)}</div>
    </div>
    {missing ? <strong className="bad">{missing} before it can be sent</strong> : <form className="card sending" onSubmit={e => { e.preventDefault(); if (sure) send(email, mobile); else setSure(true); }}>
      <label><span>Email to</span><input className="f" type="email" required={!mobile} value={to} readOnly={sure} onChange={e => setTo(e.target.value)} /></label>
      <label><span>Text to</span><input className="f" type="tel" required={!email} value={phone} readOnly={sure} onChange={e => setPhone(e.target.value)} /></label>
      {sure ? <><p>This {email && mobile ? 'emails and texts' : email ? 'emails' : 'texts'} the customer now and can’t be unsent.</p><div className="foot">
        <button className="pill dark" disabled={busy}>{busy ? 'Sending' : 'Send now'}</button><button type="button" className="pill gray" disabled={busy} onClick={() => setSure(false)}>Cancel</button></div></>
        : <><button className="pill dark">Send</button><p className="hint">{missed ? `No ${missed} was found in ION. ` : ''}Leave one empty to use only the other.</p></>}
      {said && <p role="alert" className="bad">{said}</p>}
    </form>}
    {view === 'Page' ? <CustomerPage notice={seen.page} /> : view === 'Text' ? <p className="text-message">{seen.text}</p> : <div>
      <p className="subject"><span>Subject</span> {seen.email.subject}</p>
      <iframe className="email" title="Email" sandbox="allow-same-origin" srcDoc={seen.email.html} style={{ height }} onLoad={e => setHeight(e.currentTarget.contentDocument!.body.scrollHeight)} />
    </div>}
  </>;
}
