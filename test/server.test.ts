// The app against a real Postgres: TEST_DATABASE_URL names a scratch database, whose offers table is emptied.
import assert from "node:assert/strict";
import { after, beforeEach, test } from "node:test";
import { follow } from "../src/follow.ts";
import type { Ion, IonRequest, Outcome } from "../src/ion.ts";
import type { Offer } from "../src/offer.ts";
import { server } from "../src/server.ts";
import { Store } from "../src/store.ts";

const url = process.env.TEST_DATABASE_URL;
if (!url) throw new Error("TEST_DATABASE_URL must name a scratch Postgres database");
const store = new Store(url);
await store.prepare();
await store.prepare();   // every start runs it again
after(() => store.pool.end());

let clock: Date, office: string, sends: IonRequest[], outcome: Outcome, told: Offer[], sent: boolean;
const ion: Ion = {
  customer: async ref => ref === "404" ? null : { ref, name: "TESTER, SAM", address: "1 <b>Way", office, active: true },
  send: async request => {
    assert.equal((await requests())[0].sends, sends.push(request));   // saved and marked before it goes
    return outcome;
  },
};
const app = server(store, ion, { apiKey: "secret", publicUrl: "https://links.test/" }, () => clock);
const requests = async () => (await store.pool.query("select *, body::text from ion_requests")).rows;
const pass = () => follow(store, ion, async offer => { told.push(offer); return sent; }, () => clock);

beforeEach(async () => {
  await store.pool.query("truncate offers, ion_requests");
  [clock, office, sends, told, sent] = [new Date("2026-12-22T17:00:00Z"), "Brunswick", [], [], true];
  outcome = { status: 200, answer: { state: "Done", ionId: "5300001", error: null }, error: null };
});

const ours = (path: string, body?: unknown, method = "POST", key = "secret") => app.request(path, {
  method, headers: { Authorization: `Bearer ${key}`, "Content-Type": "application/json" }, ...(body ? { body: JSON.stringify(body) } : {}),
});
const clean = { kind: "salt_cell_clean", findings: ["Visible calcium build-up", "Leaking"], details: "Heavy <i>scale" };
const names = { technician: "Alex", nameOnPage: "Sam & Co" };
const make = async (price?: number) => {
  const response = await ours("/offers", { ionCustomerId: "1", by: "test", visitDate: "2026-12-21", ...names, items: [{ ...clean, price }] });
  assert.equal(response.status, 200);
  const made = await response.json() as any;
  return { ...made, path: new URL(made.url).pathname };
};
const read = async (id: string) => await (await ours(`/offers/${id}`, undefined, "GET")).json() as any;
const press = (path: string, ...items: string[]) => app.request(path, { method: "POST", body: new URLSearchParams(items.map(item => ["item", item])) });

test("our doors need the key and the customer's page does not", async () => {
  assert.equal((await ours("/offers", {}, "POST", "wrong")).status, 401);
  assert.equal((await app.request("/offers/x")).status, 401);
  assert.equal((await app.request("/offers/x/withdraw", { method: "POST" })).status, 401);
  assert.match(await (await app.request("/approve/5262051")).text(), /Link no longer active/);
  assert.equal((await press("/approve/5262051", "salt_cell_clean")).status, 303);
});

test("what cannot be offered is refused by name", async () => {
  const code = async (body: unknown) => { const r = await ours("/offers", body); return [r.status, (await r.json() as any).code]; };
  const items = [clean], visitDate = "2026-12-21";
  assert.deepEqual(await code({ items }), [400, "missing"]);
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, items: [{ kind: "toString" }] }), [400, "unknown_kind"]);
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, items: [{ ...clean, price: "5" }] }), [400, "price_not_a_number"]);
  assert.deepEqual(await code({ ionCustomerId: "404", by: "t", ...names, visitDate, items }), [404, "no_such_customer"]);
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, visitDate: "2026-02-30", items }), [400, "visit_date_not_a_date"]);
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, visitDate, items: [{ kind: "salt_cell_clean" }] }), [400, "findings_required"]);
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, visitDate, items: [{ ...clean, findings: ["Haunted"] }] }), [422, "finding_not_listed"]);
  office = "Savannah";
  assert.deepEqual(await code({ ionCustomerId: "1", by: "t", ...names, visitDate, items }), [422, "office_not_served"]);
});

test("opening the link approves nothing; the button does, once; an unticked page stays open", async () => {
  const made = await make();
  const page = await app.request(made.path), html = await page.text();
  assert.match(html, /Total<\/span><span>\$50\.00</);
  assert.match(html, /Sam &amp; Co<.*12\/21\/2026<.*Alex<.*1 &lt;b&gt;Way</s);
  assert.match(html, /Visible calcium build-up, leaking/);
  assert.match(html, /Heavy &lt;i&gt;scale/);
  assert.equal((await app.request("/figtree.woff2")).headers.get("Content-Type"), "font/woff2");
  assert.doesNotMatch(html, /TESTER/);
  assert.equal(page.headers.get("Cache-Control"), "no-store");
  assert.ok((await read(made.id)).openedAt);

  await press(made.path);
  await press(made.path, "made_up");
  assert.equal((await read(made.id)).approvedAt, null);
  assert.deepEqual(await requests(), []);

  await Promise.all([press(made.path, "salt_cell_clean"), press(made.path, "salt_cell_clean")]);
  const stands = await read(made.id);
  assert.deepEqual([stands.order, stands.items[0].approved, stands.approvedTotal], ["waiting", true, 50]);
  const thanks = await (await app.request(made.path)).text();
  assert.match(thanks, /Our office will contact you to schedule/);
  assert.doesNotMatch(thanks, /Sam/);
  assert.equal((await ours(`/offers/${made.id}/withdraw`)).status, 409);
});

test("the same offer again is the same link, even at once; another price withdraws the first", async () => {
  const [first, again] = await Promise.all([make(), make()]);
  assert.equal(first.url, again.url);
  const dearer = await make(85.5);
  assert.notEqual(first.url, dearer.url);
  assert.match(await (await app.request(first.path)).text(), /Link no longer active/);
  assert.match(await (await app.request(dearer.path)).text(), /\$85\.50/);
  assert.equal((await ours(`/offers/${dearer.id}/withdraw`)).status, 200);
  assert.match(await (await app.request(dearer.path)).text(), /Link no longer active/);
  clock = new Date("2027-01-10T00:00:00Z");
  assert.equal((await ours(`/offers/not-an-id`, undefined, "GET")).status, 404);
});

test("an approval saves its request, sends it once, records the outcome, and tells nobody", async () => {
  const made = await make();
  await pass();
  await press(made.path, "salt_cell_clean");
  const [saved] = await requests();
  assert.deepEqual([saved.offer_id, saved.outcome, saved.sends, saved.path], [made.id, "saved", 0, "/v2/work-orders"]);
  assert.equal(JSON.parse(saved.body).customerId, "1");
  assert.equal(sends.length, 0);
  await pass();
  await pass();
  assert.deepEqual([sends.map(sent => [sent.id, sent.body]), told], [[[saved.id, saved.body]], []]);
  const [after] = await requests();
  assert.deepEqual([after.outcome, after.status, after.answer.ionId, after.body], ["made", 200, "5300001", saved.body]);
  assert.equal((await read(made.id)).workOrder, "5300001");
});

test("with no answer the same saved request is sent again, to the character", async () => {
  await press((await make()).path, "salt_cell_clean");
  outcome = { status: null, answer: null, error: "timed out" };
  await pass();
  const [waiting] = await requests();
  assert.deepEqual([waiting.outcome, waiting.sends, waiting.error], ["waiting", 1, "timed out"]);
  outcome = { status: 200, answer: { state: "Done", ionId: "5300001", error: null }, error: null };
  await pass();
  assert.deepEqual(sends[0], sends[1]);
  assert.deepEqual([(await requests())[0].outcome, (await requests())[0].sends], ["made", 2]);
});

test("a refused order is never sent again, and the office is told once the email goes", async () => {
  const made = await make();
  await press(made.path, "salt_cell_clean");
  [outcome, sent] = [{ status: 200, answer: { state: "Failed", error: "no terms" }, error: null }, false];
  await pass();
  sent = true;
  await pass();
  await pass();
  assert.deepEqual([sends.length, told.length, told[1]!.problem], [1, 2, "no terms"]);
  assert.equal((await read(made.id)).order, "office");
});
