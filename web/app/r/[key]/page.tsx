import type { Metadata } from 'next';
import { CustomerPage } from '@/app/customer/customer-page';
import { customerLink } from '@/lib/api';
import css from '@/app/customer/customer-page.module.css';
import { answer } from './actions';

// The key in the address is what opens the page, so no other site is told it
export const metadata: Metadata = { title: 'Service follow-up', referrer: 'no-referrer', robots: { index: false, follow: false } };

export default async function Link({ params }: { params: Promise<{ key: string }> }) {
  const { key } = await params;
  const found = await customerLink(key);
  if ('problem' in found) return <main className={css.alone}><section className={css.card}><h2>{found.problem}</h2><p>Call or text us at (912) 554-0636 and we will help.</p></section></main>;
  return <main className={css.alone}><CustomerPage notice={found.got} answer={answer.bind(null, key)} /></main>;
}
