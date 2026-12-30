'use client';
import { useRef, useState, useTransition } from 'react';
import type { Answer } from '@/lib/api';
import { money } from '@/lib/catalog';
import type { Item, Notice } from '@/lib/follow-ups';
import css from './customer-page.module.css';

const items = (n: number) => `${n} item${n === 1 ? '' : 's'}`;
const total = (some: Item[]) => <div className={css.total}><span>Total{some.some(i => i.taxed) && ' plus tax'}</span><b>{money(some.reduce((sum, i) => sum + (i.price ?? 0), 0))}</b></div>;

/** The page a follow-up’s link opens. The office’s preview shows it without `answer`, so nothing is sent from there. */
export function CustomerPage({ notice: start, answer }: { notice: Notice; answer?: (approved: string[], denied: string[]) => Promise<Answer<Notice>> }) {
  const [notice, setNotice] = useState(start);
  const all = notice.groups.flatMap(g => g.items).filter(i => !i.answer);
  const [theirs, setTheirs] = useState<string[]>([]);   // what the customer will handle
  const [problem, setProblem] = useState<string>();
  const [sending, startSending] = useTransition();
  const agree = useRef<HTMLDialogElement>(null);
  const ours = all.filter(i => !theirs.includes(i.actionId)), mine = all.filter(i => theirs.includes(i.actionId));
  const [year, month, date] = notice.visitDate.split('-');

  const send = () => startSending(async () => {
    agree.current?.close();
    setProblem(undefined);
    const got = await answer!(ours.map(i => i.actionId), mine.map(i => i.actionId)).catch(() => ({ problem: 'This didn’t go through. Check your connection and try again.' }));
    if ('problem' in got) return setProblem(got.problem);
    setNotice(got.got);
    scrollTo(0, 0);
  });

  return (
    <div className={css.page}>
      <div className={css.pills}><span>Jeff’s Pool &amp; Spa Service</span><a href="tel:+19125540636">Call Us: (912) 554-0636</a></div>
      <section className={`${css.card} ${css.visit}`}>
        <h2>Service follow-up</h2>
        <dl>
          <div><dt>Account ID</dt><dd>{notice.accountId}</dd></div>
          <div><dt>Visit date</dt><dd>{`${month}/${date}/${year}`}</dd></div>
          {notice.technician && <div><dt>Technician</dt><dd>{notice.technician}</dd></div>}
        </dl>
      </section>
      {all.length ? <div className={css.cols}>
        <section className={css.card}>
          <h3>Issues reported</h3>
          <ul>{all.map((i, n) => <li key={i.actionId} className={css.issue}><b><em>{n + 1}</em>{i.name}</b><span>{i.reported}</span><p>Recommended: <strong>{i.nextStep}</strong></p></li>)}</ul>
        </section>
        <section className={css.card}>
          <h3>Recommended parts and services</h3>
          <ul className={css.offers}>{all.map((i, n) => {
            const on = !theirs.includes(i.actionId);
            return <li key={i.actionId} className={on ? '' : css.off}>
              <label><input type="checkbox" checked={on} disabled={sending} onChange={() => setTheirs(on ? [...theirs, i.actionId] : theirs.filter(id => id !== i.actionId))} /><em>{n + 1}</em><span>{i.nextStep}</span></label>
              <b>{i.price === null ? 'No price yet' : money(i.price)}</b>
            </li>;
          })}</ul>
          <div className={css.tally} aria-live="polite"><div><span>We will handle</span><b>{items(ours.length)}</b></div><div><span>You will handle</span><b>{items(mine.length)}</b></div></div>
          {total(ours)}
          {problem && <p role="alert" className={css.problem}>{problem}</p>}
          <button type="button" className={css.ok} disabled={sending} aria-disabled={!answer} title={answer ? undefined : 'Off in the preview'}
            onClick={() => { if (answer) { if (mine.length) agree.current?.showModal(); else send(); } }}>
            {sending ? <>Sending<i className="ring" /></> : ours.length ? `Approve ${items(ours.length)}` : `Handle ${all.length > 1 ? `all ${all.length} items` : 'this item'} myself`}</button>
        </section>
      </div> : <Answered notice={notice} />}
      <dialog ref={agree} className={css.agree} aria-labelledby="agree">
        <h3 id="agree">You will handle {items(mine.length)}</h3>
        <ul>{mine.map(i => <li key={i.actionId}>{i.name}: {i.reported}</li>)}</ul>
        <p>{mine.length > 1 ? notice.handlingMany : notice.handlingOne}</p>
        <div className={css.two}>
          <button type="button" onClick={() => agree.current?.close()}>Go back</button>
          <button type="button" className={css.ok} onClick={send}>{ours.length ? `Agree and approve ${items(ours.length)}` : 'Agree'}</button>
        </div>
      </dialog>
    </div>);
}

function Answered({ notice }: { notice: Notice }) {
  const all = notice.groups.flatMap(g => g.items), approved = all.filter(i => i.answer === 'Approved'), denied = all.filter(i => i.answer === 'Denied');
  return (
    <section className={css.card} role="status">
      <h2>Thank you</h2>
      {approved.length > 0 && <><h3>Approved</h3><ul className={css.offers}>{approved.map(i => <li key={i.actionId}><span>{i.nextStep}</span><b>{money(i.price ?? 0)}</b></li>)}</ul>
        {total(approved)}<p>Our office will contact you to schedule.</p></>}
      {denied.length > 0 && <><h3>You will handle</h3><ul className={css.offers}>{denied.map(i => <li key={i.actionId}><span>{i.name}: {i.reported}</span></li>)}</ul>
        <p>{denied.length > 1 ? notice.handlingMany : notice.handlingOne}</p></>}
      <p>To change anything, call or text us at (912) 554-0636.</p>
    </section>);
}
