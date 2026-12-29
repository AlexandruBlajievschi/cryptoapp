---
name: readability-first
description: Guide readable, maintainable implementation and refactoring of application code. Use when implementing features, fixing bugs, simplifying existing code, or making decisions about state, abstractions and responsibility boundaries in React, TypeScript, C# and ASP.NET Core.
---

# Readability-First Engineering

Prefer boring, explicit and predictable code.

Minimize the mental effort required to understand, debug, modify and
verify an implementation.

Optimize for the developer who will read and maintain the code later.

## 1. Engineering Priorities

When engineering principles conflict, prioritize the following in order.

1. Correctness, security and required behavior.
2. Readability and maintainability.
3. Simplicity and clear responsibility boundaries.
4. Meaningful reuse and extensibility.
5. Brevity.

Additional lines are acceptable when they make behavior easier to
understand.

Follow established repository conventions unless there is a concrete
reason to deviate. Explain meaningful deviations.

## 2. Understand Before Changing

Before modifying existing code, establish the context.

- Identify the relevant responsibilities and data flow.
- Understand where state originates and who owns it.
- Inspect existing abstractions, conventions and relevant tests.
- Identify business rules, edge cases and protections that must remain.
- Understand why existing complexity exists before removing it.

Keep changes focused on the requested behavior.

Do not expand a feature or bug fix into an unrelated refactoring.

## 3. Separation of Concerns

Give each function, component, hook or module a clear responsibility.

Keep related logic close together. Separate concerns when doing so
makes their responsibilities and interactions easier to understand.

Extract logic when it serves one of these purposes.

- Encapsulates a meaningful business rule.
- Isolates a distinct responsibility.
- Removes duplication of the same knowledge.
- Makes complex behavior independently testable.
- Makes the calling code easier to understand.

Keep logic local when extraction would have these drawbacks.

- Introduce unnecessary indirection.
- Require passing most of the caller's state.
- Scatter a simple operation across multiple files.
- Create an abstraction with no meaningful responsibility.

A function can contain multiple steps when those steps serve one
coherent purpose.

Do not use file length, function length or line count alone as a
reason to extract code.

## 4. Make Business Logic Explicit

Make important decisions visible and easy to follow.

- Use descriptive names that communicate domain meaning.
- Prefer positive, clearly named conditions.
- Use guard clauses to reduce unnecessary nesting.
- Introduce intermediate variables when they clarify complex expressions.
- Keep important validation and business decisions easy to locate.
- Make side effects and state changes apparent.

Avoid clever expressions, hidden mutations and unnecessarily compact
control flow.

Use comments to explain non-obvious decisions, constraints and
invariants. Avoid comments that merely repeat the implementation.

## 5. State and Data Flow

Maintain a clear source of truth for each piece of information.

Before introducing additional state, determine whether the value can
be derived from existing data.

- Prefer derived values over synchronized copies.
- Keep state local when ownership is local.
- Make state transitions explicit.
- Clarify ownership of asynchronous operations.
- Prefer existing state management and caching mechanisms.

Avoid multiple independent state variables that can represent
contradictory or impossible combinations.

Use a more structured state representation when it makes valid
transitions clearer.

Do not introduce synchronization mechanisms without a concrete need.

## 6. React and TypeScript

- Keep rendering logic straightforward and predictable.
- Calculate derived values during rendering when practical.
- Handle user-initiated actions in event handlers.
- Use effects for synchronization with external systems.
- Avoid effects that merely synchronize derived state.
- Store identifiers when the corresponding object can be reliably
  derived from existing data.
- Keep custom hooks focused on meaningful behavior.
- Introduce context when shared ownership or access justifies it.
- Use memoization and refs for a concrete purpose.

Avoid unnecessary render-time state updates. Preserve intentional
state reconciliation when replacing it would change required behavior.

When using a server-state library, prefer its existing facilities for
fetching, caching, invalidation and request lifecycle management.

Avoid copying server data into local state unless the local state
represents an independent concern, such as an editable draft.

Use TypeScript types to express meaningful constraints and valid
states. Avoid unnecessary type assertions and overly generic types.

## 7. C# and ASP.NET Core

Follow the existing feature architecture.

- Keep HTTP-specific concerns close to endpoint handlers.
- Make business rules and ownership checks easy to identify.
- Keep persistence behavior and database access understandable.
- Use asynchronous operations consistently where appropriate.
- Preserve cancellation and transaction boundaries.
- Prefer straightforward LINQ queries and explicit projections.
- Make database round trips and materialization intentional.

Extract services when they own meaningful business behavior or
coordinate a distinct operation.

Avoid introducing interfaces, repositories, factories, handlers or
additional layers solely for architectural symmetry.

Do not hide important database behavior behind abstractions that
make performance or correctness harder to reason about.

## 8. Abstractions and Reuse

Introduce abstractions to solve demonstrated problems.

Before extracting shared code, determine whether the implementations
represent the same underlying responsibility or business rule.

Similar-looking code may represent independent concepts that evolve
separately.

Prefer a small amount of understandable duplication over an
abstraction that couples unrelated behavior.

Avoid these common sources of unnecessary complexity.

- Generic utilities designed around hypothetical requirements.
- Configurable abstractions with unnecessary options.
- Wrapper functions that add no meaningful behavior.
- Additional dependencies when existing tools are sufficient.
- Design patterns introduced without a concrete benefit.

Allow abstractions to emerge from actual requirements.

## 9. Preserve Correctness

Simplification must preserve required behavior and protections.

Check the areas affected by the change.

- Authentication and authorization.
- Account isolation and ownership.
- Entitlement enforcement.
- Validation and error handling.
- Race conditions and stale responses.
- Cache invalidation and data freshness.
- Loading, empty and error states.
- API contracts.
- Transactional consistency.
- Relevant edge cases.

For behavior-preserving refactoring, establish what must remain true
before changing the implementation.

When existing tests do not cover a sensitive behavior, add focused
regression coverage where appropriate.

Never remove a protection solely because its implementation appears
complicated.

## 10. Review the Result

Before completing an implementation, check the result.

- The main execution path is easy to follow.
- Business rules are visible and understandable.
- State ownership and data flow are clear.
- Each abstraction provides a concrete benefit.
- Related behavior remains easy to find.
- Existing protections and required behavior are preserved.
- Relevant tests and repository verification checks pass.

Remove unnecessary complexity introduced by the change.

Explain meaningful design choices and any complexity that remains
necessary.

Follow the repository's existing implementation, authorization and
verification instructions.
