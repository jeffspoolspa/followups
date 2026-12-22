# The model

What this app knows, and the rules it keeps. Change this first, then the code.

## What it is for

A follow-up notice carries one link. The customer opens it, ticks the work they want and approves. What they approved
becomes one work order in ION, on assignment pending for the office. Nothing here sends anything to a customer.

## Words

- **Offer**: work put to one customer on one link. Holds the customer as ION had them that day (id, name, address), the
  items, who made it, and the link's token.
- **Item**: one kind of work in an offer, its price, and whether the customer approved it.
- **Kind**: one thing we can offer (`src/catalog.ts`): its title, usual price, what the customer is promised, and the
  technician's note. Today only `salt_cell_clean`.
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

## Rules

1. Only active customers of the Brunswick and St. Marys offices.
2. An offer has at least one item, no kind twice, every price above zero.
3. A customer has one open link per piece of work. The same offer again is the same link; a different one that shares
   work with it replaces it.
4. The token is random. A link never carries a customer or work order number.
5. Opening the link approves nothing. Only the button does, with at least one item ticked.
6. The first approval stands. Items left out are closed with it; offering one again takes a new link.
7. One approval makes at most one work order, with a line for each approved item.
8. An order that was refused, or may have gone through without an answer, is never sent again. The office is told.
9. The office is also told when an order is an hour late, or reads back differently in ION.
10. A customer's name is never in an email subject, and never on the page.

## Edges

| Outside | Used for | Where |
|---|---|---|
| ionservice | the customer, and making the work order. Never ION directly | `src/ion.ts`, the only file with ION's ids |
| Resend | emails to the office | `src/email.ts` |
| Postgres | one table, `offers`, in this app's own database | `schema.sql`, `src/store.ts` |

It does not use jpsinternal, its database, or QuickBooks.

## Still open

- Tax: a taxable flag per kind and the rate for each county. The salt cell clean is not taxed.
- The page's design, and the kinds after the salt cell clean (pump basket, pressure gauge).
