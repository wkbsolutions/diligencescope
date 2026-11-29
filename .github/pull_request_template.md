Closes #

## What and why

<!-- One concern per PR. Put the issue number after "Closes #" above so merging closes it. -->

Plan:

## Risk tier

- [ ] **Line-by-line** — auth, authorization, tenant isolation, uploads/downloads, raw SQL, secrets, AI prompt handling
- [ ] **Behavior** — business logic, background jobs, data model
- [ ] **Skim** — UI, markup, boilerplate, docs

## How it was built

- [ ] Plan reviewed and approved before code was written
- [ ] AI-assisted (Claude Code); human reviewed per risk tier above
- [ ] Independent review pass (fresh AI session and/or human) against the plan and CLAUDE.md

## Security checklist (required for line-by-line tier)

- [ ] `OrgId` comes only from `ITenantContext`; no `IgnoreQueryFilters()`
- [ ] Server-side authorization on every new page/handler (not just hidden UI)
- [ ] Cross-tenant tests added: Org B cannot list/read/edit/download/delete Org A data
- [ ] Inputs validated; no `Html.Raw` of user or AI content; anti-forgery intact
- [ ] Audit events written for sensitive actions
- [ ] No secrets, document content or AI prompts in code, config or logs
- [ ] Any `// REVIEWED:` red-flag markers are listed and justified below

Red-flag justifications:

## Tests

- [ ] Unit tests
- [ ] Integration tests (real Postgres via Testcontainers)
- [ ] Tests describe behavior, not implementation; no tests skipped or weakened
- [ ] Mutation score meets threshold for affected areas (security ≥ 75%, core ≥ 60%); surviving mutants addressed
- [ ] Any `Stryker disable` comments are listed and justified above

- [ ] E2E (Playwright) tests added or updated for browser-only behavior
- [ ] Data access sized for the largest tenant (expected rows and queries per request stated in the plan)

Mutation score (from CI / local run):

### Coverage statement

- **Covered by automated tests:**
- **Not covered, and the technical reason:**
- **Options to close the gap (cost / payoff):**

## Manual verification

<!-- What you clicked through, which roles you used, what you tried to break. -->

## Migrations / config changes

<!-- New migrations, settings, secrets or infrastructure needed. -->
