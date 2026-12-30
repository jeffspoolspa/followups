'use client';
import { useEffect, useId, useRef, useState } from 'react';
import type { Answer } from '@/lib/api';
import { money, type ListedItem } from '@/lib/catalog';
import type { DraftLine } from '@/lib/draft';
import { items } from './items';

/** The part or service of one line. Typing looks it up live, and picking one links it. Typing again lets go of the link. */
export function ItemField({ line, set }: { line: DraftLine; set: (to: Partial<DraftLine>) => void }) {
  const [words, setWords] = useState(''), [found, setFound] = useState<Answer<ListedItem[]>>(), [at, setAt] = useState(-1);
  const list = useId(), chosen = useRef<HTMLButtonElement>(null);
  const open = words.trim().length > 1;
  const close = () => { setWords(''); setFound(undefined); setAt(-1); };

  useEffect(() => {
    if (!open) return;
    let old = false;
    const wait = setTimeout(async () => {
      const answer = await items(words).catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
      if (!old) { setFound(answer); setAt(-1); }
    }, 250);
    return () => { old = true; clearTimeout(wait); };
  }, [words, open]);
  useEffect(() => { chosen.current?.scrollIntoView({ block: 'nearest' }); }, [at]);

  const rows = found && 'got' in found ? found.got : [];
  const pick = (i: ListedItem) => { set({ item: i.name, price: i.price?.toFixed(2) ?? '', taxed: i.taxed, listed: i.link }); close(); };

  return <div className="lookup" onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget)) close(); }}>
    <input className="f" role="combobox" aria-label="Part or service" aria-expanded={open} aria-controls={list} aria-autocomplete="list" autoComplete="off"
      aria-activedescendant={at < 0 ? undefined : `${list}${at}`} placeholder="Search parts and services" value={line.item}
      onChange={e => { set({ item: e.target.value, listed: null }); setWords(e.target.value); }}
      onFocus={() => { if (!line.listed) setWords(line.item); }}
      onKeyDown={e => {
        if (!open) return;
        if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); close(); }
        if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); setAt(Math.max(0, Math.min(rows.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)))); }
        if (e.key === 'Enter') { e.preventDefault(); const row = rows[at]; if (row) pick(row); }
      }} />
    {line.item.trim() && !line.listed && !open && <small>Not picked from the list</small>}
    {open && <div className="results" id={list} role="listbox" aria-label="Parts and services">
      {!found ? <p role="status">Looking<i className="ring" /></p> : 'problem' in found ? <p role="status" className="bad">{found.problem}</p>
        : !rows.length ? <p role="status">Nothing on the list matches</p>
          : rows.map((i, n) => <button key={i.link.id} ref={n === at ? chosen : undefined} type="button" role="option" id={`${list}${n}`} aria-selected={n === at} tabIndex={-1} onMouseDown={e => e.preventDefault()} onClick={() => pick(i)}>
            <span><b>{i.name}</b>{i.code !== i.name && <small>{i.code}</small>}</span><span>{i.price === null ? 'No price' : money(i.price)}</span></button>)}
    </div>}
  </div>;
}
