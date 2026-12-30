'use server';
import { customerLink, type Answer } from '@/lib/api';
import type { Notice } from '@/lib/follow-ups';

export async function answer(key: string, approved: string[], denied: string[]): Promise<Answer<Notice>> {
  return customerLink(key, { approved, denied });
}
