import Link from 'next/link';
import { LinkRing } from './button';

/** The page's title, beside the other page's. */
export const Pages = ({ on, mayLeave }: { on: 'follow-ups' | 'catalog'; mayLeave: () => boolean }) => (
  <h1>{([['follow-ups', 'Follow-ups'], ['catalog', 'Catalog']] as const).map(([page, name]) => page === on
    ? <span key={page}>{name}</span>
    : <Link key={page} href={`/${page}`} prefetch={false} onNavigate={e => { if (!mayLeave()) e.preventDefault(); }}>{name}<LinkRing /></Link>)}</h1>
);
