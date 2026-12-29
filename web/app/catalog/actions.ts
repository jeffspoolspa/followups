'use server';
import { catalog, type Answer } from '@/lib/api';
import type { Edit } from '@/lib/catalog';

export async function save(version: number, edits: Edit[]): Promise<Answer> {
  return catalog({ version, edits });
}
