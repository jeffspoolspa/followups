'use client';
import { useEffect, useState } from 'react';
import { photos } from './actions';

/** What the technician attached to an issue. Each holds its place until its link comes. */
export function Photos({ keys }: { keys: string[] }) {
  const [links, setLinks] = useState<Record<string, string>>();
  const all = keys.join('\n');
  useEffect(() => {
    let gone = false;
    photos(all.split('\n')).catch(() => ({})).then(got => { if (!gone) setLinks(got); });
    return () => { gone = true; };
  }, [all]);
  if (links && !keys.some(k => links[k])) return <p className="hint">The photos can’t be opened right now.</p>;
  return <div className="photos">{keys.map((k, n) => {
    const link = links?.[k];
    if (!link) return links ? null : <i key={k} />;
    if (!k.endsWith('.jpg')) return <video key={k} src={link} controls preload="metadata" aria-label={`Video ${n + 1} of ${keys.length}`} />;
    return <a key={k} href={link} target="_blank" rel="noreferrer"><img src={link} alt={`Open photo ${n + 1} of ${keys.length}`} loading="lazy" /></a>;
  })}</div>;
}
