# The model

What this app knows, and the rules it keeps. Change this first, then the code.

## What it is for

A follow-up notice carries one link. The customer opens it, ticks the work they want and approves. What they approved
becomes one work order in ION, on assignment pending for the office. They choose how to pay on the same page: a card or
bank account on file, or an invoice by email. The only things sent to a customer are a payment's receipt, which
QuickBooks sends, and the code that opens their wallet.

**Payment is agreed here first and is not built yet.** Everything marked (payment) below waits for the code.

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
- **Payment choice** (payment): how the customer pays for one approval: a method, or an invoice.
- **Method** (payment): a card or bank account in the customer's QuickBooks wallet. We keep its QuickBooks id, brand and
  last four digits with the payment, never a full number.
- **Wallet** (payment): all the methods QuickBooks has for the customer. Read each time the page opens, never copied.
- **Default** (payment): the method shown first. jpsinternal holds it: the one the customer chose, or the newest when they
  have not chosen.
- **Autopay** (payment): the method charged for monthly maintenance. jpsinternal holds it, on the maintenance agreement.
  It is separate from the default.
- **Payment request** (payment): the exact charge an approval asks for, kept with what came back, as an ION request is.
- **Wallet code** (payment): a short code sent to the email QuickBooks has for the customer. It proves who is asking
  before the wallet page opens.

## An offer's life

```mermaid
stateDiagram-v2
    [*] --> Open: made
    Open --> Closed: withdrawn, replaced, or 14 days
    Open --> Waiting: approved, invoice chosen
    Open --> Paying: approved, method chosen
    Paying --> Open: declined
    Paying --> Waiting: paid
    Waiting --> Made: ION gives the number
    Waiting --> Office: refused, unclear, or 20 hours without an answer
```

Until payment is built, every approval goes straight from Open to Waiting.

## From approval to work order

```mermaid
flowchart LR
    A[Customer approves] -- invoice --> B[ACL translates the offer<br/>into an ionservice request]
    B --> C[Approval and request<br/>saved together]
    C --> D[Saved request sent]
    D --> E[Outcome recorded on the request<br/>and on the offer]
    E -- no answer --> D
    E -- needs a person --> F[Office told]
    A -- method --> P[Payment request saved]
    P --> Q[Method charged]
    Q -- paid --> B
    Q -- declined --> R[Nothing approved,<br/>customer picks again]
    Q -- no clear answer --> Q
    E -- made and paid --> W[Work order number added<br/>to the QuickBooks payment]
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

### Payment

12. The method is charged at approval, before the work order is made (Carter, 2026-12-28).
13. The page shows the default, already picked, with Manage wallet beside it, and an invoice by email as the other choice.
    With no method on file, that choice reads No card on file and cannot be picked, Manage wallet stays beside it, and the
    invoice is picked (Carter, 2026-12-28).
14. One approval makes at most one charge, for the total of the approved items. The payment request is saved before it is
    sent. A resend is the same request under the same key, which cannot charge twice.
15. Declined approves nothing. The link stays open. The customer takes the invoice, or sets another default in Manage
    wallet and tries again, which is a new payment request.
16. With no clear answer the link is held: no second approval, no withdrawal, no expiry. The same request is sent again
    until there is an answer. The office is told after an hour.
17. Money taken but not yet written in QuickBooks counts as paid. The work order goes ahead and the same request is sent
    again until QuickBooks has it.
18. Once a paid order has its work order number, that number is added to the QuickBooks payment, so service billing applies
    it to the invoice and does not charge again.
19. When an invoice is chosen, the work order carries `*bill*`, which service billing reads as send the invoice and do not
    charge. Without it a customer with a method on file would be charged anyway.
20. If the wallet cannot be read, the page offers the invoice only. It never says there is no method on file.
21. When the office is told about an order, it is also told whether the work is already paid.
22. The app never refunds. The office does that in QuickBooks.

### Wallet

23. The payment page shows one method: the default. Everything else, adding the first method included, is done in Manage
    wallet, a modal over the payment page (Carter, 2026-12-28).
24. Manage wallet looks and reads like Payment methods in the customer portal (Carter, 2026-12-28). It lists every method
    with its status and expiry, says which is the default and which is on autopay, and is where one is added or removed.
    To pay with a different method, the customer makes it the default.
25. Manage wallet opens only with a wallet code, because the link has no sign-in and changing the default or autopay needs
    one (Carter, 2026-12-28). With no email in QuickBooks, Manage wallet is not offered, so
    a customer with no method either can only choose the invoice.
26. The wallet code is the customer portal's sign-in code: it works for ten minutes and five tries. Once entered, it keeps
    the wallet open in that browser for thirty minutes. If the email reaches more than one account, the wallet is the one
    of the customer on the link, never another.
27. Default, autopay and removals are marked first. Save lists what will change, applies all of it together, and closes
    the modal. The payment page then shows the default. Closing without saving changes none of them. The code, adding a
    method and the confirmation are steps in the same modal, never a second one on top.
28. An added method is in the wallet as soon as the card vault takes it, saved or not. It becomes the default only if the
    customer marks it, or if it is the only one, and then the payment page has it picked. jpsinternal makes a newer method the default, so after one is added the app sets the default that
    stood before.
29. Autopay is never required (Carter, 2026-12-28). It can be moved, turned off or turned on. Turning it on needs the terms
    of service agreed to; turning it off says the customer then pays each invoice themselves. Changing the default never
    moves autopay, and moving autopay never changes the default.
30. Any method can be removed (Carter, 2026-12-28). Removing the one on autopay turns autopay off. Removing the default
    makes the newest one left the default, unless the customer marks another. With none left, rule 13 applies.
31. Card and bank numbers go only into the card vault's own form, never through this app.

## Edges

| Outside | Used for | Where |
|---|---|---|
| ionservice | the customer, and making the work order. Never ION directly | `src/ion.ts`, the only file with ION's ids |
| commsservice | emails to the office. Never an email provider directly | `src/email.ts` |
| Postgres | two tables, `offers` and `ion_requests`, in this app's own database | `schema.sql`, `src/store.ts` |
| qboservice (payment) | the wallet, the charge, and the number on the payment. Never QuickBooks directly | not built |
| card vault (payment) | the form that adds a method, shown inside our page | not built |
| jpsinternal's customer portal API (payment) | the wallet code, and reading and changing the wallet: add, remove, default, autopay. Nothing else (Carter, 2026-12-28) | not built |

It does not use jpsinternal's code or its database.

## Still open

- The portal API answers only after the code is entered, and names methods by its own ids. The payment page needs the default
  before that, asked by QuickBooks customer id and answered with QuickBooks' id for the method. That one read is missing.
- Service billing charges the newest method, not the default. Until that changes, a new default does not decide what later
  service work is charged to.
- Bank accounts: included above. A bank payment can still bounce days after it is accepted.
- The numbers in rule 16, the thirty minutes in rule 26, and whether the portal's code email reads right for this page.
- Tax: a taxable flag per kind and the rate for each county (7% in Glynn; St. Marys to confirm). The salt cell clean is
  not taxed, so the page has no tax row yet.
- The kinds after the salt cell clean (pump basket, pressure gauge): their wording and their ION items.
- The ticket's photo: the approved design shows it, but the offer does not hold one yet. Airtable's photo links expire, so
  the app would have to keep a copy.
