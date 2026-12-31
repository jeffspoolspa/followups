import type { Editor } from '@tiptap/react';
import { useState } from 'react';
import { DetailsPreview } from '@/app/customer/details';
import { IconButton } from '@/app/icon-button';
import { without } from '@/app/lines';
import { sections, type About, type Section } from '@/lib/catalog';
import { FormatBar } from './format-bar';
import { RichTextEditor } from './rich-text-editor';

/** Builds a details template from the sections there are, and shows it as the customer will read it. */
export function SectionsEditor({ rows, change }: { rows: Section[]; change: (to: Section[]) => void }) {
  const [previewing, setPreviewing] = useState(false);
  const [writing, setWriting] = useState<Editor | null>(null);   // the section the tools change
  const swap = (n: number) => change(rows.map((row, at) => at === n ? rows[n + 1]! : at === n + 1 ? rows[n]! : row));
  const left = (Object.keys(sections) as About[]).filter(about => !rows.some(r => r.about === about));
  return <>
    <div className="views alone">{[false, true].map(to => <button key={String(to)} type="button" aria-pressed={previewing === to} onClick={() => setPreviewing(to)}>{to ? 'Preview' : 'Edit'}</button>)}</div>
    {!previewing && <FormatBar editor={writing?.isDestroyed ? null : writing} />}
    {previewing ? <DetailsPreview sections={rows.filter(r => r.text.trim())} /> : <div>
      <ul className="acts sections">{rows.map((row, n) => <li key={row.about}>
        <h3 id={row.about}>{sections[row.about]}</h3>
        <IconButton icon="up" label="Move up" disabled={n === 0} onClick={() => swap(n - 1)} />
        <IconButton icon="down" label="Move down" disabled={n === rows.length - 1} onClick={() => swap(n)} />
        <IconButton icon="remove" label={`Remove ${sections[row.about]}`} onClick={() => change(without(rows, n))} />
        <RichTextEditor labelledBy={row.about} text={row.text} writing={setWriting} change={text => change(rows.map(r => r.about === row.about ? { ...r, text } : r))} />
      </li>)}</ul>
      {left.length > 0 && <select className="f more" aria-label="Add a section" value="" onChange={e => change([...rows, { about: e.target.value as About, text: '' }])}>
        <option value="">Add a section</option>{left.map(about => <option key={about} value={about}>{sections[about]}</option>)}
      </select>}
    </div>}
  </>;
}
