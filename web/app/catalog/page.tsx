import type { Metadata } from 'next';
import { signOut } from '@/app/sign-in/actions';
import { catalog } from '@/lib/api';
import { tabs, type Tab } from '@/lib/draft';
import { Catalog } from './catalog';

export const metadata: Metadata = { title: 'Catalog' };

export default async function Page({ searchParams }: PageProps<'/catalog'>) {
  const { tab } = await searchParams;
  const answer = await catalog();
  if ('book' in answer) return <Catalog start={answer.book} startTab={typeof tab === 'string' && Object.hasOwn(tabs, tab) ? tab as Tab : 'issues'} />;
  return (
    <form className="panel signin" action={signOut}>
      <h1>Catalog</h1>
      <p role="alert">{'problem' in answer ? answer.problem : 'This account isn’t on the office list.'}</p>
      <button className="pill dark">Sign out</button>
    </form>
  );
}
