import 'server-only';

/** A missing setting fails by name. */
export function needed(name: 'API_URL' | 'SUPABASE_URL' | 'SUPABASE_PUBLISHABLE_KEY'): string {
  const value = process.env[name];
  if (!value) throw new Error(`Set ${name}.`);
  return value;
}
