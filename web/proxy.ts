import { createServerClient } from '@supabase/ssr';
import { NextResponse, type NextRequest } from 'next/server';
import { needed } from './lib/needed';

/** Open without signing in: the sign-in page, and a customer's own page, where the key in the link is what lets them in, with the details photos on it. */
const open = (path: string) => path === '/sign-in' || path.startsWith('/r/') || path.startsWith('/photo/');

/** Keeps the Supabase session fresh, and sends anyone without one to sign in. The API decides who is office staff. */
export async function proxy(request: NextRequest) {
  let response = NextResponse.next({ request });
  const supabase = createServerClient(needed('SUPABASE_URL'), needed('SUPABASE_PUBLISHABLE_KEY'), {
    cookies: {
      getAll: () => request.cookies.getAll(),
      setAll: (changed, headers) => {
        for (const { name, value } of changed) request.cookies.set(name, value);
        response = NextResponse.next({ request });
        for (const { name, value, options } of changed) response.cookies.set(name, value, options);
        for (const [name, value] of Object.entries(headers)) response.headers.set(name, value);
      },
    },
  });
  const { data } = await supabase.auth.getClaims();
  // A save (POST) goes through and says so itself, so what was typed isn't lost
  if (data?.claims || open(request.nextUrl.pathname) || request.method !== 'GET') return response;

  const away = NextResponse.redirect(new URL('/sign-in', request.url));
  for (const cookie of response.cookies.getAll()) away.cookies.set(cookie);
  return away;
}

export const config = { matcher: '/((?!_next/static|_next/image|favicon.ico).*)' };
