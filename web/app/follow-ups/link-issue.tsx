'use client';
import { useState } from 'react';
import { Button } from '@/app/button';
import { find, issuesOf, subtypesOf, type Book, type Named } from '@/lib/catalog';
import type { NewIssue } from '@/lib/follow-ups';

const adding = 'new';

/** Finds an issue the technician wrote in its place in the catalog, or makes that place, starting from what they picked and called it. */
export function LinkIssue({ label: called, book, typeId, subtypeId, link, add }: {
  label: string; book: Book; typeId: string | null; subtypeId: string | null; link: (catalogIssueId: string) => void; add: (made: NewIssue) => void;
}) {
  const [at, setAt] = useState({ type: typeId ?? '', subtype: subtypeId ?? '', issue: '' });
  const [names, setNames] = useState({ type: '', subtype: '', issue: called });
  const levels = [
    { level: 'type', label: 'Type', rows: book.types, on: true },
    { level: 'subtype', label: 'Subtype', rows: subtypesOf(book, at.type), on: !!at.type },
    { level: 'issue', label: 'Issue', rows: issuesOf(book, at.subtype), on: !!at.subtype },
  ] as const;
  type Level = (typeof levels)[number]['level'];

  // Nothing is in a new type or subtype yet, so what goes under it is new too
  const choose = (level: Level, id: string) => setAt(was => level === 'type' ? { type: id, subtype: id === adding ? adding : '', issue: id === adding ? adding : '' }
    : level === 'subtype' ? { ...was, subtype: id, issue: id === adding ? adding : '' } : { ...was, issue: id });
  const made = levels.filter(l => at[l.level] === adding);
  const ready = at.issue !== '' && made.every(l => names[l.level].trim());

  return <form className="link" onSubmit={e => {
    e.preventDefault();
    if (at.issue !== adding) return link(at.issue);
    const part = (level: Level, rows: Named[]) => at[level] === adding ? { id: null, name: names[level].trim() } : find(rows, at[level])!;
    add({ type: part('type', book.types), subtype: part('subtype', book.subtypes), issue: names.issue.trim() });
  }}>
    <div className="picker">{levels.map(({ level, label, rows, on }) => <div key={level}>
      <select className="f" aria-label={label} value={at[level]} disabled={!on} onChange={e => choose(level, e.target.value)}>
        <option value="" disabled>{label}</option>
        {rows.map(r => <option key={r.id} value={r.id}>{r.name}</option>)}
        <option value={adding}>New {label.toLowerCase()}</option>
      </select>
      {at[level] === adding && <input className="f" aria-label={`New ${label.toLowerCase()} name`} placeholder={`${label} name`} value={names[level]} onChange={e => setNames({ ...names, [level]: e.target.value })} />}
    </div>)}</div>
    <Button className="pill dark" disabled={!ready}>{made.length ? 'Add to catalog' : 'Link issue'}</Button>
  </form>;
}
