# Follow-up model

Approved by Carter, 2026-12-29. With its diagrams: https://claude.ai/artifact/3wFhKzEjxdthWDCp9dqpgi

A technician submits the issues found on a visit, each issue that needs one gets a proposed action, and every issue ends
with a recorded resolution.

## Terms

The catalogs describe what can go wrong and what we can do about it, and the office edits them. The records hold what
happened. Changing a catalog row changes what the app does, without new code.

| Term | Level | What it means |
|---|---|---|
| Type | Catalog | The broad group an issue belongs to, such as equipment or chemical refill. |
| Procedure | Fixed in code | What the app does once an action is approved: create a work order, or book a return visit. |
| Subtype | Catalog | A choice within one type, such as salt cell under equipment or bicarb under chemical refill. |
| Catalog issue | Catalog | One specific thing a technician can report, such as calcium build-up on a salt cell. It belongs to a subtype and says whether it needs an action. |
| Catalog action | Catalog | Something we can do, with its price, who approves it and its procedure. An estimate action has no set price: the office fills in the part and price for each customer. |
| Match | Catalog | Says that a catalog action fixes a catalog issue, and in what order of preference. Many issues can match the same action. |
| Estimate template | Catalog | Saved parts and prices the office can pick to start an estimate, then adjust for the customer. |
| Action lookup | Domain service | Takes one issue and returns the actions that match it, best first. Nothing else reads the action catalog. |
| Visit | Record | One stop at a customer's pool, as ION has it. |
| Follow-up | Record | One submission from a visit. It holds every issue found, and issues with the same best match share one proposed action. Its status is worked out from its issues: the earliest stage any of them is at. |
| Domain event | Event | Something that just happened to a follow-up, an issue or a catalog, named in the past tense. Other workflows can start from it. |
| Issue | Record | One catalog issue found on one visit. It has its own note, photos, matches, at most one proposed action, and a status: to review, waiting on customer, in progress or resolved. |
| Proposed action | Record | A catalog action put forward for one or more issues. The office can't change it on the issue, except to fill in an estimate. To change it, they edit the catalog. |
| Outcome | Record | What came of one proposed action: approved or denied, by whom and when. Denied means the customer will handle it. |
| Action | Record | Work we have agreed to do. A proposed action becomes one when it is approved, and its lines no longer change. |
| Linked record | Record | The id of a record in another system, tied to an issue. Several issues can share one, such as when they are combined on one work order. Examples are a work order, a return visit or a payment. |
| Resolution | Record | How an issue ended. |
| History | Record | The domain events of one follow-up or one issue, in order, with who and when. The follow-up keeps what happened to the submission as a whole, and each issue keeps what happened to it. |

## Model

The code is `src/Domain`: `Catalogs`, `FollowUps`, `Events` and `ActionLookup`.

```mermaid
stateDiagram-v2
    [*] --> ToReview: submitted
    [*] --> Resolved: needs no action
    ToReview --> WaitingOnCustomer: sent
    ToReview --> InProgress: office approves a free action, or customer approves by phone
    ToReview --> Resolved: not an issue, or needs no action
    WaitingOnCustomer --> InProgress: ActionApproved
    WaitingOnCustomer --> Resolved: ActionDenied
    WaitingOnCustomer --> ToReview: action changed
    InProgress --> Resolved: ActionFinished
    InProgress --> ToReview: diagnosis done, or job cancelled
    Resolved --> ToReview: reopened
```

These are the stages of one issue. A follow-up is at the earliest stage any of its issues is at.

### Events

A workflow ends by raising an event, and never calls the next workflow itself. Events are saved with what they happened to,
in one transaction, and are its history.

| Event | Kept on | Raised by | What starts from it |
|---|---|---|---|
| FollowUpSubmitted | Follow-up | SubmitFollowUp | ProposeActions |
| FollowUpSplit | Follow-up, both of them | SplitFollowUp | Nothing |
| FollowUpSent | Follow-up | SendToCustomer | Nothing, the customer answers |
| FollowUpResolved | Follow-up | Whichever workflow resolves the last open issue | Nothing |
| ActionProposed | Issue | ProposeActions, RefreshProposedActions | Nothing, the office reviews |
| EstimateFilledIn | Issue | FillInEstimate | Nothing |
| ActionChanged | Issue | ChangeProposedAction | Nothing |
| IssueChanged | Issue | ReviewFollowUp | ProposeActions, for that issue |
| ActionApproved | Issue | RecordOutcome, or ReviewFollowUp for free actions | Its issues move to in progress, and CarryOutActions starts |
| ActionDenied | Issue | RecordOutcome | Its issues are resolved |
| RecordLinked | Issue | CarryOutActions, or RecordOutcome for a payment | Nothing, ION does the work |
| ActionFinished | Issue | FinishAction | Its issues are resolved, or go back to review |
| IssueResolved | Issue | Whichever workflow ends the issue | Nothing |
| IssueReopened | Issue | ReviewFollowUp | Nothing |
| CatalogChanged | Neither | EditCatalog | RefreshProposedActions |
| EstimateTemplateSaved | Neither | SaveEstimateTemplate | Nothing, existing estimates keep their lines |

## Workflows

Each workflow is one file in the application layer. All but EditCatalog and SaveEstimateTemplate are tracked on the follow-up: they move the status of its issues and raise events, which go in the history of the follow-up or the issue.

### SubmitFollowUp

Starts when a technician submits a visit's issues, or the office adds one. The form reads its choices (type, then subtype, then issue) straight from the issue catalog, leaves out retired rows, and submits catalog issue ids. It saves the follow-up and ends by raising FollowUpSubmitted.

### ProposeActions

Starts on FollowUpSubmitted, and on IssueChanged for the one issue that was corrected. The result is saved, so opening a follow-up never runs the lookup. If an issue has no match, the office adds one in the catalog, and it flows down to the issue.

### RefreshProposedActions

Starts on CatalogChanged, for every open follow-up that has not been sent. It replaces every proposed action that has no outcome yet. A filled-in estimate is kept if its issue still gets the same estimate action.

### ReviewFollowUp

Starts when the office opens a follow-up that is to review. It shows the proposed actions as saved, and the office can correct an issue (which gets it a new proposed action), mark it as not an issue, approve a free action or reopen a resolved issue. Marking it as not an issue drops its proposed action and resolves it. FillInEstimate and SplitFollowUp are part of this stage too, each as its own workflow.

### FillInEstimate

Starts when an issue in review has an estimate action. The office starts from a template or a blank estimate, then sets the part number and price for that customer, such as for a pump basket. This is the only thing the office can edit on a proposed action.

### ChangeProposedAction

Starts when a follow-up that was already sent needs a catalog change. The office edits the catalog first, and never picks an action on the issue itself. This then runs the lookup again for the sent issues, puts them back to review, and the follow-up is sent again. An action that already has an outcome can't be changed.

### SplitFollowUp

Starts when the office moves one or more issues into their own follow-up, to track them separately. Only issues still to review can move. They keep their notes, photos, proposed actions and history, so the lookup doesn't run again.

### SendToCustomer

Starts when the office presses Send. The whole follow-up goes out as one link, and from then on catalog changes no longer reach it.

### RecordOutcome

Starts when the customer submits the page, or staff record a phone answer. Each outcome raises one event, and the follow-up updates the issues that event covers. ActionApproved carries the new action and moves its issues to in progress. ActionDenied resolves its issues as customer handling. The follow-up is resolved once all its issues are, so here only when nothing was approved. One confirmation covers everything denied, and a payment is linked to each approved issue it covers.

### CarryOutActions

Starts on ActionApproved, once any payment is settled. ION does the work, and the record it creates is linked to each issue the action covers. Issues combined on one work order all keep the same id. How jobs are grouped into work orders is decided outside this model.

### FinishAction

Starts when a linked record is finished in its own system, such as a work order closed in ION. It applies to every issue linked to that record. The follow-up is resolved once every issue is. After a diagnosis, the issue goes back to review, and the office corrects it to what was found, which gets it a new proposed action. A cancelled job goes back to review with a fresh copy of its action. The old action stays in the issue's history.

### EditCatalog

Starts when the office adds, changes or retires a catalog row. This is the only way to change which action a catalog issue gets, or a set price, and it flows down to every open issue that has not been sent. Follow-ups already sent keep the actions and prices they had.

### SaveEstimateTemplate

Starts when the office creates, changes or retires a template, or saves an estimate it just filled in as a new one. Picking a template copies its lines, so later template changes don't touch existing estimates and don't start a refresh.
