# The model

What this app knows, and the rules it keeps. Change this first, then the code.

## What it is for

A technician's report becomes one or more follow-ups, each one issue with what we recommend. The customer gets one link to their
follow-ups and accepts or declines each recommendation. Every answer is kept with exactly what the customer was shown,
so it can be cited later. Accepted work becomes one work order in ION, on assignment pending for the office, and the
customer chooses how to pay for it on the same page: a card or bank account on file, or an invoice by email. The only
things this app sends to a customer are a payment's receipt, which QuickBooks sends, and the code that opens their wallet.

**Built today:** links for work with a price, approved item by item, and the work order. **Agreed here first and not
built yet:** payment, marked (payment); and follow-ups with or without an estimate, declining, swapping and the kept
record, marked (answers).

## Words

- **Report** (answers): what a technician sent in from one visit: their own words, photos, whether equipment was left
  off, the customer and the office. Holds the id of the ticket it came from, if any, and a dated log of notes with who
  wrote each. One report can name several issues, so one or more follow-ups come from it.
- **Follow-up** (answers): one issue from a report, with one recommendation, with an estimate or without. The office names
  the issue and sets the recommendation, and assigns it to someone. It lives on after its link closes, until the office
  closes it with an outcome.
- **Issue**: what the technician reported about one piece of equipment, or the chemicals that are low or out: one or
  more findings from a fixed list, and optional additional details in our words.
- **Recommendation** (answers): what we advise for the issue. With an estimate, it is work we do for a price. Without
  one, it is something the customer does, such as restocking a chemical, and there is nothing to charge.
- **Estimate** (answers): the rows of work and prices we put to the customer for one follow-up. Ours, not an ION
  estimate.
- **Option** (answers): one of several estimates that would each answer the same follow-up. The customer has one
  picked at a time and can swap it. For a salt cell off in cold water: a chlorine floater, or a tablet chlorinator.
- **Row** (answers): one line of an estimate: one work, its price. Every row belongs to one follow-up.
- **Work**: one thing we can do for a price (`src/catalog.ts`): its title, usual price, the page's four sections (why it
  matters, what's included, why it's a separate service, how often), the technician's note, and the findings it answers.
  Today only the salt cell clean. The code calls it a kind.
- **Notice** (answers): one link to one customer, holding one or more of their follow-ups. Holds the customer as ION had
  them that day (id, name, address), the visit (its date and the technician's first name), who made it, and the link's
  token. The code calls it an offer.
- **Answer** (answers): accepted or declined, for one follow-up. Kept as a record (rules 37 and 38).
- **Outcome** (answers): how a follow-up ended, set by the office when it closes it.
- **Account ID**: ION's customer id, under the name the customer sees on the page.
- **ION request**: the exact call to ionservice that an approval becomes, kept with what came back: when it was sent,
  how many times, the status and the whole answer.
- **Work order**: ION's. We keep only its number.
- **Payment choice** (payment): how the customer pays for one approval: a method, or an invoice.
- **Method** (payment): a card or bank account in the customer's QuickBooks wallet. We keep its QuickBooks id, brand and
  last four digits with the payment, never a full number.
- **Wallet** (payment): all the methods QuickBooks has for the customer. Read each time the page opens, never copied.
- **Default** (payment): the method shown first. jpsinternal holds it: the one the customer chose, or the newest when
  they have not chosen.
- **Autopay** (payment): the method charged for monthly maintenance. jpsinternal holds it, on the maintenance agreement.
  It is separate from the default.
- **Payment request** (payment): the exact charge an approval asks for, kept with what came back, as an ION request is.
- **Wallet code** (payment): a short code sent to the email QuickBooks has for the customer. It proves who is asking
  before the wallet page opens.

## A follow-up's life (answers)

```mermaid
stateDiagram-v2
    [*] --> New: reported
    New --> Sent: put on a notice
    Sent --> New: link closed with no answer
    Sent --> Accepted: on the link or by phone
    Sent --> Declined: on the link or by phone
    Declined --> Sent: put to the customer again
    New --> Closed: customer not needed
    New --> Accepted: by phone
    New --> Declined: by phone
    Accepted --> Closed: office records the outcome
    Declined --> Closed: office records the outcome
```

## What an answer does (answers)

| | Accepted | Declined |
|---|---|---|
| **With an estimate** | Its rows go on the work order, and into the total to pay | No work, no charge. The customer has taken responsibility |
| **Without an estimate** | The customer has said they will do it. No work order, no charge. The office checks that it was done | No charge. The customer has taken responsibility |

## A notice's life

```mermaid
stateDiagram-v2
    [*] --> Open: made
    Open --> Closed: withdrawn, replaced, or 14 days
    Open --> Answered: no work accepted
    Open --> Waiting: work accepted, invoice chosen
    Open --> Paying: work accepted, method chosen
    Paying --> Open: charge refused
    Paying --> Waiting: paid
    Waiting --> Made: ION gives the number
    Waiting --> Office: refused, unclear, or 20 hours without an answer
```

Until payment is built, accepted work goes straight from Open to Waiting.

## From accepted work to work order

```mermaid
flowchart LR
    A[Customer submits answers<br/>with accepted work] -- invoice --> B[ACL translates the notice<br/>into an ionservice request]
    B --> C[Answers and request<br/>saved together]
    C --> D[Saved request sent]
    D --> E[Outcome recorded on the request<br/>and on the notice]
    E -- no answer --> D
    E -- needs a person --> F[Office told]
    A -- method --> P[Payment request saved]
    P --> Q[Method charged]
    Q -- paid --> B
    Q -- refused --> R[Nothing saved,<br/>customer picks again]
    Q -- no clear answer --> Q
    E -- made and paid --> W[Work order number added<br/>to the QuickBooks payment]
```

## Rules

1. Only active customers of the Brunswick and St. Marys offices.
2. A notice has at least one follow-up. No piece of work is on it twice, and every price is above zero.
3. Every follow-up says what was found, only in the words of the fixed list.
4. A follow-up is on at most one open link. The same notice again is the same link; a different one that shares a
   follow-up with it replaces it.
5. The token is random. The link itself never carries an account ID or work order number.
6. Opening the link answers nothing. Only the button does.
7. The first submission stands. Asking again takes a new link.
8. One submission makes at most one ION request, saved before it is sent, and at most one work order, with a line for
   each accepted row. A resend is the saved request to the character, under the same key.
9. An order that was refused, or may have gone through without an answer, is never sent again. The office is told.
10. The office is also told when an order is an hour late, or reads back differently in ION.
11. A customer's name is never in an email subject. It is never on the page either, which shows the account
    ID and the street (Carter, 2026-12-23).

### Payment

12. The method is charged at approval, before the work order is made (Carter, 2026-12-28).
13. The page shows the default, already picked, with Manage wallet beside it, and an invoice by email as the other
    choice. With no method on file, that choice reads No card on file and cannot be picked, Manage wallet stays beside
    it, and the invoice is picked (Carter, 2026-12-28).
14. One approval makes at most one charge, for the total of the accepted rows. The payment request is saved before it is
    sent. A resend is the same request under the same key, which cannot charge twice.
15. A refused charge saves nothing, no answers either. The link stays open. The customer takes the invoice, or sets
    another default in Manage wallet and tries again, which is a new payment request.
16. With no clear answer the link is held: no second approval, no withdrawal, no expiry. The same request is sent again
    until there is an answer. The office is told after an hour.
17. Money taken but not yet written in QuickBooks counts as paid. The work order goes ahead and the same request is sent
    again until QuickBooks has it.
18. Once a paid order has its work order number, that number is added to the QuickBooks payment, so service billing
    applies it to the invoice and does not charge again.
19. When an invoice is chosen, the work order carries `*bill*`, which service billing reads as send the invoice and do
    not charge. Without it a customer with a method on file would be charged anyway.
20. If the wallet cannot be read, the page offers the invoice only. It never says there is no method on file.
21. When the office is told about an order, it is also told whether the work is already paid.
22. The app never refunds. The office does that in QuickBooks.

### Wallet

23. The payment page shows one method: the default. Everything else, adding the first method included, is done in Manage
    wallet, a modal over the payment page (Carter, 2026-12-28).
24. Manage wallet looks and reads like Payment methods in the customer portal (Carter, 2026-12-28). It lists every
    method with its status and expiry, says which is the default and which is on autopay, and is where one is added or
    removed. To pay with a different method, the customer makes it the default.
25. Manage wallet opens only with a wallet code, because the link has no sign-in and changing the default or autopay
    needs one (Carter, 2026-12-28). With no email in QuickBooks, Manage wallet is not offered, so a customer with no
    method either can only choose the invoice.
26. The wallet code is the customer portal's sign-in code: it works for ten minutes and five tries. Once entered, it
    keeps the wallet open in that browser for thirty minutes. If the email reaches more than one account, the wallet is
    the one of the customer on the link, never another.
27. Default, autopay and removals are marked first. Save lists what will change, applies all of it together, and closes
    the modal. The payment page then shows the default. Closing without saving changes none of them. The code, adding a
    method and the confirmation are steps in the same modal, never a second one on top.
28. An added method is in the wallet as soon as the card vault takes it, saved or not. It becomes the default only if
    the customer marks it, or if it is the only one, and then the payment page has it picked. jpsinternal makes a newer
    method the default, so after one is added the app sets the default that stood before.
29. Autopay is never required (Carter, 2026-12-28). It can be moved, turned off or turned on. Turning it on needs the
    terms of service agreed to; turning it off says the customer then pays each invoice themselves. Changing the default
    never moves autopay, and moving autopay never changes the default.
30. Any method can be removed (Carter, 2026-12-28). Removing the one on autopay turns autopay off. Removing the default
    makes the newest one left the default, unless the customer marks another. With none left, rule 13 applies.
31. Card and bank numbers go only into the card vault's own form, never through this app.

### Recommendations and answers

32. A follow-up put to a customer has an estimate or it does not (Carter, 2026-12-28). The office sets that first, and
    the page shows which it is.
33. The customer accepts or declines each follow-up, estimate or not (Carter, 2026-12-28). None is answered for them,
    and the button works once all are answered, so nothing closes by being overlooked. The button says what it will do.
34. Each issue and its estimate rows point to each other on the page (Carter, 2026-12-28). A follow-up without an
    estimate has no row.
35. Where a follow-up has several options, the first is shown and Swap changes it (Carter, 2026-12-28). Swapping changes
    that follow-up's rows and the total, and clears its answer if it had one. Accepting accepts the option showing. Declining declines them
    all.
36. Declining opens a modal, which the customer must confirm (Carter, 2026-12-28). Proposed words: "You are responsible
    for handling this issue. Maintenance may be paused if equipment is not working, or if our technicians do not have
    all the materials they need on site to perform service." Its buttons are Decline and Go back. Until the answers are
    submitted, the customer can still change one.
37. An answer is a record to cite later (Carter, 2026-12-28). It keeps what the customer was shown: the visit, the
    issue, the recommendation, every option with its rows and prices, the option showing, and for a decline the modal's
    words. With it: accepted or declined, when, and how it came in: which link, or by phone and who on staff recorded
    it.
38. An answer is never changed or deleted, not when the catalog's words or prices change, and not when the customer is
    asked again. A new answer is added beside the old one.
39. An answer on the link says it came through the link sent to this customer. There is no sign-in, so it does not prove
    which person pressed the button.
40. Payment is asked for only when a row is accepted. With none, the answers are saved and that is the end of the link.
41. A decline pauses nothing by itself. Pausing maintenance is the office's decision, made in ION.
42. The office sees every answer. Accepting without an estimate leaves the follow-up open until the office confirms it
    was done.
43. Staff can record an answer given by phone. They see the same recommendation, prices and decline words to read out,
    and the answer says it was by phone. Accepted work makes the work order the same way, paid by invoice. It closes any
    open link holding that follow-up.
44. Closing a follow-up takes an outcome, who closed it and when. The outcome is kept beside the answers.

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

- The list of outcomes. Proposed: work order made, customer handling it, customer declined, customer not needed, no
  answer.
- Where reports come from. Technicians file them in a form that saves to jpsinternal's database, and Airtable is a copy.
  Receiving them here crosses into jpsinternal, so it needs Carter's decision. It comes with the migration plan.
- How staff sign in, which rules 37, 43 and 44 need to name who did it. That comes with the office page.
- An option with no charge, such as running the heater for a cold salt cell: is it an estimate row at $0.00, or left
  out?
- ION's items for the floater and the chlorinator, the chlorinator's exact price, and which work order type is used when
  accepted work is of more than one kind.
- What the follow-up email shows as next step and price when there are several options. Its format is final, so this
  uses the fields it has.
- The portal API answers only after the code is entered, and names methods by its own ids. The payment page needs the
  default before that, asked by QuickBooks customer id and answered with QuickBooks' id for the method. That one read is
  missing.
- Service billing charges the newest method, not the default. Until that changes, a new default does not decide what
  later service work is charged to.
- Bank accounts: included above. A bank payment can still bounce days after it is accepted.
- The numbers in rule 16, the thirty minutes in rule 26, and whether the portal's code email reads right for this page.
- Tax: a taxable flag per kind and the rate for each county (7% in Glynn; St. Marys to confirm). The salt cell clean is
  not taxed, so the page has no tax row yet.
- The kinds after the salt cell clean (pump basket, pressure gauge): their wording and their ION items.
- The ticket's photo: the approved design shows it, but the offer does not hold one yet. Airtable's photo links expire,
  so the app would have to keep a copy.
