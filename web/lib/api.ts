import 'server-only';
import { redirect } from 'next/navigation';
import type { Book, Edit, ListedItem, Named } from './catalog';
import type { Change, Draft, FollowUp, FoundVisit, New, Notice, Preview, Talk, Task, VisitLog, WorkOrder } from './follow-ups';
import { needed } from './needed';
import { supabase } from './supabase';

export type Refused = { problem: string; notOffice?: boolean };
export type Answer<T> = { got: T } | Refused;

/** Reads the catalogs, or saves the edits and reads them back. */
export const catalog = (save?: { version: number; edits: Edit[] }) => call<Book>('/api/catalog', save);

export const addPhoto = (jpeg: string) => call<{ id: string }>('/api/details-photos', { jpeg });

export const followUps = (resolved: boolean) => call<FollowUp[]>(`/api/follow-ups?resolved=${resolved}`);
export const addFollowUp = (added: New) => call<{ id: string }>('/api/follow-ups', added);
export const changeFollowUp = (id: string, version: number, change: Change) => call<{ id: string }>(`/api/follow-ups/${encodeURIComponent(id)}`, { version, change });
export const previewFollowUp = (id: string) => call<Preview>(`/api/follow-ups/${encodeURIComponent(id)}/preview`);
export const findWorkOrders = (id: string, actionId: string) => call<WorkOrder[]>(`/api/follow-ups/${encodeURIComponent(id)}/actions/${encodeURIComponent(actionId)}/work-orders`);
export const findVisits = (id: string) => call<FoundVisit[]>(`/api/follow-ups/${encodeURIComponent(id)}/visits`);
export const findVisitsToMove = (id: string) => call<FoundVisit[]>(`/api/follow-ups/${encodeURIComponent(id)}/visits-to-move`);
export const findTasks = (id: string) => call<Task[]>(`/api/follow-ups/${encodeURIComponent(id)}/tasks`);
/** The linked visit's, or that of the visit an action was started with. */
export const visitLog = (id: string, actionId?: string) => call<VisitLog[]>(`/api/follow-ups/${encodeURIComponent(id)}/visit-log${actionId ? `?actionId=${encodeURIComponent(actionId)}` : ''}`);
export const conversation = (id: string) => call<Talk>(`/api/follow-ups/${encodeURIComponent(id)}/conversation`);
export const sawConversation = (id: string, upTo: Talk['upTo']) => call<{ id: string; replied: boolean }>(`/api/follow-ups/${encodeURIComponent(id)}/conversation/seen`, upTo);
export const writeMessage = (id: string, draft: Draft) => call<{ id: string }>(`/api/follow-ups/${encodeURIComponent(id)}/messages`, draft);
export const technicians = () => call<Named[]>('/api/technicians');
export const findItems = (words: string) => call<ListedItem[]>(`/api/parts-and-services?words=${encodeURIComponent(words)}`);
export const importFile = (file: object) => call<{ added: number; already: number }>('/api/import', file);

/** The customer's page. Nobody is signed in: the key in their link is what the API checks. */
export const customerLink = (key: string, answers?: { approved: string[]; denied: string[] }) => ask<Notice>(`/api/links/${encodeURIComponent(key)}`, answers);

/** Asks the API as the person signed in. It checks the token and who it belongs to. */
async function call<T>(path: string, save?: object): Promise<Answer<T>> {
  const { data } = await (await supabase()).auth.getSession();
  if (!data.session) return signedOut(save);
  return ask<T>(path, save, data.session.access_token);
}

async function ask<T>(path: string, save?: object, token?: string): Promise<Answer<T>> {
  let answer: Response;
  try {
    answer = await fetch(new URL(path, needed('API_URL')), {
      method: save ? 'POST' : 'GET',
      headers: { ...token && { authorization: `Bearer ${token}` }, 'content-type': 'application/json' },
      body: save && JSON.stringify(save),
      cache: 'no-store',
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    return { problem: 'This can’t be reached right now. Try again in a minute.' };
  }
  if (answer.status === 401) return signedOut(save);
  if (answer.status === 403) return { problem: 'This account isn’t on the office list.', notOffice: true };
  if (answer.ok) return { got: await answer.json() as T };
  const why = await answer.json().catch(() => null) as { problem?: string } | null;
  return { problem: why?.problem ?? 'Something went wrong. Try again in a minute.' };
}

function signedOut(save: unknown): Refused {
  if (!save) redirect('/sign-in');
  return { problem: 'You’ve been signed out. Sign in again in a new tab, then save.' };
}
