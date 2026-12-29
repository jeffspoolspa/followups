'use server';
import { importFile, type Answer } from '@/lib/api';

export async function bringIn(file: string): Promise<Answer<{ added: number; already: number }>> {
  let read: object;
  try { read = JSON.parse(file); } catch { return { problem: 'That isn’t an import file.' }; }
  return importFile(read);
}
