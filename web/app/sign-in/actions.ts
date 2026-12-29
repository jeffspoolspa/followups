'use server';
import { redirect } from 'next/navigation';
import { supabase } from '@/lib/supabase';

export async function signIn(_: string, form: FormData): Promise<string> {
  const { error } = await (await supabase()).auth.signInWithPassword({ email: String(form.get('email')).trim(), password: String(form.get('password')) });
  if (!error) redirect('/catalog');
  if (error.code === 'invalid_credentials') return 'That email and password don’t match.';
  if (error.status === 429) return 'Too many tries. Wait a few minutes, then try again.';
  return 'Sign-in isn’t working right now. Try again in a minute.';
}

/** Ends this browser's session only, not the same person's session in other apps. */
export async function signOut(): Promise<void> {
  await (await supabase()).auth.signOut({ scope: 'local' });
  redirect('/sign-in');
}
