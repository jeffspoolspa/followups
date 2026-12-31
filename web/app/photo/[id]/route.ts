import { needed } from '@/lib/needed';

/** A photo in a details template. It never changes, so the browser can keep it. */
export async function GET(_: Request, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const photo = await fetch(new URL(`/api/details-photos/${encodeURIComponent(id)}`, needed('API_URL')), { cache: 'no-store', signal: AbortSignal.timeout(15_000) }).catch(() => null);
  if (!photo?.ok) return new Response(null, { status: photo?.status === 404 ? 404 : 502 });
  return new Response(photo.body, { headers: { 'content-type': 'image/jpeg', 'cache-control': 'public, max-age=31536000, immutable' } });
}
