import 'server-only';
import { supabase } from './supabase';

/** A link to each photo that opens for an hour, asked for as the person signed in. One that can't be opened is left out. */
export async function photoLinks(keys: string[]): Promise<Record<string, string>> {
  const { data, error } = await (await supabase()).storage.from('follow-ups').createSignedUrls(keys, 3600);
  if (error) console.error('Photos can’t be opened.', error.message);
  return Object.fromEntries((data ?? []).flatMap(p => p.path && p.signedUrl ? [[p.path, p.signedUrl]] : []));
}
