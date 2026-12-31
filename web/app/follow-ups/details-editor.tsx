import { useState, useTransition } from 'react';
import { SectionsEditor } from '@/app/catalog/sections-editor';
import { Button, Working } from '@/app/button';
import { find, usersOf, within, type Book, type Details, type Edit } from '@/lib/catalog';
import { emptySections, newId } from '@/lib/draft';
import type { FollowUp } from '@/lib/follow-ups';
import { saveDetails } from './actions';

/** Edits the details template some issues show, or makes them one, in place of the follow-up. It is the catalog's, so every issue that uses it changes. */
export function DetailsEditor({ book, issueIds, resolved, typing, saved, back }: {
  book: Book; issueIds: string[]; resolved: boolean; typing: (on: boolean) => void; saved: (got: { book: Book; list: FollowUp[] }) => void; back: () => void;
}) {
  const issues = book.issues.filter(i => issueIds.includes(i.id)), was = find(book.details, issues[0]?.detailsId);
  const [to, setTo] = useState<Details>(was ?? { id: newId(), name: issues[0]?.name ?? '', sections: emptySections() });
  const [changed, setChanged] = useState(false), [problem, setProblem] = useState<string>();
  const [saving, startSaving] = useTransition();
  const change = (next: Details) => { setTo(next); setChanged(true); setProblem(undefined); typing(true); };
  const others = was ? usersOf(book, was.id).filter(i => !issueIds.includes(i.id)) : [];

  const save = () => startSaving(async () => {
    const edits: Edit[] = [{ kind: 'details', ...to, retired: false }, ...(was ? [] : issues.map(i => ({ kind: 'issue', ...i, detailsId: to.id }) as const))];
    const answer = await saveDetails(book.version, edits, resolved).catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
    if ('problem' in answer) setProblem(answer.problem); else saved(answer.got);
  });

  return <Working value={saving}>
    <div className="top previewing"><button type="button" className="pill gray" onClick={() => { if (!changed || confirm('Leave without saving your changes?')) { typing(false); back(); } }}>Back to follow-up</button></div>
    {was ? <h2>{was.name}</h2> : <input className="name" aria-label="Name" placeholder="Name" value={to.name} onChange={e => change({ ...to, name: e.target.value })} />}
    <p className="hint">Saving changes this text for every customer with {[...issues, ...others].map(i => within(book, i)).join(', ')}.</p>
    <SectionsEditor rows={to.sections} change={sections => change({ ...to, sections })} />
    <div className="foot"><Button type="button" className="pill dark" disabled={!changed} onClick={save}>Save details</Button><span role="alert" className="bad">{problem}</span></div>
  </Working>;
}
