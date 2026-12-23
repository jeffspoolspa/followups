import assert from "node:assert/strict";
import { test } from "node:test";
import { catalog } from "../src/catalog.ts";
import { ionservice, meaning, workOrderRequest } from "../src/ion.ts";
import { answered, approve, description, isOpen, LIFE, makeOffer, money, techNote, type Offer } from "../src/offer.ts";
import { officeBody, officeSubject, viaCommsservice } from "../src/email.ts";

const now = new Date("2026-12-23T03:30:00Z");   // 10:30 PM on the 22nd, our time
const after = (hours: number) => new Date(now.getTime() + hours * 3_600_000);
const customer = { ref: "1", name: "TESTER, SAM", address: "1 Test Way, Testville, GA 30000", office: "Brunswick", active: true };
const visit = { visitDate: "2026-12-21", technician: "Alex" };
const clean = { kind: "salt_cell_clean" as const, issue: { findings: ["Visible calcium build-up"], details: null } };
const make = (over = {}, work = [clean]) => makeOffer({ ...customer, ...over }, visit, work, "test", now);
const offer = make() as Offer;
const approved = approve(offer, ["salt_cell_clean"], now)!;

test("only active customers of Brunswick and St. Marys are offered work, at a price above zero, no kind twice", () => {
  assert.equal(typeof make({ office: "St. Marys" }), "object");
  assert.equal(make({ office: "Richmond Hill" }), "office_not_served");
  assert.equal(make({ office: null }), "office_not_served");
  assert.equal(make({ active: false }), "customer_inactive");
  assert.equal(makeOffer(null, visit, [clean], "test", now), "no_such_customer");
  assert.equal(make({}, []), "items_not_distinct");
  assert.equal(make({}, [clean, clean]), "items_not_distinct");
  for (const priceCents of [0, -1, NaN]) assert.equal(makeOffer(customer, visit, [{ ...clean, priceCents }], "test", now), "price_not_positive");
  for (const findings of [[], ["Haunted"]]) assert.equal(make({}, [{ ...clean, issue: { findings, details: null } }] as any), "finding_not_listed");
});

test("a lapsed or withdrawn link approves nothing, nor does choosing nothing, and the first approval stands", () => {
  assert.equal(isOpen(offer, new Date(now.getTime() + LIFE)), false);
  assert.equal(approve(offer, ["salt_cell_clean"], new Date(now.getTime() + LIFE)), null);
  assert.equal(approve({ ...offer, withdrawnAt: now }, ["salt_cell_clean"], now), null);
  assert.equal(approve(offer, [], now), null);
  assert.equal(approve(approved, ["salt_cell_clean"], after(1)), null);
});

test("the work order is worded from the approved items only, on our day", () => {
  const item = { ...clean, priceCents: 5000, approved: true };
  const several = { ...approved, items: [item, { ...item, priceCents: 1250 }, { ...item, priceCents: 40000, approved: false }] };
  assert.equal(description(several), "Approved online by customer on 12/22/2026. Salt cell clean and inspection. Salt cell clean and inspection.");
  assert.equal(techNote(several).split("SALT CELL CLEAN AND INSPECTION").length, 3);
  assert.deepEqual(JSON.parse(workOrderRequest(several).body).lines.map((line: any) => line.price), [50, 12.5]);
});

test("an order with no answer is told to the office once after an hour, and is theirs after twenty", () => {
  const waits = { is: "waiting", why: "pending" } as const;
  assert.equal(answered(approved, waits, after(0.5)).officeToTell, false);
  const late = answered(approved, waits, after(1));
  assert.deepEqual([late.order, late.officeToTell], ["waiting", true]);
  assert.equal(answered({ ...late, officeToTell: false, officeToldAt: after(1) }, waits, after(2)).officeToTell, false);
  assert.deepEqual([answered(late, waits, after(20)).order, answered(approved, { is: "office", why: "no" }, now).order], ["office", "office"]);
  assert.equal(answered(approved, { is: "made", workOrder: "5", differs: null }, now).officeToTell, false);
  assert.equal(answered(approved, { is: "made", workOrder: "5", differs: "term" }, now).officeToTell, true);
});

test("the technician's note covers what the customer is promised, as plain bullets", () => {
  const { techNote: note } = catalog.salt_cell_clean;
  for (const promised of ["Acid wash", "Plates", "Wiring", "Housing"]) assert.ok(note.includes(promised));
  assert.ok(!note.includes("["));
  assert.deepEqual([money(5000), money(6499), money(123400)], ["$50.00", "$64.99", "$1,234.00"]);
});

test("the office email names the customer in the body, escaped, and never in the subject", async () => {
  const odd = { ...approved, customerName: "TESTER <b>" };
  assert.ok((await officeBody(odd)).includes("TESTER &lt;b&gt;"));
  assert.ok(!officeSubject(odd).includes("TESTER"));
});

test("the office is told through commsservice, under a key that changes with the words", async t => {
  const seen: { url: string; init: any }[] = [], status = [200, 503, 200];
  t.mock.method(globalThis, "fetch", async (url: string, init: any) => { seen.push({ url, init }); return Response.json({}, { status: status.shift()! }); });
  t.mock.method(console, "error", () => {});
  const tell = viaCommsservice("https://comms.test/", "k", "office@example.com");
  const late = { ...approved, problem: "no answer" };
  assert.deepEqual([await tell(late), await tell(late), await tell({ ...late, problem: "refused" })], [true, false, true]);
  assert.equal(seen[0]!.url, "https://comms.test/v1/emails");
  const body = JSON.parse(seen[0]!.init.body);
  assert.deepEqual([body.to, body.purpose, body.references], ["office@example.com", "transactional", [{ kind: "offer", id: offer.id }]]);
  const keys = seen.map(one => one.init.headers["Idempotency-Key"]);
  assert.equal(keys[0], keys[1]);
  assert.notEqual(keys[1], keys[2]);
  assert.ok(keys[0].length <= 200);
});

// ---- ION ----

const answering = (status: number, body: unknown) => {
  const seen: { url: string; init: RequestInit }[] = [];
  const fetcher = (async (url: string, init: RequestInit) => { seen.push({ url, init }); return Response.json(body, { status }); }) as typeof fetch;
  return { seen, ion: ionservice("https://ion.test/", "k", fetcher) };
};

test("the order is the call that made test work order 5262632, under the request's own key", async () => {
  const { ion, seen } = answering(200, { state: "Done", ionId: "5300001", error: null });
  const request = workOrderRequest(approved);
  assert.deepEqual(meaning(await ion.send(request)), { is: "made", workOrder: "5300001", differs: null });
  assert.equal(seen[0]!.url, "https://ion.test/v2/work-orders");
  assert.equal((seen[0]!.init.headers as any)["Idempotency-Key"], request.id);
  assert.deepEqual(JSON.parse(seen[0]!.init.body as string), {
    customerId: "1", date: "2026-12-22", typeId: "54844", assignedToId: "14912", termId: "13232", billingTypeId: "1",
    description: "Approved online by customer on 12/22/2026. Salt cell clean and inspection.", techNote: catalog.salt_cell_clean.techNote,
    lines: [{ itemId: "932207", sku: "SALT CELL CLEAN", quantity: 1, price: 50 }],
  });
});

test("each answer of ION Service is made, asked again, or the office's", async () => {
  const is = async (status: number, body: unknown) => meaning(await answering(status, body).ion.send(workOrderRequest(approved))).is;
  assert.equal(await is(202, { state: "Pending" }), "waiting");
  assert.equal(await is(502, {}), "waiting");
  assert.equal(await is(401, {}), "waiting");
  assert.equal(await is(200, { state: "Failed", error: "no" }), "office");
  assert.equal(await is(200, { state: "Unknown" }), "office");
  assert.equal(await is(400, { code: "Writes.Incomplete" }), "office");
  const down = ionservice("https://ion.test", "k", (async () => { throw new Error("refused"); }) as typeof fetch);
  assert.equal(meaning(await down.send(workOrderRequest(approved))).is, "waiting");
});

test("a customer's address is the street without the name ION puts first", async () => {
  const held = (service: object) => ({ customer: { customerId: "1", name: "TESTER, SAM", inactive: false, office: { label: "Brunswick" },
    service: { city: "Testville", state: "GA", postal: "30000", ...service } }, provenance: {} });
  assert.deepEqual(await answering(200, held({ line1: "TESTER, SAM", line2: "1 Test Way" })).ion.customer("1"), customer);
  assert.equal((await answering(200, held({ line1: "1 Test Way", line2: null })).ion.customer("1"))!.address, customer.address);
  assert.equal(await answering(404, {}).ion.customer("1"), null);
});
