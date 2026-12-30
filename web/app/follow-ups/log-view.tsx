import { clock, date, type Visit, type VisitLog } from '@/lib/follow-ups';

/** What the technician recorded at the visit, in place of the follow-up. */
export function LogView({ title, visit, logs, back }: { title: string; visit?: Visit; logs: VisitLog[]; back: () => void }) {
  return <>
    <div className="top previewing">
      <button type="button" className="pill gray" onClick={back}>Back to follow-up</button>
    </div>
    <div><h2>{title}</h2>{visit && <p className="hint">{date(visit.date)}, {visit.technician}</p>}</div>
    {!logs.length && <p className="hint">ION has no log for this visit yet.</p>}
    {logs.map((l, n) => <section key={n} className="card log">
      <div className="top"><h3>{l.body}</h3>{l.in && <span className="when">{clock(l.in)}{l.out && ` to ${clock(l.out)}`}</span>}</div>
      {l.notDone && <p className="bad">Not serviced: {l.notDone}</p>}
      {l.note && <div><h4>Technician’s note</h4><p>{l.note}</p></div>}
      {l.photos.length > 0 && <div><h4>Photos</h4><div className="photos">{l.photos.map((p, at) =>
        <a key={p.url} href={p.url} target="_blank" rel="noreferrer"><img src={p.thumbnail} alt={`Open photo ${at + 1} of ${l.photos.length}`} loading="lazy" /></a>)}</div></div>}
      {l.chemicals.length > 0 && <div><h4>Used</h4><ul>{l.chemicals.map((c, at) => <li key={at} className="top"><span>{c.name}</span><b>{c.quantity}</b></li>)}</ul></div>}
      {l.readings.length > 0 && <div><h4>Readings</h4><dl className="readings">{l.readings.map((r, at) => <div key={at}><dt>{r.label}</dt><dd>{r.value}</dd></div>)}</dl></div>}
    </section>)}
  </>;
}
