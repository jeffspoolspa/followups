# followups

Follow-ups from a pool visit, from the issues a technician finds to how each one ended. Read [MODEL.md](MODEL.md) first.

## The new app

Online for the office, beside the live approval page until the switch. So far the office edits the catalogs, adds follow-ups and
reviews them, looks up visits, parts and services in ION, and sends a follow-up to the customer, who approves or declines
each item on their own page (`/r/…` in `web`, no sign-in). Once it is sent, the office reads the customer's texts, emails and
calls on it, live from commsservice, and writes back. A new reply is marked within about five minutes of commsservice having it. In ION it makes the task of an action with no estimate, such as a quality control visit, and an estimate's work order.

A workflow ends by saving its events. `src/Application/StartsOn.cs` says which workflow each one starts: it runs right after a
save, and `EventWorker` tries again every half minute for any that failed.

- `src/Domain`, `Application`, `Infrastructure`, `Acl` and `Presentation`: C# on .NET 10. `Presentation` is the API, for Railway.
- `web`: the office pages, in Next.js, for Vercel. Its server calls the API as the person who is signed in, and holds no rules
  of its own.

### The API

```
FOLLOWUPS_TEST_DATABASE="Host=localhost;Database=scratch;…" dotnet test Followups.slnx   # its followups schema is erased
dotnet tool restore
dotnet ef migrations add <Name> --project src/Infrastructure --output-dir Postgres/Migrations
dotnet run --project src/Presentation
```

It needs these, and makes its tables in the `followups` schema when it starts:

| Setting | What it is |
|---|---|
| `ConnectionStrings__Followups` | This app's own Postgres (secret) |
| `Supabase__Url` | The project that has the staff accounts, `https://….supabase.co` |
| `Supabase__PublishableKey` | Its publishable key |
| `Ion__Url` | ionservice's address, `https://….up.railway.app/` |
| `Ion__Key` | A key for ionservice (secret). Without these two only the lookups fail |
| `Comms__Url`, `Comms__Key` | commsservice's address, and a key for it (secret) |
| `Comms__Office` | Who is told when a follow-up didn't reach a customer |
| `Comms__Pages` | The address customers open their links on. It must open without a Vercel login. Nothing can be sent until these four are set |
| `Comms__OnlyTo` | While trying it out: the only email addresses and phone numbers a follow-up can go to, separated by commas. Leave it out to send to anyone |
| `Office__Emails` | Who can sign in, separated by commas. Technicians have accounts there too, so only these are let in |
| `Airtable__SyncKey` | The key the Airtable sync sends to `/api/sync` (secret). Without it the sync is closed |
| `Technicians__Emails` | Who else can use the technicians' form (`/api/form`), separated by commas. `@example.com` lets in every account there. Without it, only the office can |

On Railway it is built from `src/Presentation/Dockerfile` (`RAILWAY_DOCKERFILE_PATH`), listens on 8080 and answers `/health`.

### The office pages

```
cd web
npm ci
cp .env.example .env.local     # fill it in; never commit it
npm run dev
npm run build                  # checks the types too
```

A technician's photos are in the `follow-ups` bucket of the same Supabase project, and are opened as the person signed in.

It needs the three settings in `web/.env.example`. None of them is sent to the browser.

# The live approval page

The link in a follow-up notice: the customer approves the work they want, and it becomes an ION work order on assignment
pending. It is in TypeScript, and [OFFERS.md](OFFERS.md) describes it.

## Run

Needs Node 22.18 or later and a Postgres. There is no build step.

```
npm ci
cp .env.example .env     # fill it in; never commit it
node --env-file=.env src/main.ts
```

It makes its own tables when it starts. **Run one copy**: the pass that makes work orders assumes it is alone.

## Check

```
npm run typecheck
TEST_DATABASE_URL=postgres://… npm test     # a scratch database: its offers are erased
```

## Make a link

Send `Authorization: Bearer <API_KEY>`.

```
POST /offers
{ "ionCustomerId": "123", "by": "name", "visitDate": "2026-12-22", "technician": "Alex",
  "items": [ { "kind": "salt_cell_clean", "findings": ["Visible calcium build-up"], "details": "optional", "price": 50 } ] }
→ 200 { "id", "url", "items", "total", "expiresAt", "approvedAt", "order", "workOrder", "problem", … }
→ 400 missing | unknown_kind | visit_date_not_a_date | …
→ 404 no_such_customer · 422 customer_inactive | office_not_served | price_not_positive | items_not_distinct | finding_not_listed

GET  /offers/{id}
POST /offers/{id}/withdraw     → 409 already_approved
```

`price` can be left out; `findings` come from the kind's list in `src/catalog.ts`. Nothing is sent to the customer: put `url` in the notice.

## Deploy

One Railway service with the settings in `.env.example`. ionservice needs `Writes__Execute__WorkOrder` on, or approvals
wait and then go to the office.
