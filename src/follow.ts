import type { Ion } from "./ion.ts";
import { answered, type Offer } from "./offer.ts";
import type { Store } from "./store.ts";

export type TellOffice = (offer: Offer) => Promise<boolean>;

/** Makes the work order of each approved offer, then tells the office of any that need a person. What ION answered is
 * saved before the office is told, whatever the email does. One offer failing never holds up the rest. */
export async function follow(store: Store, ion: Ion, tellOffice: TellOffice, now = () => new Date()) {
  for (let offer of await store.toFollow()) {
    try {
      if (offer.order === "waiting") {
        const answer = await ion.order(offer);
        offer = (await store.change("id", offer.id, held => held.order === "waiting" ? answered(held, answer, now()) : null))!;
      }
      if (offer.officeToTell && await tellOffice(offer))
        await store.change("id", offer.id, held => ({ ...held, officeToTell: false, officeToldAt: now() }));
    } catch (failed) {
      console.error(`offer ${offer.id} was not followed:`, (failed as Error).message);
    }
  }
}
