'use client';
import { useState } from 'react';

/** An email we made, as the customer sees it. Nothing in it can be pressed: its link is the customer's own. */
export function OurEmail({ subject, html }: { subject: string; html: string }) {
  const [height, setHeight] = useState(700);
  return <>
    <p className="subject"><span>Subject</span> {subject}</p>
    <iframe className="email" title="Email" inert sandbox="allow-same-origin" srcDoc={html} style={{ height }} onLoad={e => setHeight(e.currentTarget.contentDocument!.body.scrollHeight)} />
  </>;
}
