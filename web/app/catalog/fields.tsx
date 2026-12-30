import { useState } from 'react';
import { DetailsPreview } from '@/app/customer/details';
import { Lines, without } from '@/app/lines';
import { find, sections, tools, type About, type Book, type Section, type Tool } from '@/lib/catalog';
import { newId, type Draft, type Item, type Of, type Tab } from '@/lib/draft';
import { IconButton } from '@/app/icon-button';

type Props<D extends Draft> = { book: Book; draft: D; change: (to: D) => void; go: (tab: Tab, id: string) => void };

export function Fields({ draft, isNew, ...rest }: Props<Draft> & { isNew: boolean }) {
  switch (draft.kind) {
    // Subtypes go inside a type that is already saved
    case 'type': return isNew ? null : <Items title="Subtypes" one="subtype" items={draft.items} change={items => rest.change({ ...draft, items })} go={rest.go} />;
    case 'subtype': return <Items title="Issues" one="issue" items={draft.items} change={items => rest.change({ ...draft, items })} go={rest.go} />;
    case 'issue': return <IssueFields {...rest} draft={draft} />;
    case 'action': return <ActionFields {...rest} draft={draft} />;
    case 'details': return <DetailsFields {...rest} draft={draft} />;
    case 'template': return <TemplateFields {...rest} draft={draft} />;
  }
}

const YesNo = ({ label, value, no = 'No', onChange }: { label: string; value: boolean; no?: string; onChange: (to: boolean) => void }) => (
  <label><span>{label}</span><select className="f" value={value ? 'yes' : 'no'} onChange={e => onChange(e.target.value === 'yes')}><option value="yes">Yes</option><option value="no">{no}</option></select></label>
);

/** The subtypes in a type, or the issues in a subtype. */
function Items({ title, one, items, change, go }: { title: string; one: string; items: Item[]; change: (to: Item[]) => void; go: (tab: Tab, id: string) => void }) {
  return (
    <div>
      <h3>{title}</h3>
      <ul className="acts">{items.map((item, n) => (
        <li key={item.id} className={item.added ? 'typing' : ''}>
          {item.added
            ? <input className="f" aria-label={`New ${one}`} placeholder={`New ${one}`} autoFocus value={item.name} onChange={e => change(items.map(i => i === item ? { ...i, name: e.target.value } : i))} />
            : <button className="open" type="button" onClick={() => go('issues', item.id)}>{item.name}</button>}
          <IconButton icon="remove" label={`Remove ${item.name || `new ${one}`}`} onClick={() => change(without(items, n))} />
        </li>))}</ul>
      <button className="pill gray more" type="button" onClick={() => change([...items, { id: newId(), name: '', added: true }])}>Add {one}</button>
    </div>);
}

function IssueFields({ book, draft, change, go }: Props<Of<'issue'>>) {
  const ids = draft.actionIds, set = (actionIds: string[]) => change({ ...draft, actionIds });
  const swap = (n: number) => set(ids.map((id, at) => at === n ? ids[n + 1]! : at === n + 1 ? ids[n]! : id));
  const row = (id: string, n: number) => (
    <li key={id}>
      <div>{find(book.actions, id)?.name}</div>
      <IconButton icon="up" label="Move up" disabled={n === 0} onClick={() => swap(n - 1)} />
      <IconButton icon="down" label="Move down" disabled={n === ids.length - 1} onClick={() => swap(n)} />
      <IconButton icon="remove" label="Remove" onClick={() => set(without(ids, n))} />
    </li>);
  return <>
    <YesNo label="Needs an action" no="No, keep it on record" value={draft.needsAction} onChange={needsAction => change({ ...draft, needsAction, actionIds: needsAction ? ids : [] })} />
    {draft.needsAction && <div>
      <h3>Proposed action</h3>
      <ul className="acts">{ids.slice(0, 1).map(row)}</ul>
      {ids.length > 1 && <><h3 className="next">Customer can swap to</h3><ul className="acts">{ids.slice(1).map((id, n) => row(id, n + 1))}</ul></>}
      <select className="f more" aria-label="Add an action" value="" onChange={e => set([...ids, e.target.value])}>
        <option value="">{ids.length ? 'Add an option' : 'Choose an action'}</option>
        {book.actions.filter(a => !ids.includes(a.id)).map(a => <option key={a.id} value={a.id}>{a.name}</option>)}
      </select>
    </div>}
    <div>
      <label><span>Details on the customer’s page (optional)</span>
        <select className="f" value={draft.detailsId ?? ''} onChange={e => change({ ...draft, detailsId: e.target.value || null })}>
          <option value="">None</option>{book.details.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}
        </select></label>
      {draft.detailsId && <div className="links under"><button type="button" onClick={() => go('details', draft.detailsId!)}>Edit template</button></div>}
    </div>
  </>;
}

function ActionFields({ book, draft, change, go }: Props<Of<'action'>>) {
  const fixes = book.issues.filter(i => i.actionIds.includes(draft.id)), template = draft.templateId;
  return <>
    <label><span>Tool</span><select className="f" value={draft.tool} onChange={e => { const tool = e.target.value as Tool; change({ ...draft, tool, templateId: tool === 'CreateEstimate' ? template : null }); }}>
      {Object.entries(tools).map(([tool, name]) => <option key={tool} value={tool}>{name}</option>)}</select></label>
    {draft.tool === 'CreateEstimate' && <div>
      <label><span>Default template (optional)</span>
        <select className="f" value={template ?? ''} onChange={e => change({ ...draft, templateId: e.target.value || null })}>
          <option value="">None</option>{book.templates.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
        </select></label>
      {template && <div className="links under"><button type="button" onClick={() => go('templates', template)}>Edit template</button></div>}
    </div>}
    {fixes.length > 0 && <div><h3>Issues it fixes</h3><div className="links">{fixes.map(i =>
      <button key={i.id} type="button" onClick={() => go('issues', i.id)}>{find(book.subtypes, i.subtypeId)?.name}: {i.name}</button>)}</div></div>}
  </>;
}

function TemplateFields({ book, draft, change, go }: Props<Of<'template'>>) {
  const used = book.actions.filter(a => a.templateId === draft.id);
  return <>
    <Lines lines={draft.lines} change={lines => change({ ...draft, lines })} />
    {used.length > 0 && <div><h3>Actions that start from it</h3><div className="links">{used.map(a =>
      <button key={a.id} type="button" onClick={() => go('actions', a.id)}>{a.name}</button>)}</div></div>}
  </>;
}

/** Builds a details template from the sections there are, and shows it as the customer will read it. */
function DetailsFields({ book, draft, change, go }: Props<Of<'details'>>) {
  const [previewing, setPreviewing] = useState(false);
  const rows = draft.sections, set = (sections: Section[]) => change({ ...draft, sections });
  const swap = (n: number) => set(rows.map((row, at) => at === n ? rows[n + 1]! : at === n + 1 ? rows[n]! : row));
  const left = (Object.keys(sections) as About[]).filter(about => !rows.some(r => r.about === about));
  const used = book.issues.filter(i => i.detailsId === draft.id);
  return <>
    <div className="views alone">{[false, true].map(to => <button key={String(to)} type="button" aria-pressed={previewing === to} onClick={() => setPreviewing(to)}>{to ? 'Preview' : 'Edit'}</button>)}</div>
    {previewing ? <DetailsPreview sections={rows.filter(r => r.text.trim())} /> : <div>
      <ul className="acts sections">{rows.map((row, n) => <li key={row.about}>
        <h3 id={row.about}>{sections[row.about]}</h3>
        <IconButton icon="up" label="Move up" disabled={n === 0} onClick={() => swap(n - 1)} />
        <IconButton icon="down" label="Move down" disabled={n === rows.length - 1} onClick={() => swap(n)} />
        <IconButton icon="remove" label={`Remove ${sections[row.about]}`} onClick={() => set(without(rows, n))} />
        <textarea className="f" rows={3} aria-labelledby={row.about} placeholder={row.about === 'WhatsIncluded' ? 'One on each line' : undefined}
          value={row.text} onChange={e => set(rows.map(r => r === row ? { ...r, text: e.target.value } : r))} />
      </li>)}</ul>
      {left.length > 0 && <select className="f more" aria-label="Add a section" value="" onChange={e => set([...rows, { about: e.target.value as About, text: '' }])}>
        <option value="">Add a section</option>{left.map(about => <option key={about} value={about}>{sections[about]}</option>)}
      </select>}
    </div>}
    {used.length > 0 && <div><h3>Issues that use it</h3><div className="links">{used.map(i =>
      <button key={i.id} type="button" onClick={() => go('issues', i.id)}>{find(book.subtypes, i.subtypeId)?.name}: {i.name}</button>)}</div></div>}
  </>;
}
