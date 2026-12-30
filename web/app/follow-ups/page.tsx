import type { Metadata } from 'next';
import { Refused } from '@/app/refused';
import { catalog, followUps } from '@/lib/api';
import { stages, type Status } from '@/lib/follow-ups';
import { FollowUps } from './follow-ups';

export const metadata: Metadata = { title: 'Follow-ups' };

export default async function Page({ searchParams }: PageProps<'/follow-ups'>) {
  const { show, view, stage } = await searchParams, resolved = show === 'resolved';
  const [list, book] = await Promise.all([followUps(resolved), catalog()]);
  if ('problem' in list) return <Refused title="Follow-ups" problem={list.problem} />;
  if ('problem' in book) return <Refused title="Follow-ups" problem={book.problem} />;
  return <FollowUps start={list.got} startResolved={resolved} startBoard={view === 'board'} startStage={typeof stage === 'string' && stage in stages && stage !== 'Resolved' ? stage as Status : 'ToReview'} book={book.got} />;
}
