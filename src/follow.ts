import { meaning, type Ion } from "./ion.ts";
import type { Offer } from "./offer.ts";
import type { Store } from "./store.ts";

export type TellOffice = (offer: Offer) => Promise<boolean>;

/** Sends the saved request of each approved offer, records what came back, then tells the office of any that need a
 * person. The outcome is saved before the office is told, whatever the email does. One offer failing never holds up the rest. */
export async function follow(store: Store, ion: Ion, tellOffice: TellOffice, now = () => new Date()) {
  for (let offer of await store.toFollow()) {
    try {
      if (offer.order === "waiting") {
        const request = await store.takeRequest(offer.id, now());
        const outcome = await ion.send(request);
        offer = await store.recordOutcome(request, outcome, meaning(outcome), now());
      }
      if (offer.officeToTell && await tellOffice(offer))
        await store.change("id", offer.id, held => ({ ...held, officeToTell: false, officeToldAt: now() }));
    } catch (failed) {
      console.error(`offer ${offer.id} was not followed:`, (failed as Error).message);
    }
  }
}
