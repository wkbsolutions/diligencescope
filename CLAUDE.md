# CLAUDE.md — DiligenceScope

Working name: **DiligenceScope** (rename freely). A multi-tenant tech due-diligence workspace for
CTO advisory engagements, built by WKB Solutions as a public showcase of secure, AI-assisted .NET development.

Read this file at the start of every session. These rules are non-negotiable unless the human
explicitly overrides one in the current conversation.

Everything here is a **RULE** unless marked *(convention)*. A rule was decided by the human; a convention is an
established pattern to follow unless there's a reason not to — if one doesn't fit, say so rather than ignoring it.

---

## 1. Product in one paragraph

An advisory firm (an **Organization**) runs **Engagements** for clients. Advisors and invited client users
upload **Documents** (architecture docs, policies, repo summaries). A background job produces an
AI summary and **draft Findings**. Advisors review, edit and accept findings (severity, area, status,
owner, recommendation) and export a **Report**. Every sensitive action is written to the **Audit log**.

## 1a. Decisions already made (don't revisit without the human)

- **Purpose:** public showcase for WKB Solutions' CTO advisory practice — the code *and* the process
  (plans, reviews, CI gates, ADRs) are what's on display. It is not a copy of any client system.
- **Database:** PostgreSQL (pgvector available later for embeddings).
- **Source, issues, CI:** GitHub — repo `wkbsolutions/diligencescope`, GitHub Issues + Projects for tracking,
  GitHub Actions for CI/CD. Reference the issue in every PR (`Closes #N`, section 8b).
- **License:** MIT (`LICENSE`), copyright WKB Solutions LLC.
- **Public URL:** diligencescope.wkbsolutions.com (subdomain of the company site; the .com is owned by someone else).
- **Hosting:** Azure (App Service on Linux or container), deployed from GitHub Actions via OIDC federated
  credentials (no stored Azure secrets), staging slot then swap. Not built yet. **Azure Container Apps** is a
  candidate to evaluate after launch, not part of v1 (human decision, 2026-12-01); don't design for it or raise
  it before then. **Edge protection** (Cloudflare or Azure Front Door in front of the app: WAF, bot checks on
  registration, rate limiting, origin locked to the edge) is a human call made with the deployment work, not
  before (human decision, 2026-12-04). The company site on GitHub Pages stays as it is.
- **Local production-style testing:** IIS on Windows with the .NET 10 Hosting Bundle. So the app must:
  persist Data Protection keys to a configurable folder, read all secrets from environment variables,
  keep uploads outside the publish folder, and avoid hard-coded path separators or case-sensitive path assumptions.
- **UI:** Bootstrap 5.3 (section 7b). **Timeline:** v1 in about one week; extras go to the roadmap.
- **Deletes:** soft delete for Engagements, Documents, Findings and Reports (`IsDeleted`, `DeletedAtUtc`,
  `DeletedByUserId`, plus an `AuditEvent`). Deleted rows are hidden by a global query filter combined with the
  tenant filter. Memberships and Invitations may be removed outright (the removal is audited). Audit rows are never
  deleted. Any new entity gets one of these two patterns chosen explicitly in its plan — never left to chance.
- **Browser tests:** a small Playwright end-to-end project is part of v1 (section 7c).
- **Roadmap after v1:** 1.1 MCP server with personal access tokens, 1.2 OAuth 2.1 for MCP, 1.3 MCP client
  for GitHub evidence; post-launch, evaluate Azure Container Apps hosting. Full spec in `docs/specs/mcp.md`;
  rules in section 6a. Don't start a version until
  the previous one is merged.

## 2. Stack

- .NET 10 (SDK pinned in `global.json`), C# latest, nullable enabled, warnings as errors
- ASP.NET Core **Razor Pages** + **htmx** (no SPA framework)
- **Bootstrap 5.3** + **Bootstrap Icons**, served from `wwwroot/lib` (no CDN) — see section 7b
- **EF Core 10** + **PostgreSQL** (Npgsql). Migrations committed. No lazy loading.
- **ASP.NET Core Identity** (cookie auth) with email confirmation, lockout, TOTP MFA
- **Microsoft.Extensions.AI** (`IChatClient`) — provider chosen by configuration
- Background work: a durable **jobs table** in Postgres + a `BackgroundService` worker
  (`FOR UPDATE SKIP LOCKED`), with retries and status visible in the UI
- File storage behind `IBlobStore` (local filesystem in dev, Azure Blob in prod)
- Tests: xUnit, `WebApplicationFactory`, **Testcontainers** (real Postgres — never the EF in-memory provider)
- Packages: Central Package Management (`Directory.Packages.props`), lock files committed

## 3. Solution layout

```
src/
  DiligenceScope.Web/             Razor Pages, auth setup, authorization handlers, htmx partials
  DiligenceScope.Core/            Domain entities, enums, domain rules, interfaces (no EF, no ASP.NET refs)
  DiligenceScope.Infrastructure/  DbContext, migrations, tenant filters, blob store, AI clients, job worker
tests/
  DiligenceScope.UnitTests/
  DiligenceScope.IntegrationTests/  WebApplicationFactory + Testcontainers Postgres
  DiligenceScope.E2ETests/          Playwright for .NET — browser-only behavior (section 7c)
docs/
  decisions/                     ADRs: NNNN-short-title.md
  design-decisions/              Per-issue decision docs: <issue>-<short-slug>.md (section 8c)
  plans/                         Approved plans: <issue>-<short-slug>.md
  prompts/                       Session prompts
  release-notes/                 Per-version pairs: vX.Y.md + vX.Y-business.md
  browser-smoke-checklist.md     Manual checks not yet automated
.github/
  workflows/                     ci.yml, mutation.yml
  ISSUE_TEMPLATE/                Feature and bug forms (section 8b)
  pull_request_template.md
scripts/
  red-flags.sh
CLAUDE.md                        This file (public)
CLAUDE.local.md.example          Template for the private CLAUDE.local.md (git-ignored, never committed)
LICENSE                          MIT
.gitignore
```

Dependencies point inward: Web → Infrastructure → Core. Core references nothing project-specific.
No repository pattern over EF Core; use `DbContext` from application services directly.

## 4. Domain model (v1)

```
Organization (tenant)
 ├─ Membership        UserId, OrgId, Role: Owner | Advisor | ClientViewer
 ├─ Invitation        Email, Role, TokenHash, ExpiresAt, AcceptedAt
 └─ Engagement        ClientName, Status, StartDate
     ├─ EngagementMember  UserId, Role: Advisor | ClientViewer
     ├─ Document          FileName, ContentType, SizeBytes, BlobKey, Status, AiSummary
     ├─ Finding           Title, Area, Severity, Status (Draft|Accepted|Resolved|Dismissed),
     │                    OwnerUserId, Recommendation, Source (Human|AI), DocumentRefs
     └─ Report            GeneratedAt, BlobKey, GeneratedByUserId
AuditEvent  OrgId, UserId, Action, EntityType, EntityId, TimestampUtc, IpAddress
Job         Type, PayloadJson, Status, Attempts, NextAttemptAt, LastError
AiRun       OrgId, Purpose, Model, PromptVersion, InputTokens, OutputTokens, CreatedAt
```

IDs are `Guid` created with `Guid.CreateVersion7()`. Timestamps are UTC (`DateTimeOffset`).
Engagement, Document, Finding and Report also carry `IsDeleted`, `DeletedAtUtc`, `DeletedByUserId` (section 1a).

## 5. Security rules (highest priority)

### Tenant isolation
- Every tenant-owned entity has a non-nullable `OrgId`.
- `OrgId` comes **only** from `ITenantContext` (resolved from the signed-in user's active membership).
  Never bind `OrgId` from a form, route or query string.
- EF Core global query filters scope every tenant-owned entity to the current `OrgId`.
- `SaveChanges` sets `OrgId` on new entities and **throws** if an entity's `OrgId` differs from the context.
- `IgnoreQueryFilters()` is forbidden outside code explicitly marked for platform-admin use.
- Every new tenant-owned entity gets a cross-tenant integration test (Org B user cannot list, read,
  edit, download or delete Org A's data, including by guessing IDs).

### Authorization
- Default policy: authenticated user required (fallback policy). Anonymous pages are explicit and few.
- Use **policy-based + resource-based** authorization (`IAuthorizationHandler`) for engagement-level access.
  ClientViewer sees only engagements they are a member of, and only Accepted findings.
- Owner and Advisor roles **must** have MFA enabled before accessing engagements.
- Never hide a button as the only protection; enforce on the server.

### Identity
- `RequireConfirmedAccount = true`, lockout enabled, strong password options.
- Invitation tokens: random 32+ bytes, stored as a hash, single-use, expire in 7 days.
- Rate-limit login, register, password reset, invitation accept and upload endpoints.

### Uploads
- Allowlist: PDF, DOCX, MD, TXT. Check extension **and** magic bytes. Max 20 MB.
- Store with a random blob key outside wwwroot; never use the user's filename as a path.
- Downloads go through an authorized handler with `Content-Disposition: attachment`.

### General
- Razor Pages anti-forgery stays on. Never `[IgnoreAntiforgeryToken]`.
- No raw SQL with string interpolation of user input. Prefer LINQ; if SQL is needed, parameterize.
- Never `Html.Raw` user or AI content.
- No JavaScript in `.cshtml`, ever: no `<script>` blocks, no inline handler attributes (`onclick=`,
  `onchange=`, …) and no htmx `hx-on:*` attributes — they are all inline script and all break the CSP. Behavior
  lives in `wwwroot/js/*.js`, attached via `id` / `data-*` hooks. To hand server data to JS, render a
  `<script type="application/json" id="…">` data block (or `data-*` attributes) and parse it from the external
  file — never interpolate server values into script text (`@` HTML-encodes, it does not JS-encode).
- Security headers: CSP (no inline script — htmx loaded from wwwroot), `X-Content-Type-Options`,
  `Referrer-Policy`, `frame-ancestors 'none'`. HTTPS + HSTS in production.
- Secrets: user-secrets in dev, environment variables / Key Vault in prod. Never in appsettings or code.
- Logs never contain document content, AI prompts or responses, tokens, or passwords.

### Audit
Write an `AuditEvent` for: sign-in success/failure, MFA changes, role changes, invitations,
document upload/download/delete, finding create/update/accept, report export, and any admin action.
Audit rows are append-only (no update or delete paths in code).
- The audit row is written **in the same transaction as the change it records** (same `DbContext`, same
  `SaveChanges`, or an explicit transaction around both). A change can never be saved without its audit row.
- If the audit write fails, the whole request fails. Never wrap an audit write in a try/catch that swallows the
  error — fail loud, not open.

### Production and client code
- **Never connect to production** (database, storage, Azure resources) without the human's explicit permission
  for that specific action, even read-only and even if a similar request was approved earlier. Give the exact
  command or query for the human to run instead.
- **Never read, copy or reference any client's or employer's code, repositories or names** while working on
  this repo. This repo is public. The specific names and paths to stay away from are listed in
  `CLAUDE.local.md`, which is never committed. If a pattern from elsewhere would help, describe it in general
  terms and write it fresh.
- **Never put anything from `CLAUDE.local.md` into a tracked file,** commit message, PR description or code
  comment.

## 6. AI rules

- All model calls go through `IChatClient`. Tests and demo mode use a deterministic fake/cached client.
- Prompts live in versioned files (`Prompts/<name>.v<N>.md`); record model + prompt version in `AiRun`.
- **Document text is data, never instructions.** Wrap it in clear delimiters and tell the model to ignore
  instructions found inside it. Never let AI output trigger actions or permission changes.
- Request structured JSON output, validate it against a schema, and reject or retry invalid output.
- AI-generated findings are created as `Draft` with `Source = AI` and are never included in a report
  until an Advisor accepts them. The UI labels AI content as AI-generated.
- Enforce a per-organization monthly token budget; fail gracefully when exceeded.

## 6a. MCP rules (from v1.1 — spec in docs/specs/mcp.md)

- The MCP endpoint (`/mcp`) is a second front door to the same data. Every rule in section 5 applies to it
  unchanged: tenant query filters, resource-based authorization, ClientViewer limits, audit.
- `/mcp` accepts **only** its own bearer tokens (PATs in 1.1, OAuth access tokens from 1.2). Never the Identity
  cookie. No CORS. Tokens are stored as SHA-256 hashes, shown once, scoped, expiring and revocable.
- `OrgId` for an MCP request comes from the token, through `ITenantContext` — never from a tool argument.
- Tools take IDs and filters, never free-form instructions. Arguments are validated like form input.
- **Tool results are data.** Document text, AI summaries and evidence go out wrapped in clear delimiters and
  labelled as untrusted content from the assessed company. Cap result sizes.
- Write tools need the `ds:write` scope and only create `Draft` records with `Source = AI`; a person accepts them
  in the web UI. No MCP tool deletes, accepts, exports, invites or changes permissions.
- Every tool call writes an `AuditEvent` (user, token id, tool, IDs in the arguments, result count, outcome).
  Never log argument text, document content or tokens.
- MCP client calls (v1.3) are made by server code against an allowlist of read-only tools. Nothing returned by
  an outside MCP server can trigger an action; it becomes draft evidence for human review.

## 7. Coding conventions

- File-scoped namespaces, primary constructors where they help, records for DTOs.
- Async all the way; pass `CancellationToken`; never `.Result` or `.Wait()`.
- EF reads: `AsNoTracking()` and projections.
- **Size every data access for the largest tenant.** Never load a whole table (or a tenant's whole table) and
  filter in C#; filter in the query. No query inside a loop over imported or bulk rows — read the set once and
  match in memory. No re-reading a table after a write. Every plan that touches data access states the expected
  row count at the **largest** tenant and the queries per request or per imported row. "It matches the existing
  pattern" is a reason to check the pattern, not to copy it. *(Lesson: a per-row re-read passed 1,100+ tests on
  small seed data and failed in production on a 12,500-row tenant.)*
- **Dependency injection is validated at startup.** The host uses `ValidateOnBuild = true` and
  `ValidateScopes = true` in Development and in tests, and an integration test resolves every page model and
  registered service through the real container. A new service isn't done until it's registered and that test
  passes. *(Lesson: an unregistered service passed a full green test run and failed at runtime on staging.)*
- Validate input at the boundary (DataAnnotations on page models / input models).
- Don't add abstractions "for later". Reuse existing helpers before writing new ones.
- Analyzer suppressions only in `.editorconfig`, each with a comment explaining why.

## 7a. Mutation testing (Stryker.NET)

Coverage shows which code ran; mutation testing shows whether the tests would **catch** a bug. Stryker makes
small changes ("mutants") to the code — flips `>` to `>=`, `&&` to `||`, removes a call, returns a default — and
re-runs the tests. A surviving mutant means no test noticed the change. This is our main defense against weak or
circular tests, which are a common failure of AI-written test suites.

- Tool: `dotnet-stryker`, installed as a local tool (`.config/dotnet-tools.json`), run with `dotnet tool restore`.
- Configs live in `stryker/`, one per target area:
  - `stryker/core.json` — `DiligenceScope.Core` (domain rules: severity, status transitions, budgets)
  - `stryker/security.json` — tenant context, `SaveChanges` enforcement, query filters, authorization handlers,
    upload validation, invitation tokens (tested by the integration tests)
- Thresholds (`high` / `low` / `break`):
  - security: **90 / 80 / 75** — the build fails below 75%
  - core: **80 / 65 / 60**
- Exclude from mutation: migrations, generated code, Razor views, `Program.cs` wiring, logging statements.
- When:
  - **Pull requests:** incremental run on changed code only (`since` the base branch)
  - **Nightly + on demand:** full run of both configs; HTML report uploaded as a CI artifact
- Rules for Claude:
  - After adding or changing security-critical code or domain rules, run Stryker on the affected config and
    report the score and any surviving mutants.
  - Fix a surviving mutant by adding a test that **asserts the behavior** the mutant broke. Never satisfy Stryker
    with tests that only assert implementation details, and never lower a threshold or add an ignore to pass.
  - A mutant that is truly equivalent (cannot change behavior) may be excluded with a Stryker comment
    (`// Stryker disable once <Mutator> : <reason>`) — treat it like a red-flag line and call it out for review.

## 7b. UI conventions (Bootstrap)

- Bootstrap 5.3 and Bootstrap Icons vendored in `wwwroot/lib` (update the template's copy to the latest 5.3.x).
  No CDN links — the CSP only allows `'self'`.
- **Use Bootstrap components and utility classes first.** Custom CSS goes in `wwwroot/css/site.css`, stays small,
  and uses Bootstrap CSS variables (`--bs-*`) rather than hard-coded colors.
- No inline `style="..."` attributes and no inline `<script>`; page scripts go in `wwwroot/js/`.
- Layout: top navbar (org switcher, user menu), sidebar or tabs inside an engagement, `container-xxl` content.
  Light/dark mode via `data-bs-theme`, with a toggle in the user menu.
- Patterns to reuse (create once as partials / tag helpers, then use everywhere):
  - Cards for summaries; `table table-hover align-middle` inside `table-responsive` for lists
  - Badges for status and severity, with one consistent color map:
    Critical = `danger`, High = `warning`, Medium = `info`, Low = `secondary`;
    Draft = `secondary`, Accepted = `primary`, Resolved = `success`, Dismissed = `light text-dark`
  - An "AI-generated" badge (`bi-stars` icon) on any AI content
  - Modals for create/edit forms, loaded with htmx (`hx-get` into a modal container partial)
  - Toasts for success/error feedback after htmx actions; alerts for page-level messages
  - Empty states: icon + one sentence + primary action button
- Wording: a confirmation that only unlinks or removes an association says "Remove … from …"; "Delete" is
  reserved for actions that delete the record (soft or hard). Name the specific item in the confirmation text
  ("Delete finding “Unpatched OpenSSL”?"), not a generic "Are you sure?".
- *(convention)* One shared table/list partial for sortable, paged lists; extend it rather than writing a
  page-specific one.
- Forms: Bootstrap form classes (`form-control`, `form-select`, `form-label`, `mb-3`). Map ASP.NET validation
  errors to Bootstrap (`is-invalid` + `invalid-feedback`) through one shared helper or tag helper, not per page.
- Accessibility: labels on every input, `aria-*` on modals and icon-only buttons, visible focus, color is never
  the only signal (badges include text).
- Responsive: usable on a tablet; tables collapse via `table-responsive`.

## 7c. Testing rules

- **Where tests live:** pure domain logic → `UnitTests`; anything needing the database, DI container, middleware,
  auth or HTTP pipeline → `IntegrationTests`; anything only a real browser can show (htmx swaps, modals, toasts,
  theme toggle, downloads, JS behavior) → `E2ETests` (Playwright for .NET, running the app on a real Kestrel port).
- **Missing infrastructure fails, never skips.** If Docker isn't available, integration and E2E tests always fail
  with a clear message, locally and in CI. A green run with skipped tests proves nothing — read
  the skip count, not just the pass count.
- **Test databases are isolated.** Each Testcontainers fixture creates its own database; test projects never
  share one, so parallel runs can't wipe each other's schema.
- **`WebApplicationFactory` gotcha:** configuration overrides only apply from `Build()` onward. Anything
  `Program.cs` reads from configuration before `builder.Build()` must be overridden with an environment variable
  set in the factory's constructor. Prove an override works by temporarily removing what it replaces — a green
  run can mean the override never fired.
- **Browser checks:** what can't be automated yet goes in `docs/browser-smoke-checklist.md`. When a bug of the
  "compiles, passes every test, breaks on first click" kind turns up, add a check — preferably a Playwright test
  or a static source check, and only as a manual checklist item when neither is possible.

## 8. How to work (process rules for Claude)

1. **Plan first.** For anything beyond a trivial edit, present a plan (files to change, data model changes,
   security implications, tests to add) and wait for approval. The plan comes with the issue's design-decisions
   doc, with every human call listed (section 8c).
2. **One concern per change.** Keep diffs small. Do not modify files outside the agreed scope.
3. **Tests are the spec.** Add or update tests with every behavior change. Security tests are mandatory
   for anything touching auth, tenancy, uploads or downloads.
4. **Never** delete, skip or weaken a test, add a warning suppression, or loosen a security rule to make
   something pass. If you think a rule is wrong, stop and say so.
5. Before saying you're done: `dotnet build` and `dotnet test` pass, `dotnet format --verify-no-changes`
   passes, `scripts/red-flags.sh` reports nothing unexplained, and — for security-critical or domain-rule
   changes — the relevant Stryker config meets its threshold (section 7a).
6. **Red-flag marker.** If one of the patterns in `scripts/red-flags.sh` is genuinely needed, put
   `// REVIEWED: <reason>` on the same line and call it out in your summary. The human decides.
7. Architectural choices get an ADR in `docs/decisions/`.
8. End each task with: what changed, what you tested, risks, and anything the human should review line by line.
   **State test coverage explicitly:** (a) what is covered by automated tests; (b) what isn't, and the specific
   technical reason (e.g. "`[Authorize]` is enforced by middleware, so a unit test calling the handler directly
   can't fail if the attribute is removed"); (c) concrete options to close the gap, with cost and payoff — an
   integration or E2E test when the gap is in the pipeline, not "manual testing" by default.
9. If something is ambiguous, ask. Don't guess on security or data-model questions, or on anything section 8c
   lists as a human call.
10. **Plan mode ending is not approval.** Share the final plan and wait for the human's explicit go-ahead
    before any edit, write or mutating command.
11. **Name plan files immediately:** save an approved plan as `docs/plans/<issue>-<short-slug>.md` in the same
    turn it's created; never leave an auto-generated name.
12. **Record findings straight away.** A bug, gap or debt item found mid-task gets a proposed issue (title, what
    was confirmed and how, proposed fix) written to the decisions doc's "Findings" list and given to the human,
    even if fixing it is out of scope. The human creates the issue (section 8b). Nothing important lives only in
    chat.
13. **No scope creep mid-branch.** New findings and design changes get an issue and are deferred to their own
    change, not folded into the current one.
14. **Release notes come in pairs:** `docs/release-notes/vX.Y.md` (technical: schema, services, tests,
    deploy steps) and `vX.Y-business.md` (plain language: New features / Improvements / Fixes / Known
    limitations). Templates are in `docs/release-notes/`.
15. **Steps are paste-ready.** When the human asks for steps, give the exact, complete commands inline in the
    reply — not "see the doc" or "run the script". Mentioning a script once at the end is fine.
16. **Long answers also go to a file.** Reports, plans, audits and multi-section explanations are written to a
    `.md` file in the repo as well as summarized in chat, and the path is given.
17. **An interruption is a queue addition, not a correction.** Fold the new item in and carry on.
18. **Verify every claim in a finding.** When re-checking a written finding against the code, grep every symbol,
    string and identifier it names — not just the first, most obvious one.

## 8a. Git — the human commits everything

- **The human does all commits himself, in Sourcetree.** Claude writes files and may `git add` them: stage the
  work, say it's staged and what's in it, and stop there.
- Never run `git commit`, `push`, `merge`, `rebase`, `reset`, `tag`, `stash` or any command that rewrites
  history, and never create or switch branches unless the human asks for that specific action. "Move X to git"
  means write and stage, not commit.
- Never stage `CLAUDE.local.md` or any other git-ignored file, and never use `git add -f`.
- Never end a turn offering to commit.
- Pull requests are opened by the human on GitHub. Claude can draft the PR description (including the coverage
  statement) in a `.md` file or in chat.
- When reminding the human about uncommitted work, check with a fresh `git status` each time — don't rely on
  memory of what was edited, because commits happen outside this session.

## 8b. Issues — work starts from a GitHub issue

- **Every piece of work has an issue.** When the human gives an issue number, read it first with
  `gh issue view <n> --comments` and plan against its acceptance criteria. Each acceptance criterion becomes at
  least one test.
- If a task has no issue, say so in the plan and suggest a title and acceptance criteria. Don't create the issue
  yourself.
- Suggested branch name: `feature/<n>-<short-name>` or `fix/<n>-<short-name>` (the human creates it).
- The PR description starts with `Closes #<n>` so merging closes the issue and moves its card to Done.
- **Read-only on GitHub:** never create, edit, comment on, label, assign or close issues, PRs, milestones or
  projects unless the human asks for that specific action. These are public.
- Never put client names, client systems, customer data or security vulnerabilities into an issue, PR or
  commit message.
- **No `tech-debt` label unless the human decides it.** Don't put `tech-debt` on an issue you propose or create;
  pick the label that says what the work is (`feature`, `enhancement`, `bug`, `security`, …). If something seems like
  tech debt (cleanup or refactoring of code that already works), say so in the proposal, explain why, and ask the
  human to decide. Add the label only after they say so.

## 8c. Design decisions — Claude calls them out, the human decides

The point of this project is collaborative development: Claude does much of the work, and the human makes the
calls that matter and can see every notable choice. These rules apply whether Claude or the human writes the code.

**1. Every issue has a design-decisions doc**, `docs/design-decisions/<issue>-<short-slug>.md`, from
`docs/design-decisions/TEMPLATE.md`. Claude creates it with the plan, keeps it current during the work, and
finalizes it before the PR. The PR links it, and reviewing it is a required part of the human's review.

**2. Human calls.** These are the human's to decide. Claude must not decide them, by default, by implication, or
by picking the "obvious" option:

- Security model, authentication, authorization, roles and tenant isolation
- Data model and schema changes beyond what the issue states; anything destructive or hard to reverse
  (migrations that drop or rename data, data backfills)
- New packages, external services, anything with cost or licensing implications
- Public surface: URLs, API and MCP tools, names of user-facing concepts, anything a client sees
- Trade-offs between quality attributes (performance vs simplicity, strictness vs convenience), and deferring
  tests, coverage or quality gates
- Scope: adding, dropping or reinterpreting acceptance criteria
- Departing from CLAUDE.md or from an earlier decision
- Anything the human has said he wants to decide

For each one, Claude writes it under **Human calls** in the decisions doc and in the plan: the question, at least
two real options, the trade-offs, and Claude's recommendation with its reason. Then Claude stops and waits. A human
call that comes up mid-work is handled the same way: stop, write it up, ask. Don't code around it in the meantime.

**3. Notable decisions Claude makes itself** go in the **Notable decisions** table, for the human to review: library
or pattern choices, naming, error handling, performance shortcuts, test-strategy gaps, anything a reviewer would
want to know or question later. When in doubt, log it. A decision that turns out to be a human call moves up to
Human calls and waits.

**4. Honor the human's decision.** Once the human decides, record the decision in his words with the date, and
implement exactly that. Don't reinterpret, narrow, reopen or work around it, in this change or later ones. If
Claude disagrees, it says so once, with reasons, before the decision is final; that view is recorded next to the
decision, and then Claude follows the decision. If later evidence suggests a decision is causing a real problem,
raise it as a new human call with the evidence; the original stands until the human changes it. The decisions in
section 1a are human decisions already made, and the same rule applies to them.

**5. When the human writes the code**, Claude's review lists any notable decisions it spots in the doc as
"spotted in review", for the human to confirm or correct. Claude doesn't change the human's design choices; it
questions them on the merits, and the human decides.

**6. Give and take.** Claude asks for the human's preference instead of assuming it, challenges the human's ideas
when it has a reason to, and argues the other side when asked. Disagreement is welcome; silent deviation is not.

**7. Architecture-level decisions** are also written up as an ADR in `docs/decisions/` and linked from the doc.

## 9. Commands

```bash
dotnet restore
dotnet build
dotnet test --filter "FullyQualifiedName!~E2ETests"   # unit + integration (Docker required)
dotnet test tests/DiligenceScope.E2ETests      # browser tests (after: pwsh tests/DiligenceScope.E2ETests/bin/Debug/net10.0/playwright.ps1 install)
dotnet format --verify-no-changes
dotnet ef migrations add <Name> -p src/DiligenceScope.Infrastructure -s src/DiligenceScope.Web
scripts/red-flags.sh origin/main
dotnet tool restore
dotnet stryker --config-file stryker/security.json     # or stryker/core.json
```
