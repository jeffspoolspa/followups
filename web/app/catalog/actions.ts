'use server';
import { catalog, type Answer } from '@/lib/api';
import type { Book, Edit } from '@/lib/catalog';

export async function save(version: number, edits: Edit[]): Promise<Answer<Book>> {
  return catalog({ version, edits });
}
