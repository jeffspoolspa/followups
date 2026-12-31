'use server';
import { addFollowUp, catalog, changeFollowUp, conversation, findVisits, findWorkOrders, followUps, previewFollowUp, sawConversation, findTasks, findVisitsToMove, technicians, visitLog, writeMessage, type Answer } from '@/lib/api';
import type { Book, Edit, Named } from '@/lib/catalog';
import { photoLinks } from '@/lib/photos';
import type { Change, Draft, FollowUp, FoundVisit, New, Preview, Talk, Task, VisitLog, WorkOrder } from '@/lib/follow-ups';

type Then = Answer<{ id: string; list: FollowUp[] }>;

/** Each gives back the follow-up to show next, and the list as it is now. */
export async function add(added: New): Promise<Then> {
  return then(await addFollowUp(added), false);
}

export async function change(id: string, version: number, what: Change, resolved: boolean): Promise<Then> {
  return then(await changeFollowUp(id, version, what), resolved);
}

export async function message(id: string, draft: Draft, resolved: boolean): Promise<Then> {
  return then(await writeMessage(id, draft), resolved);
}

export async function talk(id: string): Promise<Answer<Talk>> {
  return conversation(id);
}

export async function saw(id: string, upTo: Talk['upTo']): Promise<Answer<{ id: string; replied: boolean }>> {
  return sawConversation(id, upTo);
}

export async function reload(resolved: boolean): Promise<Answer<FollowUp[]>> {
  return followUps(resolved);
}

/** The catalog as it is now, to edit from. */
export async function book(): Promise<Answer<Book>> {
  return catalog();
}

export async function saveDetails(version: number, edits: Edit[], resolved: boolean): Promise<Answer<{ book: Book; list: FollowUp[] }>> {
  const saved = await catalog({ version, edits });
  if ('problem' in saved) return saved;
  const list = await followUps(resolved);
  return 'problem' in list ? list : { got: { book: saved.got, list: list.got } };
}

export async function preview(id: string): Promise<Answer<Preview>> {
  return previewFollowUp(id);
}

export async function visits(id: string): Promise<Answer<FoundVisit[]>> {
  return findVisits(id);
}

export async function workOrders(id: string, actionId: string): Promise<Answer<WorkOrder[]>> {
  return findWorkOrders(id, actionId);
}

export async function log(id: string, actionId?: string): Promise<Answer<VisitLog[]>> {
  return visitLog(id, actionId);
}

export async function tasks(id: string): Promise<Answer<Task[]>> {
  return findTasks(id);
}

export async function visitsToMove(id: string): Promise<Answer<FoundVisit[]>> {
  return findVisitsToMove(id);
}

export async function people(): Promise<Answer<Named[]>> {
  return technicians();
}

export async function photos(keys: string[]): Promise<Record<string, string>> {
  return photoLinks(keys);
}

async function then(saved: Answer<{ id: string }>, resolved: boolean): Promise<Then> {
  if ('problem' in saved) return saved;
  const list = await followUps(resolved);
  return 'problem' in list ? list : { got: { id: saved.got.id, list: list.got } };
}
