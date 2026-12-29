import type { Metadata } from 'next';
import { Refused } from '@/app/refused';
import { catalog } from '@/lib/api';
import { tabs, type Tab } from '@/lib/draft';
import { Catalog } from './catalog';

export const metadata: Metadata = { title: 'Catalog' };

export default async function Page({ searchParams }: PageProps<'/catalog'>) {
  const { tab } = await searchParams;
  const answer = await catalog();
  if ('problem' in answer) return <Refused title="Catalog" problem={answer.problem} />;
  return <Catalog start={answer.got} startTab={typeof tab === 'string' && Object.hasOwn(tabs, tab) ? tab as Tab : 'issues'} />;
}
