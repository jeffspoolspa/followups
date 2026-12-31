# Follow-up model

Approved by Carter, 2026-12-29, and its tools on 2026-12-30. With its diagrams: https://claude.ai/artifact/3wFhKzEjxdthWDCp9dqpgi

A technician submits the issues found on a visit, each issue that needs one gets a proposed action, and every issue ends
with a recorded resolution.

## Terms

The catalogs describe what can go wrong and what we can do about it, and the office edits them. The records hold what
happened. Changing a catalog row changes what the app does, without new code.

| Term | Level | What it means |
|---|---|---|
| Type | Catalog | The broad group an issue belongs to, such as equipment or chemical refill. The office adds it first, then adds subtypes to it and removes them from it. |
| Subtype | Catalog | A choice within one type, such as salt cell under equipment or bicarb under chemical refill. The office adds issues to it and removes them from it. |
| Catalog issue | Catalog | One specific thing a technician can report, such as calcium build-up on a salt cell. It is added to one subtype and stays there, and says whether it needs an action. It can use one details template. |
| Other | Catalog | What a technician picks when the catalog lacks something, at any level: no type fits, no subtype fits, or no issue fits. The technician gives it a label, such as Cracked Housing, separate from their note. It is never a catalog row itself. |
| Catalog action | Catalog | Something we can do about an issue, such as a salt cell clean. It has no price. It has one tool, and one that creates an estimate can have a default template for it. |
| Tool | Catalog | What carries an action out, with a fixed set of inputs: Create Estimate, Create Quality Control, Update Task Notes or Reschedule Visit. The office picks one for each action. The tools themselves are in the code, because each makes its own call to ION. |
| Tool input | Record | What the office fills in to start an action, in the shape its tool needs. Create Quality Control takes a day, a technician and what to check. Update Task Notes takes a task, the note it had and the whole new note. Reschedule Visit takes a visit, its new day and its new technician. An estimate is filled in on its own, before it is sent. |
| Match | Catalog | Says that a catalog action fixes a catalog issue, and in what order of preference. Many issues can match the same action. |
| Estimate template | Catalog | Saved parts and services, each picked from the live list, with its quantity, its price and whether it is taxed. As an action's default, it fills in that action's estimate. The office can also pick one to fill in a blank estimate. |
| Details template | Catalog | What a customer can open on their page to read more about an issue. The office builds it from the predefined sections, each used at most once, in the order it wants. Many issues can use the same one, and an issue without one shows nothing to open. |
| Section | Catalog | One titled part of a details template: Why it matters, What's included, Why it's a separate service or How often. The office picks which to use and writes the text, which can have bold, italics, links, bullets, numbered steps and photos. The titles themselves are in the code, so every issue reads the same way. |
| Details photo | Catalog | A picture the office put in a details template. It is never changed, only taken out or replaced by another. It is not a technician's photo of a customer's equipment. Anyone with its address can open it, because customers don't sign in. |
| Action lookup | Domain service | Takes one issue and returns the actions that match it, best first. Nothing else reads the action catalog. |
| Visit | Record | The stop at a customer's pool that a follow-up came from. It is linked once a person confirms the match, and only the link, day and technician are kept. |
| Lookup | View | A live question to another system, asked in our terms. Its results are shown, never saved. |
| Visit log | View | What the technician recorded at a visit: readings, chemicals, notes and photos. It is read live each time and never saved. |
| Listed item | View | A part or service on the other system's live list, with its name, part number, price and whether it is taxed. Only what can go on a work order is listed. |
| Listed task | View | One of the customer's current tasks as ION has it now: its work, how often it repeats, its technician and its whole note. |
| Listed work order | View | An estimate or a work order as ION has it now: its date, stage (estimate, scheduled or done), lines, total, and the day an estimate was last sent to the customer. In ION an estimate is a work order of the type ESTIMATE. |
| Possible match | Record | A listed work order the check found for this customer that may already cover an estimate. It waits for the office, which links it or says none of these. One the office answered isn't brought up again. It is worked out from the history, not kept apart. |
| Follow-up | Record | One submission from a visit. It holds every issue found, and issues with the same best match share one action and its estimate. A blank estimate stays with one issue, because each may need a different part. Its status is worked out from its issues: the earliest stage any of them is at. |
| Domain event | Event | Something that just happened to a follow-up, an issue or a catalog, named in the past tense. Other workflows can start from it. |
| Issue | Record | One catalog issue found on one visit. One that came in as Other has no catalog issue until the office links it, and goes by the technician's label. It keeps that label and the type and subtype it was picked under, if any. It has its own note, photos, matches, at most one action at a time, and a status: to review, waiting on customer, in progress or resolved. |
| Action | Record | What we do about one or more issues, from the action catalog. It goes from proposed to in progress to completed, and holds its estimate and its linked record. The office can't change which action an issue gets. To change it, they edit the catalog. |
| Estimate | Record | The parts and services that fulfill one action, with their prices. The customer approves or denies it, and once approved it becomes one work order: the ION estimate it is linked to, or a new one if it isn't linked. It starts as a copy of the action's default template, or blank if there is none, and the office can edit it until it is sent. |
| Outcome | Record | The customer's answer to one estimate: approved or denied, by whom and when. Denied means the customer will handle it. A denied one can be reopened and answered again, and the history keeps both. An approval stands. |
| Linked record | Record | A pointer to a record in another system: an action's estimate or work order in ION, the task it made or changed, the visit it moved, the visit a follow-up came from, or the listed item an estimate line was picked from. |
| Notice | View | What the customer reads: the visit, and each item with what was reported, the next step and the price. The email, the text and the page their link opens are all made from it, but only the page shows prices and the issue's details, and the text names no items. It never holds the technician's or the office's notes. |
| Customer link | Record | The one address that opens a sent follow-up's page. It ends in a long random key, which is all that lets the customer in, so it holds no name or account number. |
| Conversation | Record | One follow-up's texts, emails and calls with its customer, from the moment it is sent. It sits beside the follow-up, and keeps only when the customer last replied and how far the office has looked, for texts, emails and calls each. |
| Message | View | One text or email in a conversation, from the customer or from us. commsservice has them all, so they are read live each time and never saved here. |
| Call | View | One phone call with the customer, either way: when it was, whether it was answered, how long it took, and commsservice's summary of it if it was recorded. It is only shown. Nobody is called from here. |
| Reply | View | A message or a call from the customer. It never approves or declines anything and never moves an issue: the office reads it and records the answer. |
| Handled internally | Record | The office takes care of an issue without asking the customer, so it is left out of the notice. It is in progress until the office marks it done. |
| Resolution | Record | How an issue ended: fixed, handled by the customer, no action needed, not an issue, or skipped. Skipped means it is real, but nothing will be done about it. |
| Office note | Event | What the office wrote on a follow-up, such as a call with the customer, with who and when. The technician's own words stay on the issue. |
| History | Record | The domain events of one follow-up or one issue, in order, with who and when. The follow-up keeps what happened to the submission as a whole, and each issue keeps what happened to it. |

## Model

The code is `src/Domain`: `Catalogs`, `FollowUps`, `Events` and `ActionLookup`.

```mermaid
stateDiagram-v2
    [*] --> ToReview: submitted
    [*] --> Resolved: needs no action
    ToReview --> WaitingOnCustomer: sent, or linked to an estimate ION already sent
    ToReview --> InProgress: office starts an action or handles it internally, or customer approves by phone
    ToReview --> InProgress: linked to a work order already scheduled
    ToReview --> Resolved: not an issue, skipped, needs no action, or linked to a work order already done
    WaitingOnCustomer --> InProgress: EstimateApproved
    WaitingOnCustomer --> Resolved: EstimateDenied
    InProgress --> Resolved: ActionFinished, or the office marks it done
    InProgress --> ToReview: job cancelled, or one handled internally or visited is reopened or changed
    Resolved --> WaitingOnCustomer: a declined issue is reopened after it was sent
    Resolved --> ToReview: any other declined, dismissed or skipped issue is reopened, or a wrong link is undone
    InProgress --> ToReview: a wrong link is undone
    WaitingOnCustomer --> ToReview: a wrong link to an estimate ION sent is undone
```

These are the stages of one issue. A follow-up is at the earliest stage any of its issues is at.

### Events

A workflow ends by raising an event, and never calls the next workflow itself. Events are saved with what they happened to,
in one transaction, and are its history.

| Event | Kept on | Raised by | What starts from it |
|---|---|---|---|
| FollowUpSubmitted | Follow-up | SubmitFollowUp | ProposeActions |
| FollowUpSplit | Follow-up, both of them | SplitFollowUp | Nothing |
| FollowUpSent | Follow-up | SendToCustomer | NotifyCustomer |
| MessageWritten | Follow-up | WriteMessage | Nothing |
| FollowUpResolved | Follow-up | Whichever workflow resolves the last open issue | Nothing |
| VisitLinked | Follow-up | LinkVisit | Nothing |
| NoteAdded | Follow-up | AddNote, ImportFollowUps, SyncTickets, NotifyCustomer when an email or a text didn't go | Nothing |
| ActionProposed | Issue | ProposeActions, RefreshProposedActions | CheckWorkOrders, and the office reviews |
| EstimateEdited | Issue | EditEstimate, LinkWorkOrder and CheckSentEstimates when ION's lines replace ours | CheckWorkOrders |
| WorkOrdersFound | Issue | CheckWorkOrders | Nothing, the office answers |
| MatchesDismissed | Issue | LinkWorkOrder | Nothing |
| WorkOrderAsked | Issue | LinkWorkOrder, when the office adds our estimate to ION | CarryOutActions |
| WorkOrderRefused | Issue | CarryOutActions | Nothing. The office makes a work order in ION and links it, or starts the action again |
| IssueChanged | Issue | ReviewFollowUp, AddIssueToCatalog | ProposeActions, for that issue |
| EstimateApproved | Issue | RecordOutcome | Its action and issues move to in progress, and CarryOutActions starts |
| ActionStarted | Issue | StartAction, for an action with no estimate, with its tool input | The same |
| EstimateDenied | Issue | RecordOutcome | Its issues are resolved |
| IssueHandledInternally | Issue | ReviewFollowUp | Its issues move to in progress, and no other workflow starts |
| RecordLinked | Issue | CarryOutActions, LinkWorkOrder | Nothing, ION does the work |
| LinkedEstimateSent | Issue | LinkWorkOrder, CheckSentEstimates | Its issues wait on the customer |
| RecordUnlinked | Issue | LinkWorkOrder | Nothing |
| ActionFinished | Issue | FinishAction | Its issues are resolved, or go back to review if the job was cancelled |
| IssueResolved | Issue | Whichever workflow ends the issue | Nothing |
| IssueReopened | Issue | ReviewFollowUp | Nothing |
| CatalogChanged | Neither | EditCatalog, AddIssueToCatalog | RefreshProposedActions |

## Workflows

Each workflow is one file in the application layer. All but EditCatalog are tracked on the follow-up: they move the status of its issues and raise events, which go in the history of the follow-up or the issue.

### SubmitFollowUp

Starts when a technician submits a visit's issues, or the office adds one. The form reads its choices (type, then subtype, then issue) straight from the issue catalog, leaves out retired rows, and submits catalog issue ids. At each level the technician can pick Other instead and label what they found. It is submitted with that label and the type and subtype they got to. The form brings the follow-up's id, so sending it again after a lost signal adds nothing. It saves the follow-up and ends by raising FollowUpSubmitted.

### ImportCatalog and ImportFollowUps

Used only for the move from Airtable, and removed after the switch. ImportCatalog adds the catalog rows in a file that aren't there yet, by name, and never changes a row the office already has. ImportFollowUps submits each follow-up in the file with the technician and time it was reported, and adds each dated line of its Airtable notes as an office note. Each has its own id, so running a file twice adds nothing. From there they go through ProposeActions like any other.

### SyncTickets

Used only until the technicians' form is live. Every few minutes it gets the Brunswick tickets from Airtable, one way: nothing goes back.

- An open ticket that isn't here yet is submitted as one follow-up with one issue, which comes in as Other with Airtable's issue as its label. The office links it to the catalog.
- A note written there since is added here, with who wrote it and the day.
- A ticket marked Scheduled there is handled internally here, and one marked Done is marked done. If the office already worked on it here (sent it, edited its estimate, or linked it to ION), only a note says so.

It never changes or removes anything the office did here, and a follow-up from the technicians' form is left out.

### ProposeActions

Starts on FollowUpSubmitted, and on IssueChanged for the one issue that was corrected or linked. An issue that isn't linked to the catalog yet is left alone. Each action whose tool creates an estimate gets it here, from the action's default template or blank. The result is saved, so opening a follow-up never runs the lookup. If an issue has no match, the office adds one in the catalog, and it flows down to the issue.

### RefreshProposedActions

Starts on CatalogChanged, for every open follow-up that has not been sent. It replaces every action that is still proposed, with its estimate, so a new template price reaches them. An estimate the office edited, or that is linked to ION, is kept if its issue still gets the same action.

### ReviewFollowUp

Starts when the office opens a follow-up that is to review. It shows the actions as saved, and the office can correct an issue (which gets it a new proposed action), link one that came in as Other to a catalog issue in the same way, mark it as not an issue, skip it, or handle it internally. An action that has no estimate is started with StartAction. Marking it as not an issue or skipping it drops its proposed action and resolves it. Handling it internally keeps the action and leaves it out of the notice, until the office marks it done.

The office can reopen an issue that was declined, dismissed, skipped, handled internally or visited, with every issue sharing its action, also once the follow-up is sent. A declined one that was sent waits on the customer again, so they can answer on the same link or the office can record it. Anything else goes back to review. EditEstimate and SplitFollowUp are part of this stage too, each as its own workflow.

### AddIssueToCatalog

Starts when the office decides that an issue that came in as Other should be in the catalog. It starts from the technician's label, which the office can reword. It adds the catalog issue, with its type and subtype if they are new, and links the issue to it. From then on technicians can pick it. A follow-up can't be sent until every issue in it that is to review is linked.

### EditEstimate

Starts when the office adds or changes the parts, services or prices on an estimate in review, such as a blank one for a pump basket. It changes that customer's estimate only, never the template or the action. An estimate needs a price, and every line picked from the live list unless it is linked to an ION estimate, before it can be sent.

### CheckWorkOrders

Starts on ActionProposed and EstimateEdited, so also when a template fills an estimate in. For an estimate in review that isn't blank or linked, it asks ION for the customer's open estimates from the last 12 months, and for work orders dated from 30 days before the follow-up was submitted. Those sharing a part or service come first. It only brings up possible matches the office hasn't answered. It never links anything and never makes a work order. The estimate can't be sent or approved until the office answers them.

### CheckSentEstimates

Runs every five minutes. For each linked estimate still in review, it reads ION again. Once ION has sent it to the customer, its issues wait on the customer and our estimate takes its lines, as in LinkWorkOrder. It never sends anything.

### FindWorkOrders and LinkWorkOrder

FindWorkOrders starts when the office opens the possible matches or presses Find in ION, which shows everything from the last 12 months. LinkWorkOrder saves what the office decides:

- It links one. A linked estimate leaves the issue in review, and its lines replace ours, unless nothing on it is priced yet. If ION already sent it to the customer, the issues wait on the customer without anything being sent. It stays off our email and customer page, and the office records the answer by phone. CheckSentEstimates does the same for one ION sends after it was linked. A linked work order that is scheduled moves the issues to in progress, and one that is done resolves them as fixed, so either way the customer isn't asked.
- None of those found is for this estimate.
- It unlinks a wrong one, until we ask the customer or an answer is recorded. If the link had moved the issues, they go back to review.
- It adds our estimate to ION as an estimate, once it is priced, picked and has no possible match waiting. CarryOutActions makes it.

### SplitFollowUp

Starts when the office moves one or more issues into their own follow-up, to track them separately. Only issues still to review can move. They keep their notes, photos, proposed actions and history, so the lookup doesn't run again.

### FindVisits and LinkVisit

FindVisits starts when the office presses Find visit. It asks the system that has the visits for this customer's, three days either side of the day the follow-up was submitted, and shows the likeliest first: the nearest day, then the same technician. The office confirms one, even when there is only one, and LinkVisit saves it. A wrong pick is replaced by linking the right one.

### ViewVisitLog

Starts when someone opens the log of the linked visit, or of the visit an action made or moved. It is read live and changes nothing.

### StartAction

Starts when the office fills in the input of an action whose tool isn't Create Estimate. It checks the input, saves it, and moves the action and its issues to in progress. CarryOutActions then makes the call.

- Create Quality Control: a day, a technician and what to check.
- Update Task Notes: the office picks one of the customer's current tasks from FindTasks and edits its whole note, which replaces the old one. It is stopped if someone changed the note since it was read. The history keeps both notes.
- Reschedule Visit: the office picks a visit from FindVisitsToMove, the linked one first if it can still be moved, and gives it a new day and technician. A visit that is already logged can't be moved. If the linked visit moves, the link follows it.

A changed note is done as soon as ION has it. The other two wait for the visit. Once it is done, the office opens its log from the action and decides: mark it done, change the issue to what was found, which gets it the action the catalog has for that, or put it back to review. The history keeps the visit and still opens its log.

### FindTasks and FindVisitsToMove

Start when the office starts an action that changes a task's note or moves a visit. FindTasks reads the customer's current tasks with their notes. FindVisitsToMove reads their visits that aren't logged, from today to 60 days ahead, and the linked one if it is earlier. Both are read live and save nothing.

### FindPartsAndServices

Starts when the office types in a line of an estimate or an estimate template. Picking a listed item copies its name, price and tax setting, and keeps the link, so an approved estimate can become a work order without matching names by hand. The office can still change the price. A template can't be saved until every line is picked from the list, so an estimate that starts from one needs no picking. A line of an estimate can be typed by hand, but the estimate can't be sent until every line is picked, unless it is linked to an ION estimate, which already is the work order it becomes.

### AddNote

Starts when the office writes a note on a follow-up, at any stage. It changes nothing else.

### PreviewFollowUp

Starts when the office opens the preview of a follow-up that is to review. It makes the notice and shows it as the email, the text and the page, with the customer's email address and phone number from ION: the mobile number, or the office phone if there is no mobile. It changes nothing, so it can be opened before every price is in.

### SendToCustomer

Starts when the office presses Send, after checking the address and the phone number. It goes to either or both: clearing one leaves it out. The whole follow-up goes out as one link, the same in both, and it can't be unsent. From then on catalog changes no longer reach it.

### NotifyCustomer

Starts on FollowUpSent, and emails and texts the notice with the customer link, to whichever the office chose. Each is tried again until it goes, always with the same key, so the customer never gets it twice. One that is refused, or a text that may not have gone, is noted on the follow-up. A text is refused once the customer has replied STOP. If neither the email nor the text is known to have gone, the office also gets an email, and takes the answers by phone.

### CheckReplies

Runs every five minutes. For each follow-up that was sent and isn't resolved, it asks commsservice for the latest text and call from the phone number it was sent to, and the latest email in its own thread. One later than what the office has seen marks the follow-up as replied, until the office opens it. If commsservice doesn't answer, the next check finds the same reply, so nothing is missed. It never sends anything.

### ReadConversation

Starts when the office opens a follow-up that was sent, resolved ones included. It shows texts and calls together, and emails by themselves, oldest first, both ways: also what was typed in RingCentral or Gmail, but not what another app sent through commsservice, such as an invoice. The texts and calls are all those with that number since it was sent. They can't say which follow-up they are about, so a customer with two sent follow-ups shows them on both. The emails are only those in the follow-up's own thread: the one it went out as, what the office wrote from it, and what answers those. Any other email, even from the customer, isn't about this follow-up and stays in the inbox. Each shows its words, and the notice shows as the email the customer got, with a link that can't be pressed. If texts, emails or calls can't be read, the page says which. SeeReplies marks what was shown as seen, so a reply on the side that isn't open stays new, and the page says it is there.

### WriteMessage

Starts when the office writes to the customer from a follow-up that was sent, by text or by email, to where that follow-up went. An email answers the customer's latest one, or the one the follow-up went out as when they haven't written, so it lands in the same thread. It goes once, right away. If it is refused, such as after a STOP, the page says so and keeps what was typed, and nothing goes out later by itself. The history keeps that a message was sent, by whom and when. The words stay in commsservice.

### OpenLink

Starts when the customer opens their link. It shows the notice with the answers given so far, and changes nothing.

### RecordOutcome

Starts when the customer submits the page, which answers everything still waiting at once, or staff record an answer to one estimate that came by phone or in a reply. Each outcome keeps exactly what the customer was shown. Each outcome answers one estimate and raises one event, and the follow-up updates the issues that event covers. EstimateApproved moves the action and its issues to in progress. EstimateDenied resolves its issues as customer handling. The follow-up is resolved once all its issues are, so here only when nothing was approved. A customer who declined can still accept: the office reopens it and records the new answer, or the customer gives it on their link, and both stay in the history. One confirmation covers everything denied.

### CarryOutActions

Starts on EstimateApproved, on ActionStarted and on WorkOrderAsked. An approved estimate always becomes its own work order in ION. If it isn't linked, a new general work order is made with its lines. If it is linked, that ION estimate becomes the work order: its type is changed to a general one that is invoiced when closed. A note tells the office to set its status, technician and terms, which ionservice can't change yet, and says so if its total isn't what the customer approved. If ION refuses the change, the note says why and the office makes it by hand. WorkOrderAsked makes an ION estimate instead. Either is tried again until ION answers, always with the same key, so there is never a second one, and is then linked to the action. If ION refuses it, the follow-up says why, and the office links one by hand. A declined estimate is left as it is in ION.

ActionStarted makes the call its tool stands for, tried again the same way, and links the task or visit to the action. Create Quality Control makes a one-day task, for now always with the quality control service and profile. Update Task Notes replaces the task's note, and leaves it alone if someone changed it meanwhile. Reschedule Visit moves that one visit, and leaves the task as it is. If ION refuses, the follow-up says why and the office can start it again. Combining several estimates on one work order can be added later.

### FinishAction

Starts when a linked record is finished in its own system, such as a work order closed in ION, or as soon as a task has its new note. The action is completed, and every issue it covers is resolved. The follow-up is resolved once every issue is. What a diagnosis finds goes on a new follow-up. A cancelled job goes back to review with a fresh copy of its action and estimate. The old action stays in the issue's history.

### EditCatalog

Starts when the office adds, changes or retires a catalog row, estimate and details templates included. An issue's details template can also be edited from a follow-up. It is still the catalog's, so the text changes for every issue that uses it. A type is added first, subtypes are added to and removed from a type, and issues are added to and removed from a subtype. A removed one is retired. Everything changed by one press of Save is saved together, or not at all. This is the only way to change which action a catalog issue gets, and it flows down to every open issue that has not been sent. Follow-ups already sent keep the actions and prices they had. A photo in a details template is kept as soon as it is picked, made smaller first, and customers see it once the template is saved. A details template is read each time the customer's page opens, so a change to one shows on follow-ups already sent too.
