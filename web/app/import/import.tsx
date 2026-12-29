'use client';
import Link from 'next/link';
import { useActionState } from 'react';
import { bringIn } from './actions';

/** Brings follow-ups in from Airtable. Goes away after the switch. */
export function Import() {
  const [answer, submit, busy] = useActionState(async (_: unknown, form: FormData) => bringIn(await (form.get('file') as File).text()), null);
  return (
    <form className="panel signin" action={submit}>
      <h1>Import follow-ups</h1>
      <label><span>File</span><input type="file" name="file" accept=".json" required /></label>
      <p role="alert">{answer && 'problem' in answer ? answer.problem : ''}</p>
      {answer && 'got' in answer && <p role="status">{said(answer.got)} <Link href="/follow-ups">See them</Link></p>}
      <button className="pill dark" disabled={busy}>{busy ? 'Importing' : 'Import'}</button>
    </form>
  );
}

const said = ({ added, already }: { added: number; already: number }) =>
  `${added} added.${already ? ` ${already} ${already === 1 ? 'was' : 'were'} already here.` : ''}`;
