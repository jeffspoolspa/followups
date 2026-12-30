'use server';
import { findItems, type Answer } from '@/lib/api';
import type { ListedItem } from '@/lib/catalog';

export async function items(words: string): Promise<Answer<ListedItem[]>> {
  return findItems(words);
}
