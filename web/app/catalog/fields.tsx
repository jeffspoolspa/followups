import { find, money, type Book } from '@/lib/catalog';
import { newId, newLine, total, type Draft, type DraftLine, type Item, type Of, type Tab } from '@/lib/draft';
import { IconButton } from './icon-button';

type Props<D extends Draft> = { book: Book; draft: D; change: (to: D) => void; go: (tab: Tab, id: string) => void };

export function Fields({ draft, isNew, ...rest }: Props<Draft> & { isNew: boolean }) {
  switch (draft.kind) {
    // Subtypes go inside a type that is already saved
    case 'type': return isNew ? null : <Items title="Subtypes" one="subtype" items={draft.items} change={items => rest.change({ ...draft, items })} go={rest.go} />;
    case 'subtype': return <Items title="Issues" one="issue" items={draft.items} change={items => rest.change({ ...draft, items })} go={rest.go} />;
    case 'issue': return <IssueFields {...rest} draft={draft} />;
    case 'action': return <ActionFields {...rest} draft={draft} />;
    case 'template': return <TemplateFields {...rest} draft={draft} />;
  }
}

const YesNo = ({ label, value, no = 'No', onChange }: { label: string; value: boolean; no?: string; onChange: (to: boolean) => void }) => (
  <label><span>{label}</span><select className="f" value={value ? 'yes' : 'no'} onChange={e => onChange(e.target.value === 'yes')}><option value="yes">Yes</option><option value="no">{no}</option></select></label>
);

const without = <T,>(rows: T[], at: number) => rows.filter((_, n) => n !== at);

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

function IssueFields({ book, draft, change }: Props<Of<'issue'>>) {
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
  </>;
}

function ActionFields({ book, draft, change, go }: Props<Of<'action'>>) {
  const fixes = book.issues.filter(i => i.actionIds.includes(draft.id)), template = draft.templateId;
  return <>
    <YesNo label="Needs an estimate" value={draft.needsEstimate} onChange={needsEstimate => change({ ...draft, needsEstimate, templateId: needsEstimate ? template : null })} />
    {draft.needsEstimate && <div>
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
  const lines = (to: DraftLine[]) => change({ ...draft, lines: to });
  const set = (line: DraftLine, to: Partial<DraftLine>) => lines(draft.lines.map(l => l === line ? { ...l, ...to } : l));
  const used = book.actions.filter(a => a.templateId === draft.id);
  return <>
    <table>
      <thead><tr><th>Part or service</th><th className="q">Qty</th><th className="p">Price</th><th className="t">Taxed</th><th /></tr></thead>
      <tbody>{draft.lines.map((l, n) => <tr key={l.key}>
        <td><input className="f" aria-label="Part or service" value={l.item} onChange={e => set(l, { item: e.target.value })} /></td>
        <td className="q"><input className="f" aria-label="Quantity" inputMode="numeric" value={l.quantity} onChange={e => set(l, { quantity: e.target.value })} /></td>
        <td className="p"><input className="f" aria-label="Price" inputMode="decimal" value={l.price} onChange={e => set(l, { price: e.target.value })} /></td>
        <td className="t"><input type="checkbox" aria-label="Taxed" checked={l.taxed} onChange={e => set(l, { taxed: e.target.checked })} /></td>
        <td><IconButton icon="remove" label={`Remove ${l.item || 'line'}`} onClick={() => lines(without(draft.lines, n))} /></td>
      </tr>)}</tbody>
      <tfoot><tr><td colSpan={2}><button className="pill gray" type="button" onClick={() => lines([...draft.lines, newLine()])}>Add line</button></td><td className="p sum">{money(total(draft.lines))}</td><td colSpan={2} /></tr></tfoot>
    </table>
    {used.length > 0 && <div><h3>Actions that start from it</h3><div className="links">{used.map(a =>
      <button key={a.id} type="button" onClick={() => go('actions', a.id)}>{a.name}</button>)}</div></div>}
  </>;
}
