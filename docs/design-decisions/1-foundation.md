# Design decisions — #1 Day 1: foundation

> **H1–H9 decided (2026-11-30). Plan approved (human, 2026-12-06: "the plan and decisions are approved").
> H10 and H11 raised in step 3 and decided (2026-12-06).**

Plan: `docs/plans/1-foundation.md` · PR: #<pr> · Code written by: Claude

**Status:** All decided

Rules: CLAUDE.md section 8c. Human calls are decided by the human before the code that depends on them is written.
Once decided, they are implemented exactly as recorded and not reopened except by the human.

## Human calls

### H1. No container engine on the dev machine — how do we run Docker-dependent work?

Integration tests, E2E, `docker-compose`, migrations against a database and the Stryker security run all need one.
The machine also has no WSL and no PowerShell 7 (`pwsh`, used by Playwright's `playwright.ps1`).

- **Option A:** Install Docker Desktop (free for companies under 250 staff and under $10M revenue; WSL2 backend).
- **Option B:** Install Rancher Desktop or Podman Desktop (free / open source).
- **Option C:** No local engine; integration, E2E and Stryker run only in CI.
- **Trade-offs:** C breaks CLAUDE.md §8.5 ("tests pass locally") and the issue's "pass locally" criterion. B works
  with Testcontainers on Windows but needs extra configuration. A is the smoothest path and Testcontainers' default.
- **Claude's recommendation:** A, plus PowerShell 7 (`winget install Microsoft.PowerShell`). Scaffold, build and unit
  work can go ahead before the install.
- **Decision (human, 2026-11-30):** A — install Docker Desktop (and PowerShell 7).
- **Claude's view, if different:**

### H2. Integration/E2E tests when Docker is missing and `REQUIRE_DOCKER` is not set

With `REQUIRE_DOCKER=1` (always set in CI) a missing engine fails the run either way.

- **Option A:** Dynamic skip (`Assert.Skip` in xUnit v3) with a reason that names `REQUIRE_DOCKER`.
- **Option B:** Always fail when Docker is missing.
- **Trade-offs:** A lets someone without Docker run `dotnet test` and still see unit results, but skips are easy to
  miss. B is strictest and matches "a skipped run proves nothing", at the cost of a red run without Docker.
- **Claude's recommendation:** A — it's what the session prompt describes; Claude's summaries always report the
  skip count.
- **Decision (human, 2026-11-30):** "let's go with no docker fails tests rather than skips" — Option B: a missing
  Docker engine always fails integration and E2E tests, whether or not `REQUIRE_DOCKER` is set.
- **Claude's view, if different:** Recommended A to match the prompt's wording; B is stricter and fully consistent
  with CLAUDE.md §7c. The failure message tells the developer to start Docker.

### H3. Identity pages: our own pages or the Identity UI library?

- **Option A:** Write our own pages under `/Account/*`: Login, LoginWith2fa, LoginWithRecoveryCode, Logout (POST),
  Register, RegisterConfirmation, ConfirmEmail, ResendEmailConfirmation, Lockout, ForgotPassword, ResetPassword,
  and `/Account/Manage/{Index, TwoFactor, EnableAuthenticator, ShowRecoveryCodes, ResetAuthenticator, Disable2fa,
  GenerateRecoveryCodes, ChangePassword}`.
- **Option A2:** As A, but defer ForgotPassword / ResetPassword to a later issue.
- **Option B:** `Microsoft.AspNetCore.Identity.UI` package; override (scaffold) and restyle the pages we use, and
  block the rest (external logins, personal-data download/delete, email change) with a 404 convention.
- **Trade-offs:** A is more code (~20 small pages), but every endpoint is ours, reviewed and CSP-clean, and Register
  must be custom anyway (organization creation). B is faster but adds a package, uses `/Identity/Account/...` URLs,
  and ships pages we don't see by default (e.g. DeletePersonalData hard-deletes the user) unless each is blocked.
- **Claude's recommendation:** A, including password reset (rate-limited per §5).
- **Decision (human, 2026-11-30):** A — our own pages under `/Account/*`, including password reset.
- **Claude's view, if different:**

### H4. Dev email sender — logs vs tokens

The session prompt says the dev sender "writes to the log", but CLAUDE.md §5 says logs never contain tokens, and
confirmation and reset emails contain them.

- **Option A:** Log the full email — Development only (sender registered only when the environment is
  Development); an explicit exception to the logging rule.
- **Option B:** Write each email to a file in a configurable dev folder (default outside the repo); the log line
  has the masked recipient and the file path, no token. Same Development-only guard.
- **Option C:** Log only subject and recipient; links aren't available outside tests.
- **Trade-offs:** A follows the prompt but breaks a §5 rule; B keeps logs token-free and the link is still one click
  away; C is cleanest but makes manual sign-up impossible locally.
- **Claude's recommendation:** B.
- **Decision (human, 2026-11-30):** B — write emails to files; no tokens in logs.
- **Claude's view, if different:**

### H5. Registration and the new Organization

- **Option A:** The Register form asks for an **Organization name** (required, 2–200 chars); user, Organization and
  Owner membership are created in one transaction, before email confirmation.
- **Option B:** No extra field; the org is named from the email ("<email>'s organization"), renamable later;
  created at registration.
- **Option C:** Create the org on first confirmed sign-in.
- **Trade-offs:** A adds one public field but gives a real name. B puts the email into an org name. C adds a state
  where a user has no org (every page must handle it) and an extra code path.
- **Claude's recommendation:** A. Unconfirmed registrations leave an org nobody can access; cleanup is Finding F3.
- **Decision (human, 2026-11-30):** A — Organization name field; user, Organization and Owner membership created in
  one transaction.
- **Claude's view, if different:**

### H6. How the active tenant is resolved, and how Organization/Membership are filtered

- **Option A:** At sign-in, an `org_id` claim (the user's oldest membership) goes in the auth cookie. Per request,
  middleware checks that a membership for (UserId, org_id) exists (one indexed query) before setting
  `ITenantContext.OrgId`; otherwise OrgId stays null (fail closed). Filters: Membership visible if
  `OrgId == current || UserId == me`; Organization visible if `Id == current` or the user has a membership in it.
- **Option B:** Trust the cookie claim without a DB check (security-stamp revalidation every 30 min).
- **Option C:** No claim; the active org is kept in a separate cookie or session and checked per request.
- **Trade-offs:** A costs one query per request, but a removed member loses access immediately. B costs nothing
  per request, but a removed member keeps access for up to 30 minutes. C adds a second cookie to protect.
- **Claude's recommendation:** A. The future org switcher re-issues the cookie after the same membership check.
- **Decision (human, 2026-11-30):** A — org claim in the auth cookie plus a per-request membership check; fail closed.
- **Claude's view, if different:**

### H7. Bootstrapping tenancy during registration (no tenant exists yet)

Registration must save a Membership before any tenant context exists.

- **Option A:** A narrow `ITenantBootstrap.Begin(orgId)` on the scoped tenant context, used only by
  `OrganizationOnboarding`: allowed only when no tenant is set, and only for an Organization added in the same
  unit of work. SaveChanges enforcement stays unconditional.
- **Option B:** Exempt `Membership` (or the onboarding call) from SaveChanges enforcement.
- **Trade-offs:** A adds one small, tested entry point; B is simpler but puts an exemption inside the enforcement
  path.
- **Claude's recommendation:** A — no exemptions in enforcement; the bootstrap method is in the Stryker scope and
  tested (it can't override an existing tenant).
- **Decision (human, 2026-11-30):** A — narrow bootstrap method; SaveChanges enforcement stays unconditional.
- **Claude's view, if different:**

### H8. New packages and libraries

The full package list is in the plan ("Packages"). Choices inside it:

**H8a. Assertion library**
- **Option A:** xUnit `Assert` only (no package).
- **Option B:** AwesomeAssertions (Apache-2.0 fork of FluentAssertions, whose v8 is commercial) — clearer failure
  messages, one more dependency.
- **Claude's recommendation:** A.
- **Decision (human, 2026-11-30):** A — xUnit `Assert` only.

**H8b. QR code on the authenticator setup page**

The QR code encodes `otpauth://totp/DiligenceScope:<email>?secret=<KEY>&issuer=DiligenceScope`. The secret is in
the QR code under every option, and the page also shows the key as text for manual entry, so the options change
where the image is made, not who sees the secret. The page is sign-in only and sent with `Cache-Control: no-store`.

- **Option A:** QRCoder (MIT, NuGet), server-side, using `PngByteQRCode` (managed code only; its older `QRCode`
  class depends on System.Drawing, which is Windows-only). The page has
  `<img src="/Account/Manage/EnableAuthenticator?handler=QrCode">`; the handler reads the user's saved key and
  returns a PNG with `no-store`. CSP stays `img-src 'self'` (a `data:` image would need `img-src data:`, and inline
  SVG would need `Html.Raw`, a red flag). Covered by NuGet audit and lock files; tested by an integration test
  (needs sign-in, `image/png`, `no-store`, only the caller's own key).
- **Option B:** A JavaScript QR library vendored in `wwwroot/lib` (e.g. `qrcode-generator`, MIT), drawing onto a
  `<canvas>` from a `data-otpauth-uri` attribute. No server package or extra request, but `wwwroot/lib` is outside
  NuGet audit (manual updates), it needs a Playwright test to verify, and there's no QR code without JavaScript.
- **Option C:** No QR code; the key is shown in groups of four and typed into the app. No dependency, but clumsy
  and looks unfinished on a public showcase.
- **Claude's recommendation:** A.
- **Decision (human, 2026-11-30):** A — QRCoder server-side (`PngByteQRCode`), PNG from an authenticated handler.

**H8c. htmx 2.x timing**
- **Option A:** Vendor htmx now — it's in the agreed stack and the modal container being built today targets it.
- **Option B:** Add it with the first feature that uses it; nothing calls htmx today.
- **Claude's recommendation:** A.
- **Decision (human, 2026-11-30):** A — vendor htmx 2.x now.

**H8d. Postgres image (same tag in docker-compose and Testcontainers)**
- **Option A:** `postgres:18` (official image); switch to a pgvector image when embeddings arrive.
- **Option B:** `pgvector/pgvector:pg18` — pgvector ready now; image from the pgvector project, not the official images.
- **Option C:** `postgres:17` — one major version behind, but more hosted Postgres services support it today.
- **Claude's recommendation:** A.
- **Decision (human, 2026-11-30):** A — `postgres:18` in docker-compose and Testcontainers.

- **Claude's view, if different (H8):**

### H9. Security work beyond the session prompt's list

- **Option A:** Include today: rate limiting on account endpoints (§5), security headers + CSP (§5), Data Protection
  key folder (1a), HSTS in production. Defer to their own issues: AuditEvent + sign-in/MFA audit (§5 Audit) and the
  "Owner/Advisor must have MFA" policy (no engagement pages yet).
- **Option B:** Include all of the above today, including audit and the MFA-required policy.
- **Option C:** Include none today; each gets its own issue.
- **Trade-offs:** The Option A items are rules for the pages built today and are small. Audit design (append-only,
  same transaction, sign-in failures with no org) deserves its own plan. The MFA policy has nothing to protect yet.
  C ships login pages that break §5 rules.
- **Claude's recommendation:** A, with the deferred items recorded as Findings F1 and F2.
- **Decision (human, 2026-11-30):** A — rate limiting, security headers + CSP, Data Protection key folder and HSTS
  today; AuditEvent and the MFA-required policy deferred (F1, F2).
- **Claude's view, if different:**

### H10. Can the request's user change before an organization is set? (raised in step 3, 2026-12-06)

ADR 0002 §1 says each value in the tenant context is set **once per request**. While writing the sign-in path I found
a case where that breaks: a signed-in user (A) opens the login page and signs in as someone else (B). The
claims-principal factory sets the user to B in a request where A was already set, so a strict "once" rule throws and
the sign-in fails with a 500. The same clash can happen if A's cookie is refreshed at the start of that request.

- **Option A (implemented, pending your call):** the user can be replaced **only while no organization is set**. Once
  `OrgId` is set, the user is fixed, and changing it throws. Covered by unit tests (`LetsTheUserBeReplacedWhileNoOrganizationIsSet`,
  `FixesTheUserOnceAnOrganizationIsSet`).
- **Option B:** strict once, as the ADR says. The login page signs the current user out and redirects before showing
  the form; the rare cookie-refresh clash stays a 500.
- **Option C:** the claims factory finds the user's memberships without the tenant context, which needs
  `IgnoreQueryFilters` (forbidden) or a second, unfiltered context.
- **Option D (added 2026-12-06, when asked how H10 would be fixed under H11 B):** keep strict "once" as the ADR says,
  and remove the clash at its source: a signed-in user can't use the pages that sign someone in or create an
  account (Login, LoginWith2fa, LoginWithRecoveryCode, Register). A GET redirects to `/` with an alert ("You're
  signed in as a@example.com. Sign out to use a different account."), and a POST is refused the same way, enforced
  on the server by one shared page filter. Then no request ever signs in a second user, and a cookie refresh only
  re-sets the same user, which "once" allows. Works with H11 A or B. Tests: integration tests that a signed-in user's
  GET and POST to each of those pages redirect and change nothing.
- **Trade-offs:** A keeps one code path and allows changing user only while no tenant data is visible: the user only
  decides which of *their own* memberships the filter shows. B is stricter but adds a login-page special case and
  keeps a rare failure. C adds a bypass of the filters, which is what ADR 0002 avoids. D keeps the ADR's rule
  unchanged and has no failure case, at the cost of one shared filter and a small user-facing behavior (you must sign
  out to switch accounts, which is how most sites work). With H11 B, A no longer works at all, because the middleware
  sets the organization on the login page too; D is the fix that does.
- **Claude's recommendation:** A at first; changed to D once D was written up (it keeps ADR 0002's rule unchanged and
  works with either H11 option).
- **Decision (human, 2026-12-06):** "h10 d" — Option D: the user is set once per request (same value allowed), and
  signed-in users can't use Login, LoginWith2fa, LoginWithRecoveryCode or Register (GET redirects to `/` with an
  alert, POST refused; one shared server-side page filter). Implemented in `TenantContext` in step 3; the page filter
  and its tests come with the account pages in step 4.
- **Claude's view, if different:** Same as the decision.

### H11. Which requests does the tenant middleware check? (raised in step 3, 2026-12-06)

ADR 0002 §2 shows every signed-in request going through the membership check. As implemented, the middleware
**skips** signed-in requests to endpoints marked anonymous (sign-in pages, and static files once step 4 marks them
anonymous) and URLs that match no endpoint. Those requests run with **no tenant**, so tenant data is invisible there.

- **Option A (implemented, pending your call):** check only signed-in requests to endpoints that need authorization.
- **Option B:** check every signed-in request, as the ADR diagram shows.
- **Trade-offs:** A avoids a database query for every CSS/JS/image request and is needed for H10's login case (with B,
  a signed-in user on the login page gets a tenant, so signing in as someone else throws even under H10 A). The cost
  is that anonymous pages can never show tenant data to a signed-in user, which is fail-closed and matches the plan
  (no anonymous page shows tenant data). B is closer to the ADR's wording but costs a query per static file and
  breaks H10 A.
- **Claude's recommendation:** A. If accepted, ADR 0002 §2's diagram is amended to show the anonymous-endpoint skip.
- **Decision (human, 2026-12-06):** "h11 b" — Option B: every signed-in request gets the membership check, whatever
  the endpoint, as ADR 0002 §2 shows. ADR unchanged.
- **Claude's view, if different:** Preferred A, to avoid one database query per static-file request from a signed-in
  user. With H10 D both options are safe, so this is a performance trade-off: B costs one indexed lookup per request,
  and fingerprinted static files are cached by the browser, so most of those requests happen on the first page load.
  If it ever shows up in profiling, it's a new human call.

Note: H10 and H11 are tenant-isolation questions, so they should have been raised before the code was written (§8c).
The code exists because I found the problem while writing it; it changes nothing that's committed, and switching to
the other options is a small change.

## Notable decisions (human review required)

| # | Decision | Made by | Why | Alternatives considered | Reviewed by human |
|---|---|---|---|---|---|
| N1 | Pin .NET / EF Core **10.0.x** (10.0.15, Npgsql 10.0.4), not 11.0 | Claude | CLAUDE.md fixes .NET 10 | 11.0 (needs SDK 11) | ☐ |
| N2 | `.slnx` solution file | Claude | .NET 10 default | `.sln` | ☐ |
| N3 | xUnit v3 in VSTest mode | Claude | ci.yml uses VSTest options (`--filter`, `--logger trx`, `--collect`) | Microsoft.Testing.Platform (would change ci.yml) | ☐ |
| N4 | `ApplicationUser : IdentityUser<Guid>` in Infrastructure, Id = `Guid.CreateVersion7()` | Claude | Core has no Identity refs; Guid IDs per §4 | string keys | ☐ |
| N5 | EF Core 10 named filters "Tenant" / "SoftDelete", applied by interface convention, plus a model test | Claude | a new entity can't miss its filter | per-entity filters | ☐ |
| N6 | `Remove()` on soft-deletable entities is converted to a soft delete in SaveChanges | Claude | hard delete impossible by accident | explicit `SoftDelete()` only | ☐ |
| N7 | No DbContext pooling | Claude | the context holds per-request tenant state | pooling with state reset | ☐ |
| N8 | Anonymous pages listed once in `Program.cs`, each with `// REVIEWED:` | Claude | one place to review | `[AllowAnonymous]` per page | ☐ |
| N9 | `CentralPackageTransitivePinningEnabled` on | Claude | pins vulnerable transitive versions centrally | off | ☐ |
| N10 | Keep the template's jQuery validation for client-side validation (updated) | Claude | client-side feedback at no extra cost | server-side only | ☐ |
| N11 | Testcontainers: one container per test assembly, one database per fixture | Claude | §7c isolation, speed | container per class | ☐ |
| N12 | E2E host via `WebApplicationFactory.UseKestrel()` (.NET 10) on a free port | Claude | real Kestrel per §7c | `dotnet run` subprocess | ☐ |
| N13 | No auto-migrate at app start; tests migrate in the fixture | Claude | explicit schema changes | migrate in Development | ☐ |
| N14 | FindingSeverity / FindingStatus enums added to Core now for the badge partial | Claude | the prompt requires the partial | string-based partial | ☐ |
| N15 | Lockout 5 attempts / 15 min; password ≥ 12 chars | Claude | strong defaults | Identity defaults (6 chars) | ☐ |
| N16 | Rate limits on account POSTs, per client IP (values below) | Claude | §5 requires it; values not set elsewhere | per-user limits; no limits | ☐ |
| N17 | Exact CSP and security headers; HSTS 365 days in Production | Claude | §5 requires them; exact policy not set elsewhere | `'unsafe-inline'` styles; a header package | ☐ |
| N18 | Data Protection keys in `DataProtection:KeysPath`, app name fixed, required in Production | Claude | 1a (IIS) requires a configurable folder | default key location | ☐ |
| N19 | The claims-principal factory may set `ITenantContext.UserId` at sign-in | Claude | needed to read the user's memberships before a cookie exists | a separate unfiltered lookup path | ☐ |
| N20 | Missing membership on a request ⇒ sign out and redirect to login | Claude | fail closed with a clear outcome | continue with no tenant; a "no organization" page | ☐ |
| N21 | Organization writes: add only when bootstrapping, modify only the current org, never delete | Claude | Organization is the tenant itself, so it isn't `ITenantOwned` | treat Organization as unrestricted | ☐ |
| N22 | Package versions newer than the plan listed (latest stable on 2026-12-06) | Claude | the prompt asks for current stable versions | the versions in the plan | ☐ |
| N23 | Shared test-project settings in `tests/Directory.Build.props` | Claude | one place for test packages and the VSTest switch | repeat in each `.csproj` | ☐ |
| N24 | Template cleanup: removed the Privacy page, `[IgnoreAntiforgeryToken]` on Error, and the inline import map | Claude | §5 forbids the last two; Privacy isn't in the plan | keep and fix in step 4 | ☐ |
| N25 | Template code fixed rather than analyzer rules relaxed (empty `OnGet` removed; `await app.RunAsync()`) | Claude | both were real issues, not noise | relax S1186 / S6966 | ☐ |
| N26 | No `end_of_line` in `.editorconfig` | Claude | git converts line endings per OS, so a fixed value breaks the format check on one side | `crlf` or `lf` plus `.gitattributes` | ☐ |
| N27 | Tool manifest moved to `.config/dotnet-tools.json` | Claude | CLAUDE.md §7a names that path; SDK 10 creates it at the repo root | keep at root and change CLAUDE.md | ☐ |
| N28 | Entity properties are get-only; EF Core writes their backing fields | Claude | application code can't set `OrgId` or soft-delete fields at all; avoids Sonar S1144 on private setters | private setters + relax S1144 | ☐ |
| N29 | A dedicated `TenantIsolationException` (derives from `InvalidOperationException`) | Claude | tests can tell a tenancy violation from a database error | plain `InvalidOperationException` | ☐ |
| N30 | Tenant-setting members are `internal`; tests see them via `InternalsVisibleTo`; onboarding registered with a factory | Claude | the compiler stops the Web project from setting the tenant | public members, reviewed by convention | ☐ |
| N31 | Migrations folder treated as generated code in `.editorconfig` | Claude | the only analyzer relaxation so far; tool output | hand-edit each migration | ☐ |
| N32 | Enums stored as strings (`Role` as `varchar(32)`) | Claude | readable rows; reordering enum members can't corrupt data | integers | ☐ |
| N33 | Indexes `(UserId, OrgId)` unique and `(OrgId)` on Memberships, `(OrgId)` on Engagements; all our FKs `Restrict` | Claude | fit the planned queries; no silent cascading deletes | cascade deletes | ☐ |
| N34 | Default EF Core table names (PascalCase, quoted) | Claude | no extra package (a naming-convention package would be a human call) | snake_case via a package | ☐ |
| N35 | Model checks are unit tests (no database): filters present, migrations match the model | Claude | building the model needs the provider, not a connection | integration tests, as first planned | ☐ |
| N36 | Local Postgres: random password in git-ignored `.env`, connection string in user-secrets, port bound to 127.0.0.1 | Claude | no secrets in the repo; database not exposed to the network | fixed dev password in the compose file | ☐ |
| N37 | Naming: `private static readonly` fields PascalCase; IDE1006 enforced in the build | Claude | usual .NET convention; the build had let a naming error through to the format check | `_camelCase` for all private fields | ☐ |

### Notable decision details

**N1 — .NET / EF Core 10.0.x.** NuGet now offers 11.0.0 of the Microsoft and Npgsql packages, but CLAUDE.md fixes
.NET 10 and EF Core 10, and the 11.0 packages target .NET 11 (a new SDK). Pinning the latest 10.0 patch
(Microsoft.* 10.0.15, Npgsql EF 10.0.4) keeps security fixes without a framework change. .NET 10 is the LTS release.

**N2 — `.slnx`.** The XML solution format is what `dotnet new sln` creates on SDK 10; it's short, readable and
merges cleanly. Visual Studio 2022 17.13+ and Rider open it. Old tools that only understand `.sln` would not.

**N3 — xUnit v3, VSTest mode.** xUnit v3 is the maintained line and supports `Assert.Skip` and assembly fixtures
(used for the shared Postgres container). The SDK 10 `dotnet test` can run either VSTest or Microsoft.Testing.
Platform, with different command-line options. `ci.yml` already uses VSTest options (`--filter`, `--logger trx`,
`--collect:"XPlat Code Coverage"`), so the tests use `xunit.runner.visualstudio` and `ci.yml` stays unchanged.

**N4 — `ApplicationUser : IdentityUser<Guid>`.** CLAUDE.md §4 says IDs are Guid v7, and Core may not reference
Identity, so the user class lives in Infrastructure. Core entities refer to users only by `Guid UserId`. The
constructor sets `Id = Guid.CreateVersion7()`, which is time-ordered and indexes better than random Guids.

**N5 — Named filters by convention, with a model test.** Explained in ADR 0002 §3. The convention means a new
tenant-owned entity can't miss its filter; the model test means breaking the convention fails the build. Named
filters (new in EF Core 10) keep "Tenant" and "SoftDelete" separate.

**N6 — `Remove()` becomes a soft delete.** For Engagement (and later Document, Finding, Report), SaveChanges turns
a Deleted entity into a Modified one with `IsDeleted`, `DeletedAtUtc` and `DeletedByUserId` set. The alternative,
an explicit `SoftDelete()` method, leaves `Remove()` doing a real delete if someone calls it by habit. Hard deletes of
these tables become impossible through EF Core's change tracker (see F5 for `ExecuteDelete`). The audit row that
CLAUDE.md 1a requires for each delete comes with the audit issue (F1).

**N7 — No DbContext pooling.** A pooled context is reused across requests; since `AppDbContext` holds the
request's tenant context, pooling would risk one tenant's state reaching another request. The cost is a small
allocation per request, negligible at this scale.

**N8 — Anonymous pages in one list.** `Program.cs` holds the only list of anonymous pages
(`Conventions.AllowAnonymousToPage(...)`), one per line, each marked `// REVIEWED: <reason>` for the red-flag
scan. Planned list: `/Account/Login`, `/Account/LoginWith2fa`, `/Account/LoginWithRecoveryCode`, `/Account/Register`,
`/Account/RegisterConfirmation`, `/Account/ConfirmEmail`, `/Account/ResendEmailConfirmation`, `/Account/Lockout`,
`/Account/ForgotPassword`, `/Account/ForgotPasswordConfirmation`, `/Account/ResetPassword`,
`/Account/ResetPasswordConfirmation`, `/Error`. Everything else, including `/`, needs sign-in. An integration test
checks that the anonymous set is exactly this list, so adding one is a visible test change.

**N9 — Transitive pinning.** With `CentralPackageTransitivePinningEnabled`, a version in `Directory.Packages.props`
also overrides the same package when it arrives transitively. When NuGet audit flags a vulnerable transitive
package, the fix is one line in one file. Without it, the only fix is to wait for the parent package to update.

**N10 — Keep jQuery validation.** The Razor Pages template includes jQuery, jquery-validation and the unobtrusive
adapter, which give instant client-side feedback from the same DataAnnotations the server checks. They're updated to
current versions and set up (in `wwwroot/js/site.js`) to use Bootstrap's `is-invalid` / `invalid-feedback`
classes, matching the server-side tag helper. Server-side validation stays authoritative. Dropping them would remove
about 100 KB but make every form round-trip to show errors.

**N11 — One container per test assembly, one database per fixture.** Starting Postgres takes a few seconds, so one
container per test project is shared through an xUnit v3 assembly fixture. Each test class fixture creates its own
uniquely named database and runs the migrations into it, so classes never share data or schema and can run in
parallel (CLAUDE.md §7c).

**N12 — E2E via `WebApplicationFactory.UseKestrel()`.** .NET 10 lets `WebApplicationFactory` start the app on a real
Kestrel port, so Playwright drives a real browser against the real pipeline. Test configuration (the Testcontainers
connection string, the test email sender) is injected the same way as in integration tests. The alternative,
starting `dotnet run` in a separate process, needs port management, environment plumbing and process cleanup.

**N13 — No auto-migrate at startup.** Applying migrations is an explicit step (`dotnet ef database update` locally,
a deploy step later), so a schema change never happens as a side effect of starting the app — which matters with
IIS and, later, App Service slots. Test fixtures apply migrations themselves.

**N14 — Severity and status enums in Core now.** The prompt asks for the status/severity badge partial today, and
it needs the values to map. `FindingSeverity` (Critical, High, Medium, Low) and `FindingStatus` (Draft, Accepted,
Resolved, Dismissed) are the values from CLAUDE.md §4 and §7b. The Finding entity itself waits for its own issue.

**N15 — Lockout and password policy.** Lockout after 5 failed attempts for 15 minutes, also for new accounts, and
also counting failed 2FA codes. Passwords at least 12 characters, keeping Identity's default complexity rules
(upper, lower, digit, symbol). Identity's defaults are 6 characters and lockout after 5 for 5 minutes. A NIST-style
policy (length only, plus a check against breached passwords) is better practice but needs a breached-password
list or service — a possible later issue.

**N16 — Rate limits.** ASP.NET Core's built-in rate limiter (no package), fixed window, partitioned by client IP,
applied only to the POST handlers. Over the limit ⇒ HTTP 429.

| Endpoint (POST) | Limit per IP |
|---|---|
| Login, LoginWith2fa, LoginWithRecoveryCode | 10 per minute |
| Register | 5 per 10 minutes |
| ForgotPassword, ResendEmailConfirmation | 5 per 15 minutes |
| ResetPassword | 10 per 15 minutes |

These limit brute force and email flooding; lockout (N15) limits attempts per account. Deployment-specific
limiter configuration is tracked privately as S-002. Tests check the
limiter fires (the limits are lowered through configuration in that test).

**N17 — CSP and security headers.** Added by a small middleware (no package) to every response:

- `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; font-src 'self';
  connect-src 'self'; form-action 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'`
- `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `X-Frame-Options: DENY`
  (for old browsers), `Cross-Origin-Opener-Policy: same-origin`,
  `Permissions-Policy: camera=(), microphone=(), geolocation=()`
- HSTS in Production only: `max-age` 365 days, no `includeSubDomains`, no preload — the app is a subdomain of the
  company site, and preload is hard to undo.

No `'unsafe-inline'` anywhere: no inline scripts or `style=""` attributes are allowed (CLAUDE.md §5, §7b).
Bootstrap's JavaScript sets styles through the DOM, which the CSP doesn't block. An integration test asserts the
headers on a page response.

**N18 — Data Protection keys.** Identity cookies and tokens are protected by Data Protection keys. The key folder
comes from `DataProtection:KeysPath` (environment variable `DataProtection__KeysPath`), so IIS and, later, Azure can
point it at a persistent location; otherwise an app-pool recycle or redeploy would sign everyone out. The application
name is fixed (`DiligenceScope`), so moving the publish folder doesn't change the key ring. In Development an unset
path falls back to the default location; in Production the app refuses to start without it. Production key
handling is tracked privately as S-001.

**N19 — Claims factory sets the tenant user.** At sign-in there is no cookie yet, so the middleware hasn't set
`ITenantContext.UserId`, and the Membership filter would hide the user's own memberships. The claims-principal
factory runs only after Identity has verified the credentials, and it sets `UserId` to the user being signed in
(allowed once per scope; a different value throws), then reads that user's memberships to choose the `org_id` claim.
The alternative, a separate unfiltered lookup, would need `IgnoreQueryFilters` or a second context. Details: ADR 0002 §1.

**N20 — Missing membership signs the user out.** If the cookie's `org_id` no longer matches a membership (removed,
or the org is gone), the middleware signs the user out and redirects to login. Continuing with no tenant would be
safe (every filter returns nothing) but confusing; a "choose an organization" page belongs to the future org-switcher
issue.

**N21 — Organization write rules.** Organization is the tenant itself, so it has no `OrgId` and isn't
`ITenantOwned`. SaveChanges still guards it: it can only be added while bootstrapping (H7) and only with
`Id == CurrentOrgId`; it can be modified only if it's the current org; it can never be deleted in v1. ADR 0002 §4.

**N3 update (step 2, 2026-12-06).** xunit.v3 4.x marks every test project as a Microsoft.Testing.Platform app, and
the .NET 10 SDK then stops `dotnet test` in VSTest mode with "Testing with VSTest target is no longer supported".
Setting `IsTestingPlatformApplication=false` (in `tests/Directory.Build.props`) keeps the projects on VSTest through
`xunit.runner.visualstudio`, so `ci.yml` and the CLAUDE.md §9 commands work unchanged. Verified with two temporary
tests (one passing, one failing on purpose) run with the exact CI command: 1 passed, 1 failed, exit code 1, and the
TRX and Cobertura coverage files were produced. The temporary tests were deleted. Moving to Microsoft.Testing.
Platform later would mean new `dotnet test` options in `ci.yml` and CLAUDE.md §9, which is a human call.

**N22 — Newer package versions.** Newer releases had come out since planning (2026-11-30). Used:
SonarAnalyzer.CSharp 10.38.0.16364 (plan: 10.37), xunit.v3 4.0.4, xunit.runner.visualstudio 4.0.2,
Microsoft.Playwright 1.65.2 (plan: 1.65.1), QRCoder 1.9.0, coverlet.collector 10.1.1. Unchanged: Microsoft.* 10.0.15,
Npgsql EF 10.0.4, Testcontainers.PostgreSql 4.17.0, Microsoft.NET.Test.Sdk 18.12.0, dotnet-stryker 5.2.0, dotnet-ef 10.0.15.

**N23 — `tests/Directory.Build.props`.** It imports the root `Directory.Build.props`, then adds what every test
project shares: `OutputType=Exe` (needed by xunit.v3), `IsTestProject`, the VSTest switch (N3), the four test
packages and `using Xunit`. Each test `.csproj` keeps only its project references. Project-specific packages
(Testcontainers, Mvc.Testing, Playwright) go in the project that uses them.

**N24 — Template cleanup.** The Razor Pages template's `ErrorModel` has `[IgnoreAntiforgeryToken]`, which §5
forbids. It's removed; the Error page only handles GET, which antiforgery doesn't check. `_Layout` had an empty
`<script type="importmap">`, which is inline script; removed. The Privacy page and its links are removed because the
plan doesn't include one. The rest of the template layout is replaced in step 4.

**N25 — Fix the code, not the rule.** The first build with SonarAnalyzer failed on two template lines: S1186 (an
empty `OnGet` in `IndexModel`) and S6966 (`app.Run()` in an async context). Both were fixed in code. **No analyzer
rules have been relaxed so far**; the relaxations section of `.editorconfig` is empty.

**N26 — No `end_of_line`.** The repo has no `.gitattributes` and git converts line endings on checkout (CRLF on
Windows, LF on the Ubuntu CI runner). A fixed `end_of_line` in `.editorconfig` would make
`dotnet format --verify-no-changes` fail on one of the two. Shell scripts keep `end_of_line = lf`.

**N28 — Get-only entity properties.** `public Guid OrgId { get; }` has no setter for application code to call, not
even a private one. EF Core maps it through the compiler-generated backing field because each property is configured
explicitly in its `IEntityTypeConfiguration`. Values set in constructors (name, role, timestamps) are bound through
EF Core's constructor binding when rows are read. This came up because SonarAnalyzer S1144 flagged the private
setters as unused (EF Core writes them by reflection); rather than relax S1144 for all code, the setters were removed.

**N29 — `TenantIsolationException`.** Thrown by `AppDbContext.EnforceTenancy` and `TenantContext`. Messages name the
entity type and state, never IDs or data (ADR 0002 §4). It derives from `InvalidOperationException`, as ADR 0002 said.

**N30 — Internal tenant-setting members.** `TenantContext.SetUser`, `SetOrganization` and `ITenantBootstrap` are
`internal` to Infrastructure. Only the middleware, the claims factory and onboarding (all in Infrastructure) can set
the tenant; the Web project can only read `ITenantContext`. `OrganizationOnboarding` therefore has an internal
constructor and is registered with a factory lambda. The DI container's startup validation can't see a factory's
dependencies, so the step-5 test that resolves every registered service is what proves the registration works.
This keeps H7 as decided (a narrow `ITenantBootstrap.Begin` used only by onboarding) and adds compiler enforcement.

**N31 — Migrations as generated code.** EF Core marks the migration Designer and snapshot files `<auto-generated>` but
not the main migration file, so IDE0161 (block namespace) and CA1861 (constant arrays) failed the build on generated
code. `.editorconfig` sets `generated_code = true` for `src/DiligenceScope.Infrastructure/Persistence/Migrations/*.cs`
only. **This is the only analyzer relaxation so far.**

**N33 — Indexes and foreign keys.** The per-request membership check filters on `(UserId, OrgId)` and the sign-in
lookup on `UserId`, so one unique `(UserId, OrgId)` index serves both (UserId first). `(OrgId)` serves listing an
organization's members later, and Engagements by tenant. Largest-tenant sizing: every Day 1 query is by primary key
or one of these indexes, one query per request at most for tenancy. Every foreign key from our tables (to
Organizations and AspNetUsers) is `Restrict`: deleting a user or organization never silently deletes memberships
or engagements.

**N35 — Model checks without a database.** `AppDbContextModelTests` builds the EF Core model with the Npgsql
provider and a dummy connection string (no connection is opened) and checks: every `ITenantOwned` entity has the
`Tenant` filter, every `ISoftDeletable` the `SoftDelete` filter, Organization has its filter, and
`HasPendingModelChanges()` is false (a model change without a migration fails the test). The plan listed the
filter check under integration tests; it needs no database, so it runs faster as a unit test.

**Step 3 verification (2026-12-06).** Three deliberate bugs, applied one at a time with the build checked each time,
were each caught by the expected test: the convention tenant filter not applied (Engagement caught by
`EveryTenantOwnedEntityHasTheTenantFilter`), the user allowed to change after the tenant is set
(`FixesTheUserOnceAnOrganizationIsSet`), and a column length changed without a migration (`MigrationsMatchTheModel`).
On an empty database, `dotnet ef database update` logs one "Failed executing DbCommand" for
`SELECT ... FROM "__EFMigrationsHistory"`: EF Core reads the history before creating the table. Expected; the
migration then applies normally (reproduced twice).

**N27 — Tool manifest location.** `dotnet new tool-manifest` on SDK 10 writes `dotnet-tools.json` at the repo root.
CLAUDE.md §7a names `.config/dotnet-tools.json`, which `dotnet tool restore` also finds, so the file was moved there.

## Changes to earlier decisions

- **2026-11-30, human:** `REQUIRE_DOCKER` removed ("get rid of it"), following H2. CLAUDE.md §7c now says a missing
  Docker engine always fails integration and E2E tests, locally and in CI (previously: only when
  `REQUIRE_DOCKER=1`). The variable was removed from both jobs in `.github/workflows/ci.yml`, and
  `docs/prompts/day-1.md` (scope item 8) was updated to match ("update it").
- **2026-11-30, human:** security findings that describe exploitable weaknesses in code about to be deployed are
  kept in a private companion repo until fixed ("c"). Two draft findings were moved there before the first commit
  and replaced here by placeholders S-001 and S-002. The process itself (classification rule, `SECURITY.md`,
  secret scanning) is its own issue, "Private handling of security findings" (#8).

## Findings

Proposed issues; created 2026-12-07 at the human's request (#2–#8).

- **F1. Add AuditEvent and audit sign-in and MFA events** (#2) — Day 1 ships login and MFA without audit (H9). Also covers
  the audit row CLAUDE.md 1a requires for each soft delete.
- **F2. Require MFA for Owner/Advisor on engagement pages** (#3) — policy deferred until engagement pages exist (H9).
- **F3. Clean up unconfirmed registrations and their organizations** (#4) — H5 creates the org before confirmation, so
  abandoned sign-ups leave orgs nobody can reach.
- **F4. Security Stryker config covers one project** (#5) — `stryker/security.json` targets Infrastructure; authorization
  handlers in Web will need a second run or config.
- **F5. Flag `ExecuteUpdate` / `ExecuteDelete` in `scripts/red-flags.sh`** (#6) — they skip SaveChanges enforcement, so
  they can change `OrgId` or hard-delete soft-deletable rows (ADR 0002, residual risks). Proposed fix: add both to
  `RED_FLAG_PATTERN`.
- **S-001, S-002 — security findings, tracked privately; must be fixed before deployment.**
- **F8. `red-flags.sh` only scans committed changes** (#7) — it diffs `"$BASE"...HEAD`, so before a commit it reports
  "no unreviewed red-flag patterns" without having looked at anything. Confirmed in step 2: the scan passed with
  every new file still uncommitted. The same patterns were checked by hand on the uncommitted files (no hits). In
  CI it's fine, because the PR branch is committed. Proposed fix: also scan staged and working-tree changes
  (`git diff -U0 "$BASE"` plus untracked files), or add a `--working-tree` mode, so it works as a pre-commit check.

## Promoted to ADR

- ADR 0001 — record architecture decisions (to be written)
- [ADR 0002 — Tenant isolation](../decisions/0002-tenant-isolation.md) (Accepted 2026-12-06)
