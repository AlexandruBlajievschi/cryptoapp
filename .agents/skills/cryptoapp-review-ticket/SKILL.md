---
name: cryptoapp-review-ticket
description: Review a CryptoApp backlog ticket against implementation and evidence, identify remaining work, and prepare concrete client-side acceptance tests. Use for readiness or completion review; do not assume permission to implement or publish fixes.
---

# Review a CryptoApp ticket

Read the requested ticket, Definition of Done and teaching agreement in
[the backlog](../../../docs/CryptoGuide_Product_Backlog.md). Inspect the relevant
implementation, tests, docs and Git diff. Use the user's latest accepted scope;
distinguish ticket requirements from optional improvements or later tickets.

## Assess evidence

Map every acceptance criterion to implementation and observable evidence. Identify
what is demonstrated, missing or uncertain. Existing ticket status alone is not
proof of completion. Passing tests do not establish that manual checks occurred.

For backend work, consider the request/response contract, validation, expected
failure responses and applicable authorization/ownership rules. Review persistence,
repeat seeding, provider failures or duplicate events only when the ticket uses them.
Avoid expanding an ordinary review into an unrelated architectural rewrite.

Run relevant checks when useful and authorized, using the existing test fixtures
and fake providers. Do not make billable calls, create live payments or publish
changes simply to obtain review evidence. Record failures and practical limitations.

## Provide usable manual tests

Give the developer a short setup step, then exact HTTP methods and endpoints.
Each POST/PUT/PATCH example needs a copyable JSON body and expected status/result;
state that GET requests have no body. Specify required login/cookies/antiforgery
setup for authenticated operations.

Use actual IDs supplied by the user or obtained from the relevant read endpoint.
Explain when example IDs must be replaced. Include normal, empty/not-found,
invalid and ownership cases as applicable. Distinguish an incorrect quiz answer
from an invalid submission, and JSON parsing errors from semantic validation.
Do not expose secrets in examples or label invalid JSON as valid JSON.

## Report and close

Lead with readiness and material findings. A compact acceptance/evidence table is
useful when several criteria exist. Explain blockers and the smallest next action.
Keep proposed improvements separate from requirements that actually block the ticket.

Update backlog evidence only when authorized by the task. Record dates and test
counts from current evidence. Keep Review while developer acceptance is pending;
mark Done only when the Definition of Done is satisfied and no required work remains.
Do not invent manual acceptance or claim to have explained something on the user's behalf.

Committing, pushing, merging and deleting branches require the scope/authorization
provided in the conversation. Follow [Conventional Commits](../../../docs/Conventional_Commits.md)
when a commit is requested. Preserve branches the user asks to keep.
