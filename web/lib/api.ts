import 'server-only';
import { redirect } from 'next/navigation';
import type { Book, Edit } from './catalog';
import { needed } from './needed';
import { supabase } from './supabase';

export type Answer = { book: Book } | { problem: string } | { notOffice: true };

/** Reads the catalogs, or saves the edits and reads them back. The API checks the token and who it belongs to. */
export async function catalog(save?: { version: number; edits: Edit[] }): Promise<Answer> {
  const { data } = await (await supabase()).auth.getSession();
  if (!data.session) return signedOut(save);

  let answer: Response;
  try {
    answer = await fetch(new URL('/api/catalog', needed('API_URL')), {
      method: save ? 'POST' : 'GET',
      headers: { authorization: `Bearer ${data.session.access_token}`, 'content-type': 'application/json' },
      body: save && JSON.stringify(save),
      cache: 'no-store',
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    return { problem: 'The catalog can’t be reached right now. Try again in a minute.' };
  }
  if (answer.status === 401) return signedOut(save);
  if (answer.status === 403) return { notOffice: true };
  if (answer.ok) return { book: await answer.json() as Book };
  const why = await answer.json().catch(() => null) as { problem?: string } | null;
  return { problem: why?.problem ?? 'Something went wrong. Try again in a minute.' };
}

function signedOut(save: unknown): Answer {
  if (!save) redirect('/sign-in');
  return { problem: 'You’ve been signed out. Sign in again in a new tab, then save.' };
}
