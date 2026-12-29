import { money } from '@/lib/catalog';
import { newLine, total, type DraftLine } from '@/lib/draft';
import { IconButton } from './icon-button';

export const without = <T,>(rows: T[], at: number) => rows.filter((_, n) => n !== at);

/** Parts and services, in a template or on an estimate. */
export function Lines({ lines, change }: { lines: DraftLine[]; change: (to: DraftLine[]) => void }) {
  const set = (line: DraftLine, to: Partial<DraftLine>) => change(lines.map(l => l === line ? { ...l, ...to } : l));
  return (
    <table>
      <thead><tr><th>Part or service</th><th className="q">Qty</th><th className="p">Price</th><th className="t">Taxed</th><th /></tr></thead>
      <tbody>{lines.map((l, n) => <tr key={l.key}>
        <td><input className="f" aria-label="Part or service" value={l.item} onChange={e => set(l, { item: e.target.value })} /></td>
        <td className="q"><input className="f" aria-label="Quantity" inputMode="numeric" value={l.quantity} onChange={e => set(l, { quantity: e.target.value })} /></td>
        <td className="p"><input className="f" aria-label="Price" inputMode="decimal" value={l.price} onChange={e => set(l, { price: e.target.value })} /></td>
        <td className="t"><input type="checkbox" aria-label="Taxed" checked={l.taxed} onChange={e => set(l, { taxed: e.target.checked })} /></td>
        <td><IconButton icon="remove" label={`Remove ${l.item || 'line'}`} onClick={() => change(without(lines, n))} /></td>
      </tr>)}</tbody>
      <tfoot><tr><td colSpan={2}><button className="pill gray" type="button" onClick={() => change([...lines, newLine()])}>Add line</button></td><td className="p sum">{money(total(lines))}</td><td colSpan={2} /></tr></tfoot>
    </table>);
}
