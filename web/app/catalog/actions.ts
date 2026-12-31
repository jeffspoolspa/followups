'use server';
import { addPhoto, catalog, type Answer } from '@/lib/api';
import type { Book, Edit } from '@/lib/catalog';

export async function save(version: number, edits: Edit[]): Promise<Answer<Book>> {
  return catalog({ version, edits });
}

/** Keeps a photo for a details template, and gives back its id. */
export async function keepPhoto(form: FormData): Promise<Answer<{ id: string }>> {
  const photo = form.get('photo');
  if (!(photo instanceof File)) return { problem: 'Pick a photo.' };
  return addPhoto(Buffer.from(await photo.arrayBuffer()).toString('base64'));
}
