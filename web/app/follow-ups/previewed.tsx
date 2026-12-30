'use client';
import { useState } from 'react';
import { CustomerPage } from '@/app/customer/customer-page';
import type { Preview } from '@/lib/follow-ups';

/** The email and the page the customer would get, in place of the follow-up. */
export function Previewed({ seen, missing, back }: { seen: Preview; missing: string | null; back: () => void }) {
  const [page, setPage] = useState(false), [height, setHeight] = useState(700);
  return <>
    <div className="top previewing">
      <button type="button" className="pill gray" onClick={back}>Back to follow-up</button>
      <div className="views" role="group" aria-label="Preview"><button type="button" aria-pressed={!page} onClick={() => setPage(false)}>Email</button><button type="button" aria-pressed={page} onClick={() => setPage(true)}>Page</button></div>
    </div>
    {missing && <strong className="bad">{missing} before it can be sent</strong>}
    {page ? <CustomerPage notice={seen.page} /> : <div>
      <p className="subject"><span>Subject</span> {seen.email.subject}</p>
      <iframe className="email" title="Email" sandbox="allow-same-origin" srcDoc={seen.email.html} style={{ height }} onLoad={e => setHeight(e.currentTarget.contentDocument!.body.scrollHeight)} />
    </div>}
  </>;
}
