# The live approval page

What runs at approve.jeffspoolspa.com today, in `src/*.ts`. It is retired once the app in [MODEL.md](MODEL.md) takes over.

## What it is for

A follow-up notice carries one link. The customer opens it, ticks the work they want and approves. What they approved
becomes one work order in ION, on assignment pending for the office. Nothing here sends anything to a customer.

## Words

- **Offer**: work put to one customer on one link. Holds the customer as ION had them that day (id, name, address), the
  visit it follows (its date and the technician's first name), the items, who made it, and the link's token.
- **Account ID**: ION's customer id, under the name the customer sees on the page.
- **Item**: one kind of work in an offer, the issue it answers, its price, and whether the customer approved it.
- **Issue**: what the technician reported: one or more findings from the kind's fixed list, and optional additional
  details in our words.
- **Kind**: one thing we can offer (`src/catalog.ts`): the equipment, the findings that can be reported on it, its title,
  usual price, the page's four sections (why it matters, what's included, why it's a separate service, how often), and
  the technician's note. Today only `salt_cell_clean`.
- **ION request**: the exact call to ionservice that an approval becomes, kept with what came back: when it was sent, how
  many times, the status and the whole answer.
- **Work order**: ION's. We keep only its number.

## An offer's life

```mermaid
stateDiagram-v2
    [*] --> Open: made
    Open --> Closed: withdrawn, replaced, or 14 days
    Open --> Waiting: approved
    Waiting --> Made: ION gives the number
    Waiting --> Office: refused, unclear, or 20 hours without an answer
```

## From approval to work order

```mermaid
flowchart LR
    A[Customer approves] --> B[ACL translates the offer<br/>into an ionservice request]
    B --> C[Approval and request<br/>saved together]
    C --> D[Saved request sent]
    D --> E[Outcome recorded on the request<br/>and on the offer]
    E -- no answer --> D
    E -- needs a person --> F[Office told]
```

## Rules

1. Only active customers of the Brunswick and St. Marys offices.
2. An offer has at least one item, no kind twice, every price above zero.
3. Every item says what was found, only in the words of its kind's list.
4. A customer has one open link per piece of work. The same offer again is the same link; a different one that shares
   work with it replaces it.
5. The token is random. The link itself never carries an account ID or work order number.
6. Opening the link approves nothing. Only the button does, with at least one item ticked. An offer of one item has no
   box to tick.
7. The first approval stands. Items left out are closed with it; offering one again takes a new link.
8. One approval makes one ION request, saved before it is sent, and at most one work order, with a line for each
   approved item. A resend is the saved request to the character, under the same key.
9. An order that was refused, or may have gone through without an answer, is never sent again. The office is told.
10. The office is also told when an order is an hour late, or reads back differently in ION.
11. A customer's name is never in an email subject. It is never on the page either, which shows the account
    ID and the street (Carter, 2026-12-23).

## Edges

| Outside | Used for | Where |
|---|---|---|
| ionservice | the customer, and making the work order. Never ION directly | `src/ion.ts`, the only file with ION's ids |
| commsservice | emails to the office. Never an email provider directly | `src/email.ts` |
| Postgres | two tables, `offers` and `ion_requests`, in this app's own database | `schema.sql`, `src/store.ts` |

It does not use jpsinternal, its database, or QuickBooks.

## Still open

- Tax: a taxable flag per kind and the rate for each county (7% in Glynn; St. Marys to confirm). The salt cell clean is
  not taxed, so the page has no tax row yet.
- The kinds after the salt cell clean (pump basket, pressure gauge): their wording and their ION items.
- The ticket's photo: the approved design shows it, but the offer does not hold one yet. Airtable's photo links expire, so
  the app would have to keep a copy.
