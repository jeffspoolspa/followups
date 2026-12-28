# followups

- MODEL.md is the model. Change it first and have Carter review it, then change the code.
- ION is reached only through ionservice, and only `src/ion.ts` knows ION's ids.
- This app stays out of jpsinternal: not its code, not its database (Carter, 2026-12-22). The one exception is its billing
  API, for a customer's wallet: add, remove, default and autopay (Carter, 2026-12-28).
- Rules live in `src/offer.ts`, which touches nothing outside itself.
- No secrets and no customer names in the repo, commits or pull requests.
