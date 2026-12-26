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

Only enter this mode on an explicit implementation request, including "Implement it" when the target is clear. Use the latest plan and revisions in the conversation. If the ticket is ambiguous or a new chat lacks the reviewed plan, ask for the missing ID or plan. Never substitute the next backlog item.

Reread the chat plan including user edits, current ticket, dependencies and code. Honor the latest user decisions. Resolve material drift or blocking decisions with the user before affected work. Follow the branch workflow and applicable implementation skills. Follow the reviewed steps and explain meaningful choices and checkpoint results as you go. Report any necessary deviation and its reason. Keep sensitive actions and external writes separately authorized. Verify each criterion and report results, remaining manual checks and limitations. Respect the Definition of Done and approval rules for publishing changes.
