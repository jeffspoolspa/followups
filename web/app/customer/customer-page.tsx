'use client';
import { useState } from 'react';
import { money } from '@/lib/catalog';
import type { Notice } from '@/lib/follow-ups';
import css from './customer-page.module.css';

const items = (n: number) => `${n} item${n === 1 ? '' : 's'}`;

/** The page a follow-up’s link will open. Only the office’s preview shows it so far, so its button does nothing. */
export function CustomerPage({ notice }: { notice: Notice }) {
  const all = notice.groups.flatMap(g => g.items);
  const [theirs, setTheirs] = useState<string[]>([]);   // what the customer will handle
  const ours = all.filter(i => !theirs.includes(i.actionId)), total = ours.reduce((sum, i) => sum + (i.price ?? 0), 0);
  const [year, month, date] = notice.visitDate.split('-');
  return (
    <div className={css.page}>
      <div className={css.pills}><span>Jeff’s Pool &amp; Spa Service</span><span>Call Us: (912) 554-0636</span></div>
      <section className={`${css.card} ${css.visit}`}>
        <h2>Service follow-up</h2>
        <dl>
          <div><dt>Account ID</dt><dd>{notice.accountId}</dd></div>
          <div><dt>Visit date</dt><dd>{`${month}/${date}/${year}`}</dd></div>
          {notice.technician && <div><dt>Technician</dt><dd>{notice.technician}</dd></div>}
        </dl>
      </section>
      <div className={css.cols}>
        <section className={css.card}>
          <h3>Issues reported</h3>
          <ul>{all.map((i, n) => <li key={i.actionId} className={css.issue}><b><em>{n + 1}</em>{i.name}</b><span>{i.reported}</span><p>Recommended: <strong>{i.nextStep}</strong></p></li>)}</ul>
        </section>
        <section className={css.card}>
          <h3>Recommended parts and services</h3>
          <ul className={css.offers}>{all.map((i, n) => {
            const on = !theirs.includes(i.actionId);
            return <li key={i.actionId} className={on ? '' : css.off}>
              <label><input type="checkbox" checked={on} onChange={() => setTheirs(on ? [...theirs, i.actionId] : theirs.filter(id => id !== i.actionId))} /><em>{n + 1}</em><span>{i.nextStep}</span></label>
              <b>{i.price === null ? 'No price yet' : money(i.price)}</b>
            </li>;
          })}</ul>
          <div className={css.tally}><div><span>We will handle</span><b>{items(ours.length)}</b></div><div><span>You will handle</span><b>{items(theirs.length)}</b></div></div>
          <div className={css.total}><span>Total{ours.some(i => i.taxed) && ' plus tax'}</span><b>{money(total)}</b></div>
          <button type="button" className={css.ok} aria-disabled="true" title="Off in the preview">{ours.length ? `Approve ${items(ours.length)}` : `Handle ${all.length > 1 ? `all ${all.length} items` : 'this item'} myself`}</button>
        </section>
      </div>
    </div>);
}
