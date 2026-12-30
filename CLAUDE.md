# followups

- MODEL.md is the model. Change it first and have Carter review it, then change the code.
- This repo holds two apps until the switch: the new one in C# (`src/Domain`, `src/Application`, `src/Infrastructure`,
  `src/Presentation`, with its office pages in Next.js in `web`), and the live approval page in TypeScript (`src/*.ts`,
  described in OFFERS.md). Only the live one is deployed.
- Every reference points toward the domain, and `tests/Architecture.Tests` checks it. Rules live in `src/Domain`, which uses
  nothing outside itself. `web` only shows and sends: a rule never goes there. A workflow is
  one file in `src/Application`: it loads, calls the domain and saves.
- ION is reached only through ionservice, and email and texts only through commsservice. Only the ACL (`src/Acl`) knows their
  ids and words. In the live app that is `src/ion.ts` and `src/email.ts`.
- This app stays out of jpsinternal: not its code, not its database (Carter, 2026-12-22).
- No secrets and no customer names in the repo, commits or pull requests.
