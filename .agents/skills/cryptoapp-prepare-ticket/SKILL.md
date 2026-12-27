---
name: cryptoapp-prepare-ticket
description: Use for "Prepare the next ticket", or "Implement the prepared ticket" in CryptoApp. Present a Markdown plan in chat and follow it when the user explicitly says "Implement it" after ticket preparation. Use cryptoapp-review-ticket for completion assessment.
---

# Prepare or resume a CryptoApp ticket

Read applicable project instructions, the [backlog](../../../docs/CryptoGuide_Product_Backlog.md)
(sections 6–8 and relevant requirements), and [branch conventions](../../../docs/Conventional_Commits.md#branch-workflow).
Check the working tree and preserve user edits.

## Prepare

- Resolve an explicit ID exactly, including subtasks. For "next", respect one feature in progress and any current user assignment. Otherwise follow backlog order to the first unfinished, unblocked ticket with satisfied dependencies. Check status text, acceptance notes, code and history together. Older entries can lack status and assignment headings can be stale. Explain the selection. Ask if the target remains ambiguous or work in review conflicts with starting another ticket.
- Read the full ticket, dependencies, relevant code, tests, guides and applicable skill conventions. Distinguish existing behavior, explicit requirements and inferred prerequisites. Flag gaps or conflicts instead of inventing criteria.
- Present the complete plan as Markdown directly in chat. Revise it here, preserving user decisions. Preparation and revisions are read-only. Do not create plan files, edit the repository, change ticket status or switch branches.

## Choose how to prepare

After inspecting the ticket and repository, go straight to the plan when the approach is clear. Use staged preparation automatically when any of these findings could materially change the design, scope or verification strategy.

- Existing code or tests overlap the ticket, but it is unclear which requirements remain unmet.
- Interacting rules make the expected result depend on timing, event order or failure recovery, such as a retry during a provider cooldown.
- Plausible approaches have different consequences for users, stored data or access, and the requirements leave the choice open.

Ticket size alone is insufficient. Honor an explicit request for direct or staged preparation.

### Staged preparation and prompt chaining

Briefly name the specific uncertainty and why it matters. Use these questions in order, carrying each answer into the next. Keep the findings in chat and skip questions already answered by the evidence.

1. What works today? Cite the relevant code and tests and identify the remaining gaps.
2. Which scenarios expose those gaps? Pair each decisive scenario with its expected outcome. Flag assumptions that need confirmation.
3. Which approach satisfies those outcomes? Compare alternatives only where the choice matters. Recommend the smallest suitable change.
4. Build the standard plan below. Check it against the original criteria and carry the scenarios into the verification steps.

### Evaluation gates

Check each staged result before using it. Apply the final plan check to both direct and staged preparation.

1. **Analysis** — Does repository evidence support each material conclusion? Distinguish assumptions and gaps in test coverage from missing functionality.
2. **Scenarios** — Do relevant success, failure and boundary cases have observable expected outcomes?
3. **Design** — Does the proposed approach satisfy the requirements and scenarios, fit the existing architecture and avoid unnecessary complexity?
4. **Plan** — Can you trace every original acceptance criterion to an actionable step and an observable check, including the scenarios identified during preparation?

- **Pass** — Continue in the same response without routine gate reports or approval requests. Pause between stages if the developer requested separate prompts. Always stop for review after presenting the plan.
- **Revise** — Use available evidence to correct the affected stage and recheck it. Revisit only conclusions that depend on the correction.
- **Blocked** — If further investigation yields no new evidence and a material decision still blocks progress, summarize the uncertainty and its impact. Ask one focused question and use the answer to resume the affected stage. Record nonblocking uncertainties in the plan and continue.

## Plan contents

Use short sections and concrete constraints. A small ticket may need just a few bullets. Expand sequencing, failure cases and verification where complexity warrants.

1. State the ID, backlog link, scope, dependencies and what already works.
2. Map each criterion in ticket order to a proposed change with file or symbol references and an observable check. Include relevant automated checks and manual acceptance. Label planned checks clearly.
3. Include a numbered **Step-by-step implementation** section in every plan. Order actions by dependency. For each step, name the affected file or symbol, explain what to change and why, identify the criterion it serves and give an observable checkpoint. Show where a decision affects the sequence. For small tickets, the numbered steps can double as the criterion mapping. Add detail only where it helps the developer follow the work.
4. Record open decisions, distinguishing blockers from suggestions. Flag live trades, real credentials and external writes explicitly, including sandbox mutations. Identify local substitutes. Never perform those actions during preparation or include secret values. CryptoGuide trades are simulated and billing is sandbox only.
5. End with a short, copyable new-chat prompt naming the ticket ID and backlog path. Refer to the reviewed plan pasted alongside the prompt. Request verification and reporting within the agreed action boundaries. Avoid repeating the ticket or plan.

Use no example when clear, one relevant repository example to show a pattern, or a few distinct input → expected outcome cases to clarify behavior. Choose by need, independent of effort estimate. Avoid generic personas, emotional appeals and requests for private reasoning.

Highlight unresolved decisions and stop for review. In this chat, the user can simply say "Implement it". Feedback or plan edits alone never authorize implementation.

## Implement the prepared ticket

Use [local verification](../../../README.md#local-verification) for focused checks
and run `make verify` before final review. Keep manual acceptance separate.

Only enter this mode on an explicit implementation request, including "Implement it" when the target is clear. Use the latest plan and revisions in the conversation. If the ticket is ambiguous or a new chat lacks the reviewed plan, ask for the missing ID or plan. Never substitute the next backlog item.

Reread the chat plan including user edits, current ticket, dependencies and code. Honor the latest user decisions. Resolve material drift or blocking decisions with the user before affected work. Follow the branch workflow and applicable implementation skills. Follow the reviewed steps and explain meaningful choices and checkpoint results as you go. Report any necessary deviation and its reason. Keep sensitive actions and external writes separately authorized. Verify each criterion and report results, remaining manual checks and limitations. Respect the Definition of Done and approval rules for publishing changes.
