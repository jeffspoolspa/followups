'use server';
import { addFollowUp, changeFollowUp, followUps, previewFollowUp, type Answer } from '@/lib/api';
import type { Change, FollowUp, New, Preview } from '@/lib/follow-ups';

type Then = Answer<{ id: string; list: FollowUp[] }>;

/** Each gives back the follow-up to show next, and the list as it is now. */
export async function add(added: New): Promise<Then> {
  return then(await addFollowUp(added), false);
}

export async function change(id: string, version: number, what: Change, resolved: boolean): Promise<Then> {
  return then(await changeFollowUp(id, version, what), resolved);
}

export async function reload(resolved: boolean): Promise<Answer<FollowUp[]>> {
  return followUps(resolved);
}

export async function preview(id: string): Promise<Answer<Preview>> {
  return previewFollowUp(id);
}

async function then(saved: Answer<{ id: string }>, resolved: boolean): Promise<Then> {
  if ('problem' in saved) return saved;
  const list = await followUps(resolved);
  return 'problem' in list ? list : { got: { id: saved.got.id, list: list.got } };
}
