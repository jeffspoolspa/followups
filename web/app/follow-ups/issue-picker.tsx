'use client';
import { useState } from 'react';
import { find, issuesOf, subtypesOf, type Book, type Named } from '@/lib/catalog';

/** Type, then subtype, then issue. */
export function IssuePicker({ book, value, pick }: { book: Book; value: string; pick: (id: string) => void }) {
  const was = find(book.subtypes, find(book.issues, value)?.subtypeId);
  const [type, setType] = useState(was?.typeId ?? ''), [subtype, setSubtype] = useState(was?.id ?? '');
  const choose = (label: string, rows: Named[], chosen: string, to: (id: string) => void) => (
    <select className="f" aria-label={label} value={chosen} onChange={e => to(e.target.value)}>
      <option value="" disabled>{label}</option>{rows.map(r => <option key={r.id} value={r.id}>{r.name}</option>)}
    </select>);
  return <div className="picker">
    {choose('Type', book.types, type, id => { setType(id); setSubtype(''); pick(''); })}
    {choose('Subtype', subtypesOf(book, type), subtype, id => { setSubtype(id); pick(''); })}
    {choose('Issue', issuesOf(book, subtype), value, pick)}
  </div>;
}
