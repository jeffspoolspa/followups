import 'server-only';
import { createServerClient } from '@supabase/ssr';
import { cookies } from 'next/headers';
import { needed } from './needed';

export async function supabase() {
  const jar = await cookies();
  return createServerClient(needed('SUPABASE_URL'), needed('SUPABASE_PUBLISHABLE_KEY'), {
    cookies: {
      getAll: () => jar.getAll(),
      setAll: changed => {
        // A page can't set cookies while it renders. proxy.ts has already refreshed them by then.
        try { for (const { name, value, options } of changed) jar.set(name, value, options); } catch {}
      },
    },
  });
}
