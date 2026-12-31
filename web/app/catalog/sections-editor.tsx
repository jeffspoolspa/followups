import { useState } from 'react';
import { DetailsPreview } from '@/app/customer/details';
import { IconButton } from '@/app/icon-button';
import { without } from '@/app/lines';
import { sections, type About, type Section } from '@/lib/catalog';

/** Builds a details template from the sections there are, and shows it as the customer will read it. */
export function SectionsEditor({ rows, change }: { rows: Section[]; change: (to: Section[]) => void }) {
  const [previewing, setPreviewing] = useState(false);
  const swap = (n: number) => change(rows.map((row, at) => at === n ? rows[n + 1]! : at === n + 1 ? rows[n]! : row));
  const left = (Object.keys(sections) as About[]).filter(about => !rows.some(r => r.about === about));
  return <>
    <div className="views alone">{[false, true].map(to => <button key={String(to)} type="button" aria-pressed={previewing === to} onClick={() => setPreviewing(to)}>{to ? 'Preview' : 'Edit'}</button>)}</div>
    {previewing ? <DetailsPreview sections={rows.filter(r => r.text.trim())} /> : <div>
      <ul className="acts sections">{rows.map((row, n) => <li key={row.about}>
        <h3 id={row.about}>{sections[row.about]}</h3>
        <IconButton icon="up" label="Move up" disabled={n === 0} onClick={() => swap(n - 1)} />
        <IconButton icon="down" label="Move down" disabled={n === rows.length - 1} onClick={() => swap(n)} />
        <IconButton icon="remove" label={`Remove ${sections[row.about]}`} onClick={() => change(without(rows, n))} />
        <textarea className="f" rows={3} aria-labelledby={row.about} placeholder={row.about === 'WhatsIncluded' ? 'One on each line' : undefined}
          value={row.text} onChange={e => change(rows.map(r => r === row ? { ...r, text: e.target.value } : r))} />
      </li>)}</ul>
      {left.length > 0 && <select className="f more" aria-label="Add a section" value="" onChange={e => change([...rows, { about: e.target.value as About, text: '' }])}>
        <option value="">Add a section</option>{left.map(about => <option key={about} value={about}>{sections[about]}</option>)}
      </select>}
    </div>}
  </>;
}
