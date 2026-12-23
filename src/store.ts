import { readFile } from "node:fs/promises";
import pg from "pg";
import type { IonRequest, Outcome } from "./ion.ts";
import { answered, approve, isOpen, sameOffer, sharesWork, type Offer, type OrderAnswer } from "./offer.ts";
import type { Kind } from "./catalog.ts";

const read = (row: any): Offer => ({
  id: row.id, token: row.token, customerRef: row.customer_ref, customerName: row.customer_name, address: row.address,
  visitDate: row.visit_date, technician: row.technician, nameOnPage: row.name_on_page, items: row.items, by: row.made_by, createdAt: row.created_at, expiresAt: row.expires_at, openedAt: row.opened_at,
  withdrawnAt: row.withdrawn_at, approvedAt: row.approved_at, order: row.order_status, workOrder: row.work_order,
  problem: row.problem, officeToTell: row.office_to_tell, officeToldAt: row.office_told_at,
});

const save = (db: pg.Pool | pg.PoolClient, o: Offer) => db.query(
  `update offers set items = $2, opened_at = $3, withdrawn_at = $4, approved_at = $5, order_status = $6, work_order = $7,
   problem = $8, office_to_tell = $9, office_told_at = $10 where id = $1`,
  [o.id, JSON.stringify(o.items), o.openedAt, o.withdrawnAt, o.approvedAt, o.order, o.workOrder, o.problem, o.officeToTell, o.officeToldAt]);

pg.types.setTypeParser(pg.types.builtins.DATE, day => day);   // a day stays a day: no clock, no zone

export class Store {
  readonly pool: pg.Pool;
  constructor(connectionString: string) { this.pool = new pg.Pool({ connectionString, max: 5 }); }

  async prepare() { await this.pool.query(await readFile(new URL("../schema.sql", import.meta.url), "utf8")); }

  private async transaction<T>(work: (db: pg.PoolClient) => Promise<T>): Promise<T> {
    const db = await this.pool.connect();
    try {
      await db.query("begin");
      const result = await work(db);
      await db.query("commit");
      return result;
    } catch (failed) {
      await db.query("rollback").catch(() => {});
      throw failed;
    } finally { db.release(); }
  }

  /** Keeps a customer to one open link per piece of work: the same offer already open is answered instead, and any
   * other open one that shares work with it is withdrawn. */
  add(offer: Offer): Promise<Offer> {
    return this.transaction(async db => {
      await db.query("select pg_advisory_xact_lock(hashtext($1))", [offer.customerRef]);
      const { rows } = await db.query(
        "select * from offers where customer_ref = $1 and approved_at is null and withdrawn_at is null order by created_at for update",
        [offer.customerRef]);
      const open = rows.map(read).filter(one => isOpen(one, offer.createdAt));
      const same = open.find(one => sameOffer(one, offer));
      if (same) return same;
      for (const one of open.filter(one => sharesWork(one, offer))) await save(db, { ...one, withdrawnAt: offer.createdAt });
      await db.query(
        `insert into offers (id, token, customer_ref, customer_name, address, visit_date, technician, name_on_page, items, made_by, created_at, expires_at, order_status, office_to_tell)
         values ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14)`,
        [offer.id, offer.token, offer.customerRef, offer.customerName, offer.address, offer.visitDate, offer.technician, offer.nameOnPage, JSON.stringify(offer.items), offer.by,
          offer.createdAt, offer.expiresAt, offer.order, offer.officeToTell]);
      return offer;
    });
  }

  async find(by: "id" | "token", value: string): Promise<Offer | null> {
    const { rows } = await this.pool.query(`select * from offers where ${by} = $1`, [value]);
    return rows[0] ? read(rows[0]) : null;
  }

  /** Reads the offer locked, applies the change and saves it; null from the change saves nothing. Answers the offer as
   * it then stands, null when there is none. */
  change(by: "id" | "token", value: string, change: (offer: Offer) => Offer | null): Promise<Offer | null> {
    return this.transaction(async db => {
      const { rows } = await db.query(`select * from offers where ${by} = $1 for update`, [value]);
      if (!rows[0]) return null;
      const held = read(rows[0]), changed = change(held);
      if (changed) await save(db, changed);
      return changed ?? held;
    });
  }

  /** Saves the approval and the request it becomes together: there is never one without the other. */
  approve(token: string, chosen: Kind[], now: Date, toRequest: (offer: Offer) => IonRequest): Promise<void> {
    return this.transaction(async db => {
      const { rows } = await db.query("select * from offers where token = $1 for update", [token]);
      const approved = rows[0] && approve(read(rows[0]), chosen, now);
      if (!approved) return;
      await save(db, approved);
      const { id, offerId, method, path, body } = toRequest(approved);
      await db.query("insert into ion_requests (id, offer_id, method, path, body, saved_at) values ($1, $2, $3, $4, $5, $6)",
        [id, offerId, method, path, body, now]);
    });
  }

  /** The saved request, marked as sent first, so a send cut short still shows. */
  async takeRequest(offerId: string, now: Date): Promise<IonRequest> {
    const { rows } = await this.pool.query(
      "update ion_requests set sends = sends + 1, last_sent_at = $2 where offer_id = $1 returning id, method, path, body::text", [offerId, now]);
    return { ...rows[0], offerId };
  }

  /** Records what came back on the request, and what it means on the offer, together. */
  recordOutcome(request: IonRequest, outcome: Outcome, answer: OrderAnswer, now: Date): Promise<Offer> {
    return this.transaction(async db => {
      await db.query("update ion_requests set answered_at = $2, status = $3, answer = $4, error = $5, outcome = $6 where id = $1",
        [request.id, now, outcome.status, outcome.answer === null ? null : JSON.stringify(outcome.answer), outcome.error, answer.is]);
      const { rows } = await db.query("select * from offers where id = $1 for update", [request.offerId]);
      const offer = answered(read(rows[0]), answer, now);
      await save(db, offer);
      return offer;
    });
  }

  async toFollow(): Promise<Offer[]> {
    const { rows } = await this.pool.query(
      "select * from offers where order_status = 'waiting' or office_to_tell order by approved_at limit 50");
    return rows.map(read);
  }
}
