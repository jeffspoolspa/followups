import type { Metadata } from 'next';
import { Refused } from '@/app/refused';
import { catalog } from '@/lib/api';
import { Import } from './import';

export const metadata: Metadata = { title: 'Import' };

export default async function Page() {
  const book = await catalog();
  return 'problem' in book ? <Refused title="Import" problem={book.problem} /> : <Import />;
}
