# ADR 0001 — Record architecture decisions

- **Status:** Proposed (2026-12-07), for the human to accept with the PR for #1
- **Issue:** #1 · **Decisions doc:** `docs/design-decisions/1-foundation.md`
- **Rules this implements:** CLAUDE.md §8 (items 7 and 8c)

## Context

DiligenceScope is a public showcase: the code **and** the way it was decided are on display. Much of the code is
written by Claude, and the human makes the calls that matter (CLAUDE.md §8c). Six months from now, a reviewer, a
client or the human will ask "why is it like this?", and the answer has to be in the repo, not in a chat log.

Decisions come in three sizes, and each already has a place:

- **Human calls** (security, data model, packages, public surface, trade-offs, scope): decided by the human, recorded
  in the issue's design-decisions doc with the options and the human's words.
- **Notable decisions** Claude makes along the way (library or pattern choices, naming, test strategy): listed in the
  same doc for the human to review.
- **Architecture-level decisions**: choices that shape many future changes and would be expensive to reverse, such as
  how tenant isolation works. These need a record that outlives the issue that made them.

The first two are per issue and are found through the issue. The third needs a place you can find without knowing
which issue made the decision.

## Decision

Architecture-level decisions are recorded as **Architecture Decision Records** in `docs/decisions/`, in the style
described by Michael Nygard ("Documenting Architecture Decisions", 2011), adapted to this project.

- **File name:** `NNNN-short-title.md`, numbered in order and never reused (`0002-tenant-isolation.md`).
- **Header:** status, issue, the design-decisions doc and the CLAUDE.md rules the ADR implements.
- **Sections:** Context (the forces and constraints), Options considered, Decision, what it defends against or makes
  possible, Residual risks or limits, Consequences. Short sections are fine; empty ones are left out.
- **Status:**
  - *Proposed* when written;
  - *Accepted* when the human approves it, with the date and their words;
  - *Superseded by ADR NNNN*, or *Deprecated*, when it no longer applies.
- **Accepted ADRs aren't rewritten.** A later fact that doesn't change the decision is added as a dated note (as
  ADR 0002 does for H10 D). A changed decision gets a new ADR that supersedes the old one, and the old one says so.
- **Where they come from:** a human call or notable decision that turns out to be architecture-level is written up as
  an ADR and linked from the decisions doc's "Promoted to ADR" list (CLAUDE.md §8c item 7). The decisions doc keeps
  the discussion; the ADR keeps the result and its reasons.
- **Who decides:** the human, as for any human call. Claude drafts, marks it *Proposed*, and doesn't treat it as
  accepted until the human says so.

## Consequences

- One place to answer "why is the architecture like this?", readable without the chat history or the issue tracker.
- A little extra writing for the few decisions that need it; most decisions stay in the per-issue doc, so ADRs stay
  few and worth reading.
- Reversing an architecture decision is visible: it needs a new ADR, which in turn needs the human.
- The ADR list doubles as onboarding material for anyone joining later, human or AI.
