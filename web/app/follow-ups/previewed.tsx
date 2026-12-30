'use client';
import { useState } from 'react';
import { CustomerPage } from '@/app/customer/customer-page';
import type { Preview } from '@/lib/follow-ups';

/** The email and the page the customer would get, in place of the follow-up, and where it is sent from. */
export function Previewed({ seen, missing, busy, said, send, back }: { seen: Preview; missing: string | null; busy: boolean; said?: string; send: (to: string) => void; back: () => void }) {
  const [to, setTo] = useState(seen.to ?? ''), [sure, setSure] = useState(false);
  const [page, setPage] = useState(false), [height, setHeight] = useState(700);
  return <>
    <div className="top previewing">
      <button type="button" className="pill gray" onClick={back}>Back to follow-up</button>
      <div className="views" role="group" aria-label="Preview"><button type="button" aria-pressed={!page} onClick={() => setPage(false)}>Email</button><button type="button" aria-pressed={page} onClick={() => setPage(true)}>Page</button></div>
    </div>
    {missing ? <strong className="bad">{missing} before it can be sent</strong> : <form className="card sending" onSubmit={e => { e.preventDefault(); if (sure) send(to.trim()); else setSure(true); }}>
      <label><span>Send to</span><input className="f" type="email" required value={to} readOnly={sure} onChange={e => setTo(e.target.value)} /></label>
      {sure ? <><p>This emails the customer now and can’t be unsent.</p><div className="foot">
        <button className="pill dark" disabled={busy}>{busy ? 'Sending' : 'Send now'}</button><button type="button" className="pill gray" disabled={busy} onClick={() => setSure(false)}>Cancel</button></div></>
        : <><button className="pill dark">Send</button>{!seen.to && <p className="hint">No email address was found in ION.</p>}</>}
      {said && <p role="alert" className="bad">{said}</p>}
    </form>}
    {page ? <CustomerPage notice={seen.page} /> : <div>
      <p className="subject"><span>Subject</span> {seen.email.subject}</p>
      <iframe className="email" title="Email" sandbox="allow-same-origin" srcDoc={seen.email.html} style={{ height }} onLoad={e => setHeight(e.currentTarget.contentDocument!.body.scrollHeight)} />
    </div>}
  </>;
}
