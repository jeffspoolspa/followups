import { Lines, without } from '@/app/lines';
import { find, tools, usersOf, within, type Book, type Tool } from '@/lib/catalog';
import { newId, type Draft, type Item, type Of, type Tab } from '@/lib/draft';
import { IconButton } from '@/app/icon-button';
import { SectionsEditor } from './sections-editor';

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
      <button key={i.id} type="button" onClick={() => go('issues', i.id)}>{within(book, i)}</button>)}</div></div>}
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

function DetailsFields({ book, draft, change, go }: Props<Of<'details'>>) {
  const used = usersOf(book, draft.id);
  return <>
    <SectionsEditor rows={draft.sections} change={sections => change({ ...draft, sections })} />
    {used.length > 0 && <div><h3>Issues that use it</h3><div className="links">{used.map(i =>
      <button key={i.id} type="button" onClick={() => go('issues', i.id)}>{within(book, i)}</button>)}</div></div>}
  </>;
}
