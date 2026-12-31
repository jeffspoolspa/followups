'use client';
import { useState } from 'react';
import { Button } from '@/app/button';
import { money } from '@/lib/catalog';
import { date, type Action, type Change, type Status, type WorkOrder } from '@/lib/follow-ups';

const stages = { Estimate: '', Scheduled: 'scheduled, ', Done: 'done, ' };

/** What an action has in ION: linked, possible matches to answer, or nothing yet. */
export function WorkOrderPart({ action: a, status, waiting, look, send }: {
  action: Action; status: Status; waiting: boolean; look: (then: (found: WorkOrder[]) => void) => void; send: (change: Change) => void;
}) {
  const [found, setFound] = useState<{ those: WorkOrder[]; possible: boolean }>();
  const reviewing = status === 'ToReview', toAdd = reviewing && a.lines && !a.needsPrice && !a.needsPicking && a.possible === 0;
  const again = status === 'InProgress' && a.notMade !== null;
  const open = (possible: boolean) => look(those => setFound({ those: possible ? those.filter(w => w.possible) : those, possible }));

  if (a.order) return <div className="part"><h3>ION</h3><div>
    <b>{reviewing || status === 'WaitingOnCustomer' ? 'Estimate' : 'Work order'} {a.order}</b>
    {a.sentThere && <p>Sent to the customer from ION {date(a.sentThere)}</p>}
    {a.canUnlink && <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'unlink', actionId: a.id })}>Unlink</Button>}
  </div></div>;
  if (a.beingMade) return <div className="part"><h3>ION</h3><span className="hint-inline">Being added to ION</span></div>;
  if (!reviewing && !(status === 'InProgress' && a.outcome)) return null;
  return <div className="part"><h3>ION</h3><div className="orders">
    {a.notMade && <p className="bad">Not added: {a.notMade}</p>}
    {a.possible > 0 && !found && <strong className="bad">{a.possible === 1 ? '1 possible match' : `${a.possible} possible matches`}</strong>}
    {found ? <>
      {!found.those.length && <p>{found.possible ? 'What was found is no longer in ION.' : 'ION has no estimates or work orders for this account in the last 12 months.'}</p>}
      <ul>{found.those.map(w => <li key={w.id}>
        <div><b>{w.work} {w.id}</b><p>{date(w.date)}, {stages[w.stage]}{w.sent && `sent to the customer ${date(w.sent)}, `}{money(w.total)}</p>
          {w.about && <p className="about">{w.about}</p>}{w.lines.length > 0 && <p>{w.lines.join(', ')}</p>}</div>
        <Button type="button" className="pill gray" disabled={waiting} aria-label={`Link ${w.work} ${w.id}`} onClick={() => send({ kind: 'order', actionId: a.id, orderId: w.id })}>Link</Button>
      </li>)}</ul>
      <div className="foot">
        {found.possible && a.possible > 0 && <Button type="button" className="pill gray" disabled={waiting} onClick={() => send({ kind: 'nomatch', actionId: a.id })}>None of these</Button>}
        <button type="button" className="text" onClick={() => setFound(undefined)}>Cancel</button>
      </div>
    </> : <div className="foot">
      {again && <Button type="button" className="pill gray" disabled={waiting} onClick={() => send({ kind: 'addorder', actionId: a.id })}>Try again</Button>}
      {a.possible > 0 && <Button type="button" className="pill gray" disabled={waiting} onClick={() => open(true)}>See {a.possible === 1 ? 'match' : 'matches'}</Button>}
      {a.possible === 0 && <Button type="button" className="text" disabled={waiting} onClick={() => open(false)}>Find in ION</Button>}
      {toAdd && <Button type="button" className="text" disabled={waiting} onClick={() => send({ kind: 'addorder', actionId: a.id })}>Add to ION</Button>}
    </div>}
  </div></div>;
}
